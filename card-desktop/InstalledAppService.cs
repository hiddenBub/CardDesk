using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace CardDesk;

public static class InstalledAppService
{
    private static List<InstalledAppInfo>? _cache;

    public static IReadOnlyList<InstalledAppInfo> GetAll()
    {
        if (_cache is not null)
        {
            return _cache;
        }
        var result = new List<InstalledAppInfo>();
        var iconCache = new Dictionary<string, BitmapSource?>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; Get-StartApps | Select-Object Name,AppID | ConvertTo-Json -Compress\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using var process = Process.Start(start);
            if (process is not null)
            {
                var json = process.StandardOutput.ReadToEnd();
                process.WaitForExit(12000);
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var element in document.RootElement.EnumerateArray())
                    {
                        var before = result.Count;
                        AddFromJson(result, element);
                        if (result.Count > before)
                        {
                            AttachIcon(result[^1], iconCache);
                        }
                    }
                }
                else if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var before = result.Count;
                    AddFromJson(result, document.RootElement);
                    if (result.Count > before)
                    {
                        AttachIcon(result[^1], iconCache);
                    }
                }
            }
        }
        catch
        {
        }
        if (result.Count == 0)
        {
            AddShortcutFallback(result);
        }
        var beforeFilterCount = result.Count;
        _cache = result
            .Where(item => !string.IsNullOrWhiteSpace(item.Name) && !AppCatalog.IsSelfApp(item))
            .GroupBy(item => item.Name + "\u001f" + item.AppId + "\u001f" + item.ShortcutPath)
            .Select(group => group.First())
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        AppLog.Write($"AppCatalog: raw={beforeFilterCount} filtered={_cache.Count}");
        return _cache;
    }

    private static void AttachIcon(InstalledAppInfo app, Dictionary<string, BitmapSource?> cache)
    {
        var path = ResolveIconTarget(app);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }
        if (!cache.TryGetValue(path, out var icon))
        {
            icon = ExtractIcon(path);
            cache[path] = icon;
        }
        app.IconSource = icon;
    }

    private static string ResolveIconTarget(InstalledAppInfo app)
    {
        var resolvedKnownFolder = !string.IsNullOrWhiteSpace(app.AppId)
            ? AppCatalog.ResolveKnownFolderPath(app.AppId)
            : null;
        if (!string.IsNullOrWhiteSpace(resolvedKnownFolder))
        {
            return resolvedKnownFolder;
        }
        if (!string.IsNullOrWhiteSpace(app.AppId)
            && (app.AppId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || File.Exists(app.AppId)))
        {
            return app.AppId;
        }
        return "shell:AppsFolder\\" + app.AppId;
    }

    private static BitmapSource? ExtractIcon(string target)
    {
        var path = target;
        if (!target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            && File.Exists(target))
        {
            var folder = Path.GetDirectoryName(target);
            var name = Path.GetFileNameWithoutExtension(target).ToLowerInvariant();
            if (name == "uninstall" || name == "uninst" || name == "unin")
            {
                return null;
            }
        }
        try
        {
            var iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out IShellItemImageFactory factory);
            IShellItemImageFactory local = factory;
            try
            {
                var size = new SIZE { cx = 64, cy = 64 };
                var hr = local.GetImage(size, 0, out var hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    return null;
                }
                try
                {
                    var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
                finally
                {
                    Native.DeleteObject(hBitmap);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(local);
            }
        }
        catch
        {
            return null;
        }
    }

    public static BitmapSource? GetIconForPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try { return ExtractIcon(path); }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindCtx, ref Guid riid, out IShellItemImageFactory factory);

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage([In] SIZE size, [In] int flags, out IntPtr hBitmap);
    }

    private static void AddFromJson(List<InstalledAppInfo> result, JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }
        var name = element.TryGetProperty("Name", out var nameElement) ? nameElement.GetString() ?? "" : "";
        var appId = element.TryGetProperty("AppID", out var idElement) ? idElement.GetString() ?? "" : "";
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(appId))
        {
            return;
        }
        var trimmedName = name.Trim();
        var trimmedId = appId.Trim();
        if (IsNonApplicationEntry(trimmedName, trimmedId))
        {
            return;
        }
        result.Add(new InstalledAppInfo { Name = trimmedName, AppId = trimmedId });
    }

    private static bool IsNonApplicationEntry(string name, string appId)
    {
        if (appId.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || appId.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        var lowerId = appId.ToLowerInvariant();
        if (lowerId.EndsWith(".url") || lowerId.EndsWith(".chm")
            || lowerId.EndsWith(".html") || lowerId.EndsWith(".htm")
            || lowerId.EndsWith(".txt") || lowerId.EndsWith(".rtf"))
        {
            return true;
        }
        var leaf = appId.Replace('/', '\\');
        var slash = leaf.LastIndexOf('\\');
        if (slash >= 0)
        {
            leaf = leaf.Substring(slash + 1);
        }
        var leafLower = leaf.ToLowerInvariant();
        if (leafLower.StartsWith("uninstall") || leafLower.StartsWith("uninst")
            || leafLower.StartsWith("unin.") || leafLower.StartsWith("unistall"))
        {
            return true;
        }
        var lowerName = name.Trim().ToLowerInvariant();
        if (lowerName.StartsWith("卸载") || lowerName.StartsWith("uninstall")
            || lowerName.StartsWith("remove ") || lowerName.StartsWith("帮助")
            || lowerName.StartsWith("help") || lowerName == "get help"
            || lowerName == "feedback hub" || lowerName.StartsWith("read online")
            || lowerName.StartsWith("read local") || lowerName.StartsWith("git faqs")
            || lowerName.StartsWith("git release notes")
            || lowerName.Contains("customer care center") || lowerName.StartsWith("other eltima")
            || lowerName.EndsWith(" homepage") || lowerName.Contains("官网")
            || lowerName.EndsWith("主页") || lowerName.Contains("documentation")
            || lowerName.Contains("user manual"))
        {
            return true;
        }
        return false;
    }

    private static void AddShortcutFallback(List<InstalledAppInfo> result)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
        };
        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var path in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    result.Add(new InstalledAppInfo { Name = name, ShortcutPath = path });
                }
            }
        }
    }

    public static void Launch(InstalledAppInfo app)
    {
        if (!string.IsNullOrWhiteSpace(app.ShortcutPath) && File.Exists(app.ShortcutPath))
        {
            Process.Start(new ProcessStartInfo(app.ShortcutPath) { UseShellExecute = true });
            return;
        }
        if (string.IsNullOrWhiteSpace(app.AppId))
        {
            return;
        }
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "shell:AppsFolder\\" + app.AppId,
            UseShellExecute = true,
        });
    }
}
