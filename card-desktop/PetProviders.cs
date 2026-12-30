using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CardDesk;

/// <summary>
/// Resolves which directories supply desktop-pet sprites and peek art. A
/// configured custom directory is tried first and, when unusable, loading
/// falls back to the built-in chain so a missing or renamed folder never
/// breaks the pet.
/// </summary>
public static class PetProviders
{
    public const string CustomLabel = "自定义素材";
    public const string DshLabel = "本机 whale-girl";
    public const string BundledLabel = "内置素材";
    public const string FallbackLabel = "内置回退";

    public static readonly string[] PeekSides = { "left", "right", "top", "bottom" };

    public static List<(string Directory, string Label)> BuildAssetRoots(
        string? configuredDirectory, string? dshRoot, string? bundledRoot)
    {
        var roots = new List<(string Directory, string Label)>();
        var configured = (configuredDirectory ?? "").Trim();
        if (configured.Length > 0) roots.Add((configured, CustomLabel));
        if (!string.IsNullOrWhiteSpace(dshRoot)) roots.Add((dshRoot!.Trim(), DshLabel));
        if (!string.IsNullOrWhiteSpace(bundledRoot)) roots.Add((bundledRoot!.Trim(), BundledLabel));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return roots.Where(root => seen.Add(NormalizeDirectory(root.Directory))).ToList();
    }

    public static bool IsUsableAssetRoot(string? directory)
    {
        try
        {
            var dir = (directory ?? "").Trim();
            return dir.Length > 0 && Directory.Exists(dir) && File.Exists(Path.Combine(dir, "idle.png"));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Peek roots: a configured directory replaces the default chain entirely;
    /// an empty configuration keeps the bundled artwork plus the user's
    /// Downloads\desktoppet folder.
    /// </summary>
    public static List<string> BuildPeekRoots(
        string? configuredDirectory, string? bundledCleanRoot, string? userDownloadsRoot)
    {
        var roots = new List<string>();
        var configured = (configuredDirectory ?? "").Trim();
        if (configured.Length > 0)
        {
            roots.Add(configured);
            return roots;
        }
        if (!string.IsNullOrWhiteSpace(bundledCleanRoot)) roots.Add(bundledCleanRoot!.Trim());
        if (!string.IsNullOrWhiteSpace(userDownloadsRoot)) roots.Add(userDownloadsRoot!.Trim());
        return roots;
    }

    public static bool IsUsablePeekRoot(string? directory)
    {
        try
        {
            var dir = (directory ?? "").Trim();
            if (dir.Length == 0 || !Directory.Exists(dir)) return false;
            return PeekSides.Any(side => File.Exists(Path.Combine(dir, side + ".png")));
        }
        catch
        {
            return false;
        }
    }

    private static string NormalizeDirectory(string directory)
    {
        try
        {
            return Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return directory.Trim();
        }
    }
}
