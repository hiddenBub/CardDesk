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
    private const int MaxDecompressedBufferBytes = 64 * 1024 * 1024;
    // Session frames can declare a large final size while the file is still
    // being appended. Unwrap(span) allocates for that declared size (~160MB
    // for the active session even though only ~6MB is available), causing a
    // short-lived LOH spike on every parse. Keep one reusable destination and
    // grow it only when the actual decompressed payload outgrows it.
    private byte[] _decompressedBuffer = new byte[8 * 1024 * 1024];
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
    private DateTime _lastParseLogUtc = DateTime.MinValue;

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
            var decompressed = UnwrapIntoReusableBuffer(compressed);
            var parseStart = Stopwatch.GetTimestamp();
            var previousStatus = Snapshot.AgentStatus;
            var snapshot = ParseJsonl(decompressed);
            snapshot.SessionFile = latest.FullName;
            snapshot.UpdatedAt = DateTime.Now;
            Snapshot = snapshot;
            _pendingParse = false;
            var parseMs = (Stopwatch.GetTimestamp() - parseStart) * 1000.0 / Stopwatch.Frequency;
            // Log the first parse, every status transition, and otherwise at
            // most once a minute: a busy session is re-parsed often and
            // identical normal lines would only add IO and log churn.
            if (_lastParseLogUtc == DateTime.MinValue
                || !string.Equals(previousStatus, snapshot.AgentStatus, StringComparison.Ordinal)
                || (now - _lastParseLogUtc).TotalSeconds >= 60)
            {
                _lastParseLogUtc = now;
                AppLog.Write($"DshMetrics: parsed compressed={compressed.Length / 1024}KB decompressed={decompressed.Length / 1024}KB took={parseMs:0}ms status={snapshot.AgentStatus} tokens={snapshot.TotalTokens} messages={snapshot.AssistantMessages}");
            }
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

    private ReadOnlySpan<byte> UnwrapIntoReusableBuffer(byte[] compressed)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            if (_decompressor.TryUnwrap(compressed, _decompressedBuffer.AsSpan(), out var written))
            {
                return _decompressedBuffer.AsSpan(0, Math.Max(0, written));
            }
            if (_decompressedBuffer.Length >= MaxDecompressedBufferBytes) break;
            var next = (int)Math.Min(MaxDecompressedBufferBytes, (long)_decompressedBuffer.Length * 2);
            _decompressedBuffer = GC.AllocateUninitializedArray<byte>(next);
        }
        // Corrupt data still goes through the normal throwing path; unusually
        // large payloads above the reusable cap keep the previous fallback.
        return _decompressor.Unwrap(compressed);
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
    public static DshSnapshot ParseJsonl(byte[] utf8) => ParseJsonl(new ReadOnlySpan<byte>(utf8));

    /// <summary>
    /// Low-allocation parser for an uncompressed DSH JSONL session log held as
    /// UTF-8 bytes. Each line is streamed with <see cref="Utf8JsonReader"/>:
    /// no per-line DOM, no whole-file string, and property order does not
    /// matter because a line is only applied after it has been read in full.
    /// </summary>
    public static DshSnapshot ParseJsonl(ReadOnlySpan<byte> utf8)
    {
        long totalTokens = 0, inputTokens = 0, outputTokens = 0, cacheReadTokens = 0;
        var assistantMessages = 0;
        var lastTurnStart = -1;
        var lastTurnEnd = -1;
        var lastApprovalAsked = -1;
        var lastApprovalDecided = -1;
        var workspace = "";
        var sessionId = "";

        var offset = 0;
        while (offset < utf8.Length)
        {
            var newlineIndex = utf8.Slice(offset).IndexOf((byte)'\n');
            var lineEnd = newlineIndex < 0 ? utf8.Length : offset + newlineIndex;
            var lineStart = offset;
            // Advance the cursor before any continue so every skip path moves
            // on to the next line.
            offset = newlineIndex < 0 ? utf8.Length : lineEnd + 1;
            if (lineEnd > lineStart && utf8[lineEnd - 1] == (byte)'\r') lineEnd--;
            if (lineStart == 0 && lineEnd >= 3
                && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF)
            {
                lineStart += 3;
            }
            var lineLength = lineEnd - lineStart;
            if (lineLength <= 0) continue;

            try
            {
                var reader = new Utf8JsonReader(utf8.Slice(lineStart, lineLength), isFinalBlock: true, state: default);
                if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                {
                    // A non-object JSON value carries none of the fields below.
                    continue;
                }

                var kind = DshLineKind.None;
                var seq = -1;
                string? lineWorkspace = null;
                string? lineSessionId = null;
                long lineTotalTokens = 0, lineInputTokens = 0, lineOutputTokens = 0, lineCacheReadTokens = 0;

                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndObject)
                    {
                        // Reject trailing content after the root object, as
                        // JsonDocument.Parse did, so a corrupt line is skipped.
                        while (reader.Read())
                        {
                        }
                        break;
                    }
                    if (reader.TokenType != JsonTokenType.PropertyName) break;

                    if (reader.ValueTextEquals("type"u8))
                    {
                        if (!reader.Read()) break;
                        kind = ClassifyLine(ref reader);
                    }
                    else if (reader.ValueTextEquals("seq"u8))
                    {
                        if (!reader.Read()) break;
                        seq = reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var parsedSeq)
                            ? parsedSeq
                            : -1;
                        SkipValue(ref reader);
                    }
                    else if (reader.ValueTextEquals("cwd"u8))
                    {
                        if (!reader.Read()) break;
                        lineWorkspace = ReadStringOrEmpty(ref reader);
                    }
                    else if (reader.ValueTextEquals("id"u8))
                    {
                        if (!reader.Read()) break;
                        lineSessionId = ReadStringOrEmpty(ref reader);
                    }
                    else if (reader.ValueTextEquals("data"u8))
                    {
                        if (!reader.Read()) break;
                        ReadUsage(ref reader, ref lineTotalTokens, ref lineInputTokens, ref lineOutputTokens, ref lineCacheReadTokens);
                    }
                    else
                    {
                        if (!reader.Read()) break;
                        SkipValue(ref reader);
                    }
                }

                // Apply only after the whole line parsed cleanly: usage may
                // precede "type", and a malformed tail must discard the line.
                switch (kind)
                {
                    case DshLineKind.Session:
                        if (lineWorkspace is not null) workspace = lineWorkspace;
                        if (lineSessionId is not null) sessionId = lineSessionId;
                        break;
                    case DshLineKind.TurnStart:
                        lastTurnStart = seq;
                        break;
                    case DshLineKind.TurnEnd:
                        lastTurnEnd = seq;
                        break;
                    case DshLineKind.ApprovalAsked:
                        lastApprovalAsked = seq;
                        break;
                    case DshLineKind.ApprovalDecided:
                        lastApprovalDecided = seq;
                        break;
                    case DshLineKind.AssistantMessage:
                        assistantMessages++;
                        totalTokens += lineTotalTokens;
                        inputTokens += lineInputTokens;
                        outputTokens += lineOutputTokens;
                        cacheReadTokens += lineCacheReadTokens;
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

    private enum DshLineKind
    {
        None,
        Session,
        TurnStart,
        TurnEnd,
        ApprovalAsked,
        ApprovalDecided,
        AssistantMessage,
    }

    private static DshLineKind ClassifyLine(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            // Non-string "type" values match no known event; consume any
            // container so the caller's loop stays aligned.
            SkipValue(ref reader);
            return DshLineKind.None;
        }
        if (reader.ValueTextEquals("session"u8)) return DshLineKind.Session;
        if (reader.ValueTextEquals("turn/start"u8)) return DshLineKind.TurnStart;
        if (reader.ValueTextEquals("turn/end"u8)) return DshLineKind.TurnEnd;
        if (reader.ValueTextEquals("approval/asked"u8)) return DshLineKind.ApprovalAsked;
        if (reader.ValueTextEquals("approval/decided"u8)) return DshLineKind.ApprovalDecided;
        if (reader.ValueTextEquals("assistant/message"u8)) return DshLineKind.AssistantMessage;
        return DshLineKind.None;
    }

    /// <summary>
    /// Reads data.usage into the line-local fields. The reader must sit on the
    /// value of the top-level "data" property; nested objects are skipped by
    /// depth so lookalike "usage" fields inside them are never counted.
    /// </summary>
    private static void ReadUsage(ref Utf8JsonReader reader, ref long totalTokens, ref long inputTokens, ref long outputTokens, ref long cacheReadTokens)
    {
        totalTokens = 0;
        inputTokens = 0;
        outputTokens = 0;
        cacheReadTokens = 0;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            SkipValue(ref reader);
            return;
        }
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) return;
            if (reader.TokenType != JsonTokenType.PropertyName) return;
            if (reader.ValueTextEquals("usage"u8))
            {
                if (!reader.Read()) return;
                ReadUsageObject(ref reader, ref totalTokens, ref inputTokens, ref outputTokens, ref cacheReadTokens);
            }
            else
            {
                if (!reader.Read()) return;
                SkipValue(ref reader);
            }
        }
    }

    private static void ReadUsageObject(ref Utf8JsonReader reader, ref long totalTokens, ref long inputTokens, ref long outputTokens, ref long cacheReadTokens)
    {
        totalTokens = 0;
        inputTokens = 0;
        outputTokens = 0;
        cacheReadTokens = 0;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            SkipValue(ref reader);
            return;
        }
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) return;
            if (reader.TokenType != JsonTokenType.PropertyName) return;
            if (reader.ValueTextEquals("totalTokens"u8))
            {
                if (!reader.Read()) return;
                totalTokens = ReadInt64(ref reader);
            }
            else if (reader.ValueTextEquals("inputTokens"u8))
            {
                if (!reader.Read()) return;
                inputTokens = ReadInt64(ref reader);
            }
            else if (reader.ValueTextEquals("outputTokens"u8))
            {
                if (!reader.Read()) return;
                outputTokens = ReadInt64(ref reader);
            }
            else if (reader.ValueTextEquals("cacheReadTokens"u8))
            {
                if (!reader.Read()) return;
                cacheReadTokens = ReadInt64(ref reader);
            }
            else
            {
                if (!reader.Read()) return;
                SkipValue(ref reader);
            }
        }
    }

    private static long ReadInt64(ref Utf8JsonReader reader)
    {
        var value = reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var number) ? number : 0;
        // Strings, nulls and booleans are already consumed; containers are not.
        SkipValue(ref reader);
        return value;
    }

    private static string ReadStringOrEmpty(ref Utf8JsonReader reader)
    {
        var value = reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : "";
        SkipValue(ref reader);
        return value;
    }

    /// <summary>
    /// Skips the current value when it is a container. Scalar tokens (and
    /// null) are already consumed by the preceding Read, so they are no-ops.
    /// </summary>
    private static void SkipValue(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartObject && reader.TokenType != JsonTokenType.StartArray)
        {
            return;
        }
        // CurrentDepth falls back to the container's own depth only once its
        // matching EndObject/EndArray has been read.
        var depth = reader.CurrentDepth;
        while (reader.Read() && reader.CurrentDepth > depth)
        {
        }
    }
}
