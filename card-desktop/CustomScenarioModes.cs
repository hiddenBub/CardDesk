using System;
using System.Collections.Generic;
using System.Linq;

namespace CardDesk;

/// <summary>A user-defined scenario preset: a short label plus three app keys.</summary>
public sealed class CustomScenarioMode
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public List<string> AppKeys { get; set; } = new();

    public CustomScenarioMode Clone() => new()
    {
        Id = Id,
        Label = Label,
        AppKeys = (AppKeys ?? new()).ToList(),
    };
}

/// <summary>
/// Validation and resolution for user-defined scenario modes. A custom mode
/// holds a short label and exactly three distinct application keys; it is
/// resolved into real ModeTargets through AppCatalog when the rail needs it.
/// </summary>
public static class CustomScenarioModes
{
    public const int MaxCount = 2;
    public const int MaxLabelLength = 6;

    private static readonly HashSet<string> ReservedIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "custom", "default", "programming", "copywriting",
    };

    public static List<CustomScenarioMode> Normalize(IEnumerable<CustomScenarioMode>? source)
    {
        var result = new List<CustomScenarioMode>();
        var usedIds = new HashSet<string>(ReservedIds, StringComparer.OrdinalIgnoreCase);
        foreach (var raw in source ?? Enumerable.Empty<CustomScenarioMode>())
        {
            if (raw is null || result.Count >= MaxCount) continue;
            var label = (raw.Label ?? "").Trim();
            if (label.Length == 0) continue;
            if (label.Length > MaxLabelLength) label = label[..MaxLabelLength];
            var keys = new List<string>();
            foreach (var rawKey in raw.AppKeys ?? new List<string>())
            {
                var key = (rawKey ?? "").Trim().ToLowerInvariant();
                if (key.Length == 0 || keys.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
                if (AppCatalog.Get(key) is null) continue;
                keys.Add(key);
                if (keys.Count == 3) break;
            }
            if (keys.Count != 3) continue;
            var id = (raw.Id ?? "").Trim().ToLowerInvariant();
            if (!IsValidId(id) || usedIds.Contains(id))
            {
                id = "custom-" + Guid.NewGuid().ToString("N")[..8];
            }
            usedIds.Add(id);
            result.Add(new CustomScenarioMode
            {
                Id = id,
                Label = label,
                AppKeys = keys,
            });
        }
        return result;
    }

    public static List<ScenarioMode> Resolve(IEnumerable<CustomScenarioMode>? modes)
    {
        var result = new List<ScenarioMode>();
        foreach (var mode in modes ?? Enumerable.Empty<CustomScenarioMode>())
        {
            var targets = new List<ModeTarget>();
            foreach (var key in mode.AppKeys ?? new List<string>())
            {
                var target = AppCatalog.Get(key);
                if (target is not null) targets.Add(target);
            }
            if (targets.Count != 3) continue;
            result.Add(new ScenarioMode(
                mode.Id,
                mode.Label,
                string.Join("、", targets.Select(target => target.Label)),
                IconKind.Grid,
                targets.ToArray()));
        }
        return result;
    }

    private static bool IsValidId(string id)
    {
        if (id.Length == 0 || id.Length > 40) return false;
        foreach (var ch in id)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '-' && ch != '_') return false;
        }
        return true;
    }
}
