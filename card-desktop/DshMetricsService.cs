using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using ZstdSharp;

namespace CardDesk;

public sealed class DshSnapshot
{
    public string AgentStatus { get; set; } = "未连接";
    public long TotalTokens { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public int AssistantMessages { get; set; }
    public string Workspace { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string SessionFile { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

public sealed class DshMetricsService
{
    // Sessions above this compressed size are decoded asynchronously would need
    // hundreds of MB to GBs of memory; fall back to file-activity inference.
    private const long MaxInlineParseBytes = 16L * 1024 * 1024;

    private readonly Decompressor _decompressor = new();
    private DateTime _lastAttemptUtc = DateTime.MinValue;
    private DateTime _lastDirectoryScanUtc = DateTime.MinValue;
    private DateTime _lastParseAttemptUtc = DateTime.MinValue;
    private DateTime _lastGrowthUtc = DateTime.MinValue;
    private DateTime _lastWriteUtc = DateTime.MinValue;
    private long _lastLength = -1;
    private string _lastFile = "";
    private string _skippedLargeFile = "";
    private string _lastError = "";
    private bool _pendingParse;

    public DshSnapshot Snapshot { get; private set; } = new();

    public void Update()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastAttemptUtc).TotalMilliseconds < 1500)
        {
            return;
        }
        _lastAttemptUtc = now;
        try
        {
            var dshHome = Environment.GetEnvironmentVariable("DSH_HOME");
            if (string.IsNullOrWhiteSpace(dshHome))
            {
                dshHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
            }
            var sessions = Path.Combine(dshHome, "sessions");
            if (!Directory.Exists(sessions))
            {
                SetActivityStatus("未连接");
                return;
            }

            // While the newest session keeps growing, avoid walking the whole
            // sessions tree on every poll; re-scan for newer sessions at most
            // every 8 seconds.
            FileInfo? latest = null;
            if (_lastFile.Length > 0
                && File.Exists(_lastFile)
                && (now - _lastDirectoryScanUtc).TotalSeconds < 8)
            {
                latest = new FileInfo(_lastFile);
            }
            if (latest is null)
            {
                _lastDirectoryScanUtc = now;
                latest = new DirectoryInfo(sessions)
                    .EnumerateFiles("session.v4.jsonl.zstd", SearchOption.AllDirectories)
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .FirstOrDefault();
            }
            if (latest is null)
            {
                SetActivityStatus("未连接");
                return;
            }

            var sameFile = string.Equals(latest.FullName, _lastFile, StringComparison.OrdinalIgnoreCase);
            var changed = !sameFile || latest.LastWriteTimeUtc != _lastWriteUtc || latest.Length != _lastLength;
            if (changed)
            {
                if (sameFile && latest.Length > _lastLength)
                {
                    // Growth means the agent is writing; reflect that immediately
                    // without waiting for a full decode of a large session.
                    _lastGrowthUtc = now;
                    SetActivityStatus("工作中");
                }
                _lastFile = latest.FullName;
                _lastWriteUtc = latest.LastWriteTimeUtc;
                _lastLength = latest.Length;
                _pendingParse = true;
            }

            var stableFor = _lastGrowthUtc == DateTime.MinValue ? TimeSpan.MaxValue : now - _lastGrowthUtc;
            if (!_pendingParse)
            {
                if (Snapshot.AgentStatus == "工作中" && stableFor.TotalSeconds >= 30)
                {
                    SetActivityStatus("待命");
                }
                return;
            }

            if (string.Equals(_skippedLargeFile, latest.FullName, StringComparison.OrdinalIgnoreCase))
            {
                _pendingParse = false;
                return;
            }

            if (latest.Length > MaxInlineParseBytes)
            {
                _skippedLargeFile = latest.FullName;
                _pendingParse = false;
                AppLog.Warn($"DshMetrics: 会话文件 {latest.Length / 1048576.0:0.0}MB 超过内联解析上限 {MaxInlineParseBytes / 1048576}MB，改用文件活动推断状态: {latest.Name}");
                if (Snapshot.AgentStatus != "等待授权" && Snapshot.AgentStatus != "工作中")
                {
                    SetActivityStatus(stableFor.TotalSeconds >= 30 ? "待命" : "工作中");
                }
                return;
            }

            // Decoding allocates memory proportional to the decompressed log, so
            // refresh cadence scales with the compressed size. While a session is
            // actively written, only the interval can trigger a decode; once the
            // file settles, a follow-up decode picks up the final status.
            var size = latest.Length;
            TimeSpan minInterval;
            TimeSpan settledWait;
            TimeSpan settleThreshold;
            if (size <= 256 * 1024)
            {
                minInterval = TimeSpan.FromSeconds(3);
                settledWait = TimeSpan.FromSeconds(2);
                settleThreshold = TimeSpan.FromSeconds(2);
            }
            else if (size <= 4L * 1024 * 1024)
            {
                minInterval = TimeSpan.FromSeconds(15);
                settledWait = TimeSpan.FromSeconds(8);
                settleThreshold = TimeSpan.FromSeconds(6);
            }
            else
            {
                minInterval = TimeSpan.FromSeconds(60);
                settledWait = TimeSpan.FromSeconds(20);
                settleThreshold = TimeSpan.FromSeconds(10);
            }
            var sinceAttempt = _lastParseAttemptUtc == DateTime.MinValue ? TimeSpan.MaxValue : now - _lastParseAttemptUtc;
            var dueByInterval = sinceAttempt >= minInterval;
            var dueBySettle = !changed && sinceAttempt >= settledWait && stableFor >= settleThreshold;
            if (!dueByInterval && !dueBySettle) return;

            _lastParseAttemptUtc = now;
            var compressed = File.ReadAllBytes(latest.FullName);
            var decompressed = _decompressor.Unwrap(compressed);
            var parseStart = Stopwatch.GetTimestamp();
            var snapshot = ParseJsonl(decompressed.ToArray());
            snapshot.SessionFile = latest.FullName;
            snapshot.UpdatedAt = DateTime.Now;
            Snapshot = snapshot;
            _pendingParse = false;
            var parseMs = (Stopwatch.GetTimestamp() - parseStart) * 1000.0 / Stopwatch.Frequency;
            AppLog.Write($"DshMetrics: parsed compressed={compressed.Length / 1024}KB decompressed={decompressed.Length / 1024}KB took={parseMs:0}ms status={snapshot.AgentStatus}");
        }
        catch (ZstdException error)
        {
            // A frame header declaring more than the decoder limit (or a corrupt
            // frame) cannot be parsed inline; do not retry it every poll.
            _pendingParse = false;
            if (error.Message.Contains("maxDecompressedSize", StringComparison.OrdinalIgnoreCase)
                || error.Message.Contains("Decompressed content size", StringComparison.OrdinalIgnoreCase)
                || error.Message.Contains("too large", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(_skippedLargeFile, _lastFile, StringComparison.OrdinalIgnoreCase))
                {
                    _skippedLargeFile = _lastFile;
                    AppLog.Warn("DshMetrics: 会话解压超出上限，改用文件活动推断状态: " + error.Message);
                    if (Snapshot.AgentStatus != "等待授权" && Snapshot.AgentStatus != "工作中")
                    {
                        SetActivityStatus("工作中");
                    }
                }
            }
            else
            {
                LogErrorOnce(error);
            }
        }
        catch (Exception error)
        {
            LogErrorOnce(error);
        }
    }

    private void LogErrorOnce(Exception error)
    {
        var message = error.GetType().Name + ": " + error.Message;
        if (string.Equals(message, _lastError, StringComparison.Ordinal)) return;
        _lastError = message;
        AppLog.Warn("DshMetrics: update failed " + message);
    }

    private void SetActivityStatus(string status)
    {
        if (Snapshot.AgentStatus == status) return;
        Snapshot = new DshSnapshot
        {
            AgentStatus = status,
            TotalTokens = Snapshot.TotalTokens,
            InputTokens = Snapshot.InputTokens,
            OutputTokens = Snapshot.OutputTokens,
            CacheReadTokens = Snapshot.CacheReadTokens,
            AssistantMessages = Snapshot.AssistantMessages,
            Workspace = Snapshot.Workspace,
            SessionId = Snapshot.SessionId,
            SessionFile = Snapshot.SessionFile,
            UpdatedAt = DateTime.Now,
        };
    }

    /// <summary>
    /// Parses an uncompressed DSH JSONL session log from raw UTF-8 bytes, one
    /// line at a time, tolerating CRLF, a leading BOM and malformed lines.
    /// </summary>
    public static DshSnapshot ParseJsonl(byte[] utf8)
    {
        long totalTokens = 0, inputTokens = 0, outputTokens = 0, cacheReadTokens = 0;
        var assistantMessages = 0;
        var lastTurnStart = -1;
        var lastTurnEnd = -1;
        var lastApprovalAsked = -1;
        var lastApprovalDecided = -1;
        var workspace = "";
        var sessionId = "";

        var lineStart = 0;
        for (var index = 0; index <= utf8.Length; index++)
        {
            if (index != utf8.Length && utf8[index] != (byte)'\n') continue;
            var lineEnd = index;
            if (lineEnd > lineStart && utf8[lineEnd - 1] == (byte)'\r') lineEnd--;
            if (lineStart == 0 && lineEnd >= 3
                && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF)
            {
                lineStart += 3;
            }
            var lineLength = lineEnd - lineStart;
            if (lineLength <= 0)
            {
                lineStart = index + 1;
                continue;
            }
            // Advance the cursor before parsing so every continue path inside
            // the try block skips the current line instead of re-reading it.
            var line = new ReadOnlyMemory<byte>(utf8, lineStart, lineLength);
            lineStart = index + 1;
            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                if (!root.TryGetProperty("type", out var typeElement))
                {
                    continue;
                }
                var type = typeElement.GetString() ?? "";
                var seq = root.TryGetProperty("seq", out var seqElement) && seqElement.TryGetInt32(out var parsedSeq)
                    ? parsedSeq
                    : -1;
                switch (type)
                {
                    case "session":
                        if (root.TryGetProperty("cwd", out var cwdElement))
                        {
                            workspace = cwdElement.GetString() ?? "";
                        }
                        if (root.TryGetProperty("id", out var idElement))
                        {
                            sessionId = idElement.GetString() ?? "";
                        }
                        break;
                    case "turn/start":
                        lastTurnStart = seq;
                        break;
                    case "turn/end":
                        lastTurnEnd = seq;
                        break;
                    case "approval/asked":
                        lastApprovalAsked = seq;
                        break;
                    case "approval/decided":
                        lastApprovalDecided = seq;
                        break;
                    case "assistant/message":
                        assistantMessages++;
                        if (root.TryGetProperty("data", out var dataElement)
                            && dataElement.TryGetProperty("usage", out var usageElement)
                            && usageElement.ValueKind == JsonValueKind.Object)
                        {
                            totalTokens += ReadLong(usageElement, "totalTokens");
                            inputTokens += ReadLong(usageElement, "inputTokens");
                            outputTokens += ReadLong(usageElement, "outputTokens");
                            cacheReadTokens += ReadLong(usageElement, "cacheReadTokens");
                        }
                        break;
                }
            }
            catch (JsonException)
            {
                // Skip a malformed line; the rest of the log is still useful.
            }
        }

        var inTurn = lastTurnStart > lastTurnEnd;
        var waitingApproval = lastApprovalAsked > lastApprovalDecided;
        var status = !inTurn ? "待命" : waitingApproval ? "等待授权" : "工作中";
        return new DshSnapshot
        {
            AgentStatus = status,
            TotalTokens = totalTokens,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            CacheReadTokens = cacheReadTokens,
            AssistantMessages = assistantMessages,
            Workspace = workspace,
            SessionId = sessionId,
        };
    }

    private static long ReadLong(JsonElement element, string property)
    {
        if (element.TryGetProperty(property, out var value) && value.TryGetInt64(out var number))
        {
            return number;
        }
        return 0;
    }
}
