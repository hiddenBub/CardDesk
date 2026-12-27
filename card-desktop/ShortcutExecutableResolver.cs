using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace CardDesk;

/// <summary>
/// Resolves Start-menu shortcuts / shell AppIDs to the desktop executable they
/// actually launch. This lets packaged-looking shell AppIDs such as
/// Anysphere.Cursor still match the running desktop process.
/// </summary>
internal static class ShortcutExecutableResolver
{
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, uint flags);
    }

    [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid clsid);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropVariant
    {
        public ushort VariantType;
        public ushort Reserved1, Reserved2, Reserved3;
        public IntPtr Value;
        public IntPtr Reserved4;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    private static readonly object Sync = new();
    private static Dictionary<string, string>? _byStem;
    private static Dictionary<string, string>? _byIdentity;

    public static string? Resolve(InstalledAppInfo app)
    {
        EnsureIndex();
        var candidates = new List<string?>
        {
            app.AppId,
            Path.GetFileNameWithoutExtension(app.AppId),
            pathStem(app.ShortcutPath),
            app.Name,
            LeafName(app.Name),
        };
        foreach (var key in candidates)
        {
            var normalized = Normalize(key);
            if (normalized.Length == 0) continue;
            if (_byIdentity!.TryGetValue(normalized, out var exact)) return exact;
            if (_byStem!.TryGetValue(normalized, out var byName)) return byName;
        }
        // Fall back to a full shortcut path if the app row carries one.
        return ResolveShortcutPath(app.ShortcutPath);
    }

    private static void EnsureIndex()
    {
        lock (Sync)
        {
            if (_byStem is not null) return;
            _byStem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _byIdentity = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            };
            foreach (var root in roots)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                    foreach (var path in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                    {
                        var (target, aumid) = Read(path);
                        if (string.IsNullOrEmpty(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                        var stem = Normalize(pathStem(path));
                        if (stem.Length > 0) _byStem.TryAdd(stem, target);
                        var id = Normalize(aumid);
                        if (id.Length > 0) _byIdentity.TryAdd(id, target);
                    }
                }
                catch
                {
                    // Scanning one inaccessible/unusual shortcut must not break the rest.
                }
            }
        }
    }

    private static string? ResolveShortcutPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var (target, _) = Read(path);
        return string.IsNullOrEmpty(target) ? null : target;
    }

    private static (string Target, string Aumid) Read(string path)
    {
        try
        {
            var objectType = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"));
            if (objectType is null) return ("", "");
            var instance = Activator.CreateInstance(objectType)!;
            object current = instance;
            try
            {
                // Bind by IID on the same COM object: PowerShell's __ComObject wrapper
                // cannot be cast directly, while interface query works for RCWs.
                var persist = (IPersistFile)current;
                persist.Load(path, 0);
                var link = (IShellLinkW)current;
                var file = new StringBuilder(1024);
                link.GetPath(file, file.Capacity, IntPtr.Zero, 0);
                var aumid = "";
                if (current is IPropertyStore store)
                {
                    var key = new PropertyKey
                    {
                        FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
                        PropertyId = 5,
                    };
                    if (store.GetValue(ref key, out var value) == 0)
                    {
                        try
                        {
                            if (value.VariantType == 31 && value.Value != IntPtr.Zero)
                                aumid = Marshal.PtrToStringUni(value.Value) ?? "";
                        }
                        finally
                        {
                            PropVariantClear(ref value);
                        }
                    }
                }
                return (file.ToString(), aumid);
            }
            finally
            {
                if (Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
            }
        }
        catch
        {
            return ("", "");
        }
    }

    private static string pathStem(string? path)
    {
        return string.IsNullOrWhiteSpace(path) ? "" : Path.GetFileNameWithoutExtension(path);
    }

    private static string LeafName(string? value)
    {
        var s = (value ?? "").Trim();
        var slash = Math.Max(s.LastIndexOf('\\'), s.LastIndexOf('/'));
        return slash >= 0 ? s.Substring(slash + 1) : s;
    }

    private static string Normalize(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant();
    }
}
