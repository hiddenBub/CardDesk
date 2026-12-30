using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace CardDesk;

/// <summary>
/// Universal card app -> top-level window resolver. Scores immutable identity
/// (AUMID, executable path/process) ahead of mutable titles; static targets keep
/// their existing process aliases. A minimum score prevents approximate title
/// or substring matches from silently binding an unrelated running window.
/// </summary>
public static class ApplicationWindowResolver
{
    public const int MinimumMatchScore = 300;

    private sealed class TargetProfile
    {
        public string Key = "";
        public string Label = "";
        public string ExecutableImage = "";
        public string ExecutableName = "";
        public bool HasExecutable;
        public bool IsPackageIdentity;
        public string[] Patterns = Array.Empty<string>();
        public string[] Tokens = Array.Empty<string>();
    }

    // Target matching runs hundreds of times per scan; the executable hint,
    // normalized patterns and label tokens never change for a given immutable
    // ModeTarget instance, so resolve them once.
    private static readonly ConditionalWeakTable<ModeTarget, TargetProfile> Profiles = new();

    private static TargetProfile ProfileFor(ModeTarget target)
    {
        return Profiles.GetValue(target, BuildProfile);
    }

    private static TargetProfile BuildProfile(ModeTarget target)
    {
        var executable = AppCatalog.ResolveExecutableHint(target);
        var hasExecutable = !string.IsNullOrWhiteSpace(executable);
        var image = hasExecutable ? executable!.Replace('/', '\\').Trim() : "";
        var tokens = new List<string>();
        if (!hasExecutable)
        {
            foreach (Match match in Regex.Matches(labelOrIdentity(target), "[a-z0-9][a-z0-9-]{2,}"))
            {
                tokens.Add(match.Value);
            }
        }
        var key = (target.Key ?? "").Trim();
        return new TargetProfile
        {
            Key = key,
            Label = (target.Label ?? "").Trim(),
            ExecutableImage = image,
            ExecutableName = hasExecutable ? NormalizeProcess(Path.GetFileNameWithoutExtension(image)) : "",
            HasExecutable = hasExecutable,
            IsPackageIdentity = key.Contains('!') || key.Contains('_'),
            Patterns = (target.ProcessPatterns ?? Array.Empty<string>()).Select(NormalizeProcess).ToArray(),
            Tokens = tokens.ToArray(),
        };
    }

    public static bool IsMatch(ModeTarget target, WindowCandidate candidate)
    {
        return Score(target, candidate) >= MinimumMatchScore;
    }

    public static IntPtr FindBest(ModeTarget target, IReadOnlyList<WindowCandidate> candidates, IReadOnlyCollection<IntPtr> used)
    {
        WindowCandidate? best = null;
        var bestScore = MinimumMatchScore - 1;
        var bestRank = -1;
        foreach (var candidate in candidates)
        {
            if (used.Contains(candidate.Handle)) continue;
            var score = Score(target, candidate);
            if (score < MinimumMatchScore) continue;
            var rank = TieRank(target, candidate);
            var take = best is null
                || score > bestScore
                || (score == bestScore && rank > bestRank)
                || (score == bestScore && rank == bestRank && best.IsMinimized && !candidate.IsMinimized);
            if (!take) continue;
            best = candidate;
            bestScore = score;
            bestRank = rank;
        }
        return best?.Handle ?? IntPtr.Zero;
    }

    public static int TieRank(ModeTarget target, WindowCandidate candidate)
    {
        var title = (candidate.Title ?? "").Trim();
        var label = (target.Label ?? "").Trim();
        var process = NormalizeProcess(candidate.ProcessName);
        var normalizedTitle = NormalizeProcess(title);
        var rank = 0;
        if (title.Length > 0 && label.Length > 0)
        {
            if (title.Equals(label, StringComparison.OrdinalIgnoreCase)) rank += 8;
            else if (title.StartsWith(label + " ", StringComparison.OrdinalIgnoreCase)
                || title.StartsWith(label + " -", StringComparison.Ordinal)
                || title.StartsWith(label + " —", StringComparison.Ordinal)
                || title.StartsWith(label + "｜", StringComparison.Ordinal))
                rank += 4;
            else if (title.Contains(label, StringComparison.OrdinalIgnoreCase))
                rank += 2;
        }
        if (normalizedTitle.Length > 0 && process.Length > 0)
        {
            if (normalizedTitle.Equals(process, StringComparison.OrdinalIgnoreCase)) rank += 6;
            else if (normalizedTitle.StartsWith(process + " ", StringComparison.OrdinalIgnoreCase)
                || normalizedTitle.StartsWith(process + " -", StringComparison.Ordinal)
                || normalizedTitle.StartsWith(process + "—", StringComparison.Ordinal)
                || normalizedTitle.StartsWith(process + ":", StringComparison.Ordinal))
                rank += 3;
            else if (normalizedTitle.Contains(process, StringComparison.OrdinalIgnoreCase))
                rank += 1;
        }
        return rank;
    }

