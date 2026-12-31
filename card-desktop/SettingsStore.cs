using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CardDesk;

/// <summary>
/// Settings persistence with atomic replace, a last-good backup (.bak) and a
/// per-session startup backup. A corrupt or half-written main file falls back
/// to the newest readable backup instead of silently resetting the user's
/// layout to defaults.
/// </summary>
public static class SettingsStore
{
    public static string FilePath => AppPaths.SettingsFile;
    public static string BackupPath => FilePath + ".bak";
    public static string StartupBackupPath => Path.Combine(AppPaths.DataDirectory, "settings.startup-backup.json");

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static DeskSettings Load()
    {
        foreach (var candidate in new[] { FilePath, BackupPath, StartupBackupPath })
        {
            var loaded = TryLoadFile(candidate);
            if (loaded is null) continue;
            if (!string.Equals(candidate, FilePath, StringComparison.OrdinalIgnoreCase))
            {
                // Preserve the corrupt primary for inspection before the next save replaces it.
                try { File.Copy(FilePath, FilePath + ".corrupt", overwrite: true); } catch { }
                AppLog.Warn($"Settings: primary unreadable, loaded {Path.GetFileName(candidate)}");
            }
            AppCatalog.RefreshInstalledTargets();
            loaded.Normalize();
            return loaded;
        }
        var defaults = new DeskSettings();
        defaults.Normalize();
        return defaults;
    }

    private static DeskSettings? TryLoadFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return null;
            return JsonSerializer.Deserialize<DeskSettings>(text);
        }
        catch (Exception error)
        {
            AppLog.Warn($"Settings: cannot read {Path.GetFileName(path)}: {error.Message}");
            return null;
        }
    }

    public static void Save(DeskSettings settings)
    {
        try
        {
            settings.Normalize();
            Directory.CreateDirectory(AppPaths.DataDirectory);
            var json = JsonSerializer.Serialize(settings, WriteOptions);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(FilePath))
            {
                // Atomic replace; the previous main file becomes the .bak backup.
                File.Replace(temp, FilePath, BackupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temp, FilePath);
            }
        }
        catch (Exception error)
        {
            // Settings persistence is best effort; the current session stays usable.
            AppLog.Warn("Settings: save failed " + error.Message);
        }
    }

    /// <summary>
    /// Takes a copy of the last known-good settings once per process start,
    /// before any UI or controller changes this session. This remains stable
    /// even though Save() rotates its own .bak on every save.
    /// </summary>
    public static void EnsureStartupBackup()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var loaded = TryLoadFile(FilePath);
            if (loaded is null) return;
            var current = File.ReadAllBytes(FilePath);
            if (File.Exists(StartupBackupPath))
            {
                try
                {
                    var existing = File.ReadAllBytes(StartupBackupPath);
                    if (existing.Length == current.Length && existing.AsSpan().SequenceEqual(current)) return;
                }
                catch { }
            }
            File.Copy(FilePath, StartupBackupPath, overwrite: true);
        }
        catch (Exception error)
        {
            AppLog.Warn("Settings: startup backup failed " + error.Message);
        }
    }

    public static string SettingsHash()
    {
        try
        {
            if (!File.Exists(FilePath)) return "(none)";
            var bytes = SHA256.HashData(File.ReadAllBytes(FilePath));
            return Convert.ToHexString(bytes).Substring(0, 16);
        }
        catch
        {
            return "(error)";
        }
    }

    public static bool LoadRunAsAdministratorFlag()
    {
        try
        {
            if (!File.Exists(FilePath)) return false;
            var loaded = JsonSerializer.Deserialize<DeskSettings>(File.ReadAllText(FilePath));
            return loaded?.RunAsAdministrator == true;
        }
        catch
        {
            return false;
        }
    }

    public static (string Theme, string Language) LoadUiPreferences()
    {
        try
        {
            var loaded = TryLoadFile(FilePath);
            if (loaded is not null)
            {
                return (
                    string.Equals((loaded.Theme ?? "").Trim(), "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark",
                    string.Equals((loaded.Language ?? "").Trim(), "en-US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN");
            }
        }
        catch
        {
        }
        return ("dark", "zh-CN");
    }
}
