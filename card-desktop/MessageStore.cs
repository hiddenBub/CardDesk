using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CardDesk;

/// <summary>
/// Persistent local notification history and per-source mute rules for the
/// message center. History is capped, newest first, and never leaves this
/// machine. Mute entries are lower-case source labels; a trailing * matches a
/// prefix (for example "微信*").
/// </summary>
public static class MessageStore
{
    public const int MaxMessages = 200;
    public const int MaxMutedSources = 64;

    public static string FilePath => Path.Combine(AppPaths.DataDirectory, "messages.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static List<DeskMessage> Normalize(IEnumerable<DeskMessage>? messages, int max = MaxMessages)
    {
        if (messages is null) return new List<DeskMessage>();
        return messages
            .Where(message => message is not null && !string.IsNullOrWhiteSpace(message.Text))
            .OrderByDescending(message => message.Time)
            .Take(Math.Max(0, max))
            .Select(message => new DeskMessage
            {
                Time = message.Time,
                Source = string.IsNullOrWhiteSpace(message.Source) ? "应用" : message.Source.Trim(),
                Text = message.Text.Trim(),
                Muted = message.Muted,
            })
            .ToList();
    }

    public static List<DeskMessage> Load() => Load(FilePath);

    public static List<DeskMessage> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new List<DeskMessage>();
            var json = File.ReadAllText(path, Encoding.UTF8);
            var items = JsonSerializer.Deserialize<List<DeskMessage>>(json);
            return Normalize(items);
        }
        catch (Exception error)
        {
            AppLog.Warn("MessageStore: load failed " + error.Message);
            return new List<DeskMessage>();
        }
    }

    public static void Save(IEnumerable<DeskMessage>? messages) => Save(FilePath, messages);

    public static void Save(string path, IEnumerable<DeskMessage>? messages)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var items = Normalize(messages);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(items, JsonOptions), new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception error)
        {
            AppLog.Warn("MessageStore: save failed " + error.Message);
        }
    }

    public static List<string> NormalizeSources(IEnumerable<string>? sources)
    {
        return (sources ?? Array.Empty<string>())
            .Select(item => (item ?? "").Trim().ToLowerInvariant())
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxMutedSources)
            .ToList();
    }

    public static bool IsMuted(IEnumerable<string>? mutedSources, string? source)
    {
        var name = (source ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0) return false;
        foreach (var entry in mutedSources ?? Array.Empty<string>())
        {
            var rule = (entry ?? "").Trim().ToLowerInvariant();
            if (rule.Length == 0) continue;
            if (rule.EndsWith("*", StringComparison.Ordinal))
            {
                if (name.StartsWith(rule[..^1], StringComparison.Ordinal)) return true;
            }
            else if (string.Equals(name, rule, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
