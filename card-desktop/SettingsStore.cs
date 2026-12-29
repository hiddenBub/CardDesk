using System;
using System.IO;
using System.Text.Json;

namespace CardDesk;

public static class SettingsStore
{
    public static string FilePath => AppPaths.SettingsFile;

    public static DeskSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<DeskSettings>(File.ReadAllText(FilePath));
                if (loaded is not null)
                {
                    AppCatalog.RefreshInstalledTargets();
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // A broken or partial settings file must never prevent the shell from starting.
        }
        var defaults = new DeskSettings();
        defaults.Normalize();
        return defaults;
    }

    public static void Save(DeskSettings settings)
    {
        try
        {
            settings.Normalize();
            Directory.CreateDirectory(AppPaths.DataDirectory);
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch
        {
            // Settings persistence is best effort; the current session stays usable.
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
}