    public static WindowCandidate? FindBestCandidate(ModeTarget target, IReadOnlyList<WindowCandidate> candidates, IReadOnlyCollection<IntPtr> used)
    {
        var handle = FindBest(target, candidates, used);
        return handle == IntPtr.Zero ? null : candidates.FirstOrDefault(candidate => candidate.Handle == handle);
    }

    public static int Score(ModeTarget target, WindowCandidate candidate)
    {
        var profile = ProfileFor(target);
        var aumid = (candidate.AppUserModelId ?? "").Trim();
        var key = profile.Key;
        var process = NormalizeProcess(candidate.ProcessName);
        var title = (candidate.Title ?? "").Trim();

        // 1. Immutable shell application identity (best for UWP / packaged apps).
        if (aumid.Length > 0 && key.Length > 0)
        {
            if (aumid.Equals(key, StringComparison.OrdinalIgnoreCase)
                || aumid.Equals("aumid:" + key, StringComparison.OrdinalIgnoreCase))
            {
                return 1000;
            }
        }

        // 2. Executable identity: exact full image path, then image/process basename.
        if (profile.HasExecutable)
        {
            var actualImage = (candidate.ImagePath ?? "").Replace('/', '\\').Trim();
            if (actualImage.Length > 0 && actualImage.Equals(profile.ExecutableImage, StringComparison.OrdinalIgnoreCase))
            {
                return 960;
            }
            if (profile.ExecutableName.Length > 0 && profile.ExecutableName == process)
            {
                return 930;
            }
        }

        // 3. Static target process aliases (dsh -> DeepSeek Harness, etc.).
        // ApplicationFrameHost windows without a readable AUMID must not fall
        // through to a generic process-name heuristic; the host process is
        // shared by every UWP app.
        if (process == "applicationframehost") return 0;
        var patterns = profile.Patterns;
        foreach (var rawPattern in patterns)
        {
            var pattern = rawPattern;
            if (pattern.Length < 2) continue;
            if (pattern == process) return 900;
        }
        foreach (var rawPattern in patterns)
        {
            var pattern = rawPattern;
            if (pattern.Length < 4 || pattern is "microsoft.windows" or "microsoft.office") continue;
            // Avoid broad process substring false-positive unless the pattern is a
            // concrete binary/name (contains no dotted package namespace).
            if (!pattern.Contains('.') && pattern.Length >= 4 && process.Contains(pattern, StringComparison.Ordinal))
            {
                return 850;
            }
        }

        // 4. Exact / token title match for unpackaged shell entries whose exe
        // could not be inferred from a Start Menu shortcut.
        // Shell launchers sometimes start a child process whose binary name
        // differs from the shortcut executable (e.g. WPS Office -> wps.exe).
        // Match distinctive alphanumeric tokens at the start of a process name.
        if (!profile.HasExecutable)
        {
            foreach (var token in profile.Tokens)
            {
                if (token is "office" or "windows" or "microsoft" or "desktop" or "client" or "config") continue;
                if (process.Equals(token, StringComparison.OrdinalIgnoreCase)
                    || (token.Length >= 5 && process.StartsWith(token, StringComparison.Ordinal)))
                    return 700;
            }
        }

        var label = profile.Label;
        // A real packaged/UWP identity must match its own package, not a
        // different app whose window happens to show a similar title.
        if (!profile.IsPackageIdentity && label.Length >= 2 && title.Length > 0)
        {
            if (title.Equals(label, StringComparison.OrdinalIgnoreCase)) return 690;
            if (title.StartsWith(label + " ", StringComparison.OrdinalIgnoreCase)
                || title.StartsWith(label + " -", StringComparison.OrdinalIgnoreCase)
                || title.StartsWith(label + " —", StringComparison.Ordinal)
                || title.StartsWith(label + "｜", StringComparison.Ordinal)
                || title.Contains(" " + label + " ", StringComparison.OrdinalIgnoreCase))
            {
                return 610;
            }
        }

        if (process == "systemsettings"
            && (title.Contains("Settings", StringComparison.OrdinalIgnoreCase) || title.Contains("设置", StringComparison.Ordinal)))
        {
            // The modern Settings app can surface as SystemSettings directly.
            return 760;
        }

        return 0;
    }

    private static string NormalizeProcess(string? name)
    {
        var value = (name ?? "").Trim().ToLowerInvariant();
        if (value.EndsWith(".exe", StringComparison.Ordinal)) value = value.Substring(0, value.Length - 4);
        return value;
    }

    private static string labelOrIdentity(ModeTarget target)
    {
        var id = (target.Key ?? "").Trim();
        var bang = id.LastIndexOf('!');
        var leaf = bang >= 0 ? id.Substring(bang + 1) : id;
        var slash = Math.Max(leaf.LastIndexOf('\\'), leaf.LastIndexOf('/'));
        if (slash >= 0) leaf = leaf.Substring(slash + 1);
        return ((target.Label ?? "") + " " + leaf).ToLowerInvariant();
    }
}
