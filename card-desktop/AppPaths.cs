using System;
using System.Collections.Generic;
using System.IO;

namespace CardDesk;

public static class AppPaths
{
    private static string? _dataDirectory;

    public static string DataDirectory
    {
        get
        {
            if (_dataDirectory is null)
            {
                _dataDirectory = Resolve();
            }
            return _dataDirectory;
        }
    }

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string LogFile => Path.Combine(DataDirectory, "carddesk.log");
    public static string CommandFile => Path.Combine(DataDirectory, "command.txt");

    private static string Resolve()
    {
        var candidates = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CardDesk"),
            Path.Combine(AppContext.BaseDirectory, "data"),
            Path.Combine(Path.GetTempPath(), "CardDesk"),
        };
        foreach (var candidate in candidates)
        {
            try
            {
                Directory.CreateDirectory(candidate);
                var probe = Path.Combine(candidate, ".write-probe-" + Environment.ProcessId);
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return candidate;
            }
            catch
            {
                // Try the next writable location.
            }
        }
        return Path.Combine(Path.GetTempPath(), "CardDesk");
    }
}
