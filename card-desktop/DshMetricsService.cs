using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
    private readonly Decompressor _decompressor = new();
    private DateTime _lastAttemptUtc = DateTime.MinValue;
    private DateTime _lastWriteUtc = DateTime.MinValue;
    private long _lastLength = -1;
    private string _lastFile = "";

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
                Snapshot = new DshSnapshot { AgentStatus = "未连接", UpdatedAt = DateTime.Now };
                return;
            }

            var latest = new DirectoryInfo(sessions)
                .EnumerateFiles("session.v4.jsonl.zstd", SearchOption.AllDirectories)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .FirstOrDefault();
            if (latest is null)
            {
                Snapshot = new DshSnapshot { AgentStatus = "未连接", UpdatedAt = DateTime.Now };
                return;
            }

            if (latest.FullName == _lastFile && latest.LastWriteTimeUtc == _lastWriteUtc && latest.Length == _lastLength)
            {
                return;
            }

            var compressed = File.ReadAllBytes(latest.FullName);
            var decompressed = _decompressor.Unwrap(compressed);
            var text = Encoding.UTF8.GetString(decompressed);
            var snapshot = Parse(text);
            snapshot.SessionFile = latest.FullName;
            snapshot.UpdatedAt = DateTime.Now;
            Snapshot = snapshot;
            _lastFile = latest.FullName;
            _lastWriteUtc = latest.LastWriteTimeUtc;
            _lastLength = latest.Length;
        }
        catch
        {
            // The session file may be mid-write or partially compressed. Keep the last good snapshot.
        }
    }

    private static DshSnapshot Parse(string text)
    {
        long totalTokens = 0, inputTokens = 0, outputTokens = 0, cacheReadTokens = 0;
        var assistantMessages = 0;
        var lastTurnStart = -1;
        var lastTurnEnd = -1;
        var lastApprovalAsked = -1;
        var lastApprovalDecided = -1;
        var workspace = "";
        var sessionId = "";

        using var reader = new StringReader(text);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0)
            {
                continue;
            }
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
