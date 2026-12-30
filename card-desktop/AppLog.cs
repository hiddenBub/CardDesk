using System;
using System.IO;

namespace CardDesk;

/// <summary>
/// Process-wide file log with levels and size-based rotation. High-frequency
/// animation tracing uses Debug and is disabled unless CARDDESK_LOG_LEVEL=debug
/// is set, so long-running sessions do not grow the log unboundedly.
/// </summary>
public static class AppLog
{
    private const long RotationBytes = 4 * 1024 * 1024;
    private const int MaxArchives = 3;
    private static readonly object Sync = new();

    private static bool DebugEnabled =>
        string.Equals(Environment.GetEnvironmentVariable("CARDDESK_LOG_LEVEL"), "debug", StringComparison.OrdinalIgnoreCase);

    public static void Write(string message) => WriteLevel("INFO", message);

    public static void Warn(string message) => WriteLevel("WARN", message);

    public static void Error(string message) => WriteLevel("ERROR", message);

    public static void Debug(string message)
    {
        if (DebugEnabled) WriteLevel("DEBUG", message);
    }

    private static void WriteLevel(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                RotateIfNeeded();
                File.AppendAllText(AppPaths.LogFile,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never break the shell.
        }
    }

    private static void RotateIfNeeded()
    {
        var path = AppPaths.LogFile;
        if (!File.Exists(path)) return;
        var length = new FileInfo(path).Length;
        if (length < RotationBytes) return;
        for (var i = MaxArchives; i >= 1; i--)
        {
            var target = path + "." + i;
            var source = i == 1 ? path : path + "." + (i - 1);
            if (i == MaxArchives && File.Exists(target))
            {
                try { File.Delete(target); } catch { }
            }
            if (!File.Exists(source)) continue;
            try
            {
                if (File.Exists(target)) File.Delete(target);
                File.Move(source, target);
            }
            catch
            {
                // If an archive is locked, keep appending to the live file.
                return;
            }
        }
    }
}
