using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace CardDesk;

public sealed class WindowCandidate
{
    public IntPtr Handle { get; set; }
    public uint ProcessId { get; set; }
    public string Title { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public string AppUserModelId { get; set; } = "";
    public string ImagePath { get; set; } = "";
    public bool IsMinimized { get; set; }
}

public sealed class ManagedWindow
{
    public IntPtr Handle { get; set; }
    public uint ProcessId { get; set; }
    public string Title { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public int SlotIndex { get; set; }
    public long OriginalStyle { get; set; }
    public long OriginalExStyle { get; set; }
    public Native.WINDOWPLACEMENT OriginalPlacement { get; set; }
    public bool CustomChrome { get; set; }
    public bool DarkTitlebarChanged { get; set; }
    public int DarkTitlebarAttribute { get; set; }
    public int PreviousDarkTitlebar { get; set; }
    public bool IsMinimized { get; set; }
    /// <summary>
    /// True for self-drawn shells whose client area must fill the card body
    /// (Chromium/Qt/mintty). Classic Win32 frames converted to CardDesk chrome
    /// keep their outer window boundary so native menu/status bars stay below
    /// the CardDesk header instead of being pulled under its action buttons.
    /// </summary>
    public bool FitClientToTarget { get; set; } = true;
    public bool CropTitlebar { get; set; }
    /// <summary>True once the window's CardDesk chrome styles have been applied.</summary>
    public bool ChromeApplied { get; set; }
    /// <summary>Height in DIPs of the self-drawn title strip to crop (42 default; measured for UWP hosts).</summary>
    public double CropTitlebarDip { get; set; } = 42.0;
    public bool HasCropRegion { get; set; }
    public bool ClipToCard { get; set; }
    public bool IsSizeConstrained { get; set; }
    public int NaturalWidth { get; set; }
    public int NaturalHeight { get; set; }
    public Native.RECT ClipRect { get; set; }
    public int ClipRadius { get; set; }
    /// <summary>Active peer window whose region was copied while this window is warm-parked.</summary>
    public IntPtr ClippedToPeer;
}

public sealed class WindowManager
{
    private sealed class OriginalWindowState
    {
        public uint ProcessId { get; set; }
        public long Style { get; set; }
        public long ExStyle { get; set; }
        public Native.WINDOWPLACEMENT Placement { get; set; }
        public bool CustomChrome { get; set; }
        public string ProcessName { get; set; } = "";
        public string Title { get; set; } = "";
    }

    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow",
        "ApplicationManager_DesktopShellWindow",
        "EdgeUiInputTopWndClass",
        "DummyDWMListenerWindow",
        "Internet Explorer_Hidden",
        "Tao Thread Event Target",
        "ToolTips_Class32",
        "SysShadow",
        "ForegroundStaging",
        "MultitaskingViewFrame",
        "XamlExplorerHostIslandWindow",
        "Windows.UI.Input.InputSite.WindowClass",
        "IME",
        "MSCTFIME UI",
    };

    private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "CardDesk",
        "TextInputHost",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "SearchHost",
        "LockApp",
    };

    // User-configured processes CardDesk must leave completely alone. Entries
    // are lower-case process names; a trailing * works as a prefix wildcard.
    private static volatile string[] _userExcludedProcesses = Array.Empty<string>();

    public static void SetUserExcludedProcesses(IEnumerable<string>? entries)
    {
        _userExcludedProcesses = (entries ?? Array.Empty<string>())
            .Select(item => (item ?? "").Trim().ToLowerInvariant())
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool IsUserExcludedProcess(string? processName)
    {
        var name = (processName ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0) return false;
        foreach (var entry in _userExcludedProcesses)
        {
            if (entry.EndsWith("*", StringComparison.Ordinal))
            {
                if (name.StartsWith(entry.Substring(0, entry.Length - 1), StringComparison.Ordinal)) return true;
            }
            else if (string.Equals(name, entry, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static readonly HashSet<string> NativeChromeClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "CASCADIA_HOSTING_WINDOW_CLASS",
    };

    public static bool IsApplicationFrameHostClass(string className)
    {
        return string.Equals(className, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSelfDrawnQtClassName(string className)
    {
        // Qt's QWindowIcon top-levels include Qt-drawn title/action bars inside
        // the client even when Windows marks them WS_CAPTION (e.g. Weixin).
        return (className.StartsWith("Qt5", StringComparison.OrdinalIgnoreCase)
                    || className.StartsWith("Qt6", StringComparison.OrdinalIgnoreCase))
               && className.Contains("QWindow", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Classic Windows PowerShell/console host: CardDesk replaces its native caption and clips its client.</summary>
    public static bool IsConsoleShellClass(string className)
    {
        return string.Equals(className, "ConsoleWindowClass", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsNativeFramedWindow(string className, long style)
    {
        if (IsConsoleShellClass(className))
        {
            // ConsoleWindowClass draws a classic native caption that ignores the
            // card mask as a chrome layer and cannot be themed/cropped reliably.
            // Host it with CardDesk custom chrome like Chromium/Qt shells.
            return false;
        }
        if (NativeChromeClasses.Contains(className))
        {
            return true;
        }
        if (string.Equals(className, "Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase))
        {
            // Chromium/Electron shells draw their own tab/address chrome even when the
            // OS initially creates the top-level window with caption/frame styles.
            return false;
        }
        if (IsSelfDrawnQtClassName(className))
        {
            // Qt's QWindowIcon shells paint their own caption/action controls
            // inside the client (Weixin login/main). CardDesk owns the chrome.
            return false;
        }
        if (string.Equals(className, "mintty", StringComparison.OrdinalIgnoreCase))
        {
            // Git Bash's visible top-level window is mintty.exe (the git-bash.exe
            // launcher has no window). Mintty paints its client area itself; let
            // CardDesk own the caption/actions so the card shows the same
            // switch/add/close controls instead of leaving it as an unmanaged or
            // permanently "waiting" card.
            return false;
        }
        // Every ordinary top-level application window is hosted with CardDesk's
        // own caption/actions. This includes classic Win32/WPF/WinForms windows
        // that carry WS_CAPTION and fixed-size dialogs: ApplyCustomChrome removes
        // the real non-client caption, so the card has one consistent header and
        // the client content starts directly below it. Only the shared native
        // shared native host in NativeChromeClasses above (Windows Terminal)
        // keeps its own frame; UWP ApplicationFrameWindow is now hosted through
        // custom chrome too and has its app-drawn title strip measured/cropped.
        return false;
    }

    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private readonly Dictionary<IntPtr, OriginalWindowState> _originalStates = new();
    private HashSet<IntPtr>? _backgroundHidden;

    /// <summary>True when the recovery snapshot on disk should be refreshed.</summary>
    public bool OriginalStatesDirty { get; private set; }

    public void MarkSnapshotPersisted() => OriginalStatesDirty = false;

    /// <summary>Serializable view of every window's unmodified state for crash recovery.</summary>
    public List<RecoveryWindow> ExportOriginalStates()
    {
        return _originalStates.Select(pair => new RecoveryWindow
        {
            Handle = pair.Key.ToInt64(),
            ProcessId = pair.Value.ProcessId,
            Style = pair.Value.Style,
            ExStyle = pair.Value.ExStyle,
            Placement = RecoveryPlacement.From(pair.Value.Placement),
            ProcessName = pair.Value.ProcessName,
            Title = pair.Value.Title,
        }).ToList();
    }

    public void TrackHiddenBackground(HashSet<IntPtr> handles)
    {
        _backgroundHidden = handles;
    }

    public List<WindowCandidate> GetCandidates(bool includeMinimized, bool includeUntrackedHidden = false)
    {
        var candidates = new List<WindowCandidate>();
        Native.EnumWindows((hWnd, _) =>
        {
            var visible = Native.IsWindowVisible(hWnd);
            var trackedHidden = !visible && _backgroundHidden is not null && _backgroundHidden.Contains(hWnd);
            var allowedHidden = !visible && includeMinimized
                && (includeUntrackedHidden || (_backgroundHidden is not null && _backgroundHidden.Contains(hWnd)));
            if (!visible && !allowedHidden)
            {
                return true;
            }
            var minimized = Native.IsIconic(hWnd) || !visible;
            if (minimized && !includeMinimized)
            {
                return true;
            }
            if (Native.GetWindowTextLength(hWnd) <= 0)
            {
                return true;
            }
            if (Native.GetWindow(hWnd, Native.GW_OWNER) != IntPtr.Zero)
            {
                return true;
            }
            var exStyle = Native.GetWindowLongPtr(hWnd, Native.GWL_EXSTYLE).ToInt64();
            if ((exStyle & Native.WS_EX_TOOLWINDOW) != 0
                || (exStyle & Native.WS_EX_NOACTIVATE) != 0
                || (exStyle & Native.WS_EX_TRANSPARENT) != 0)
            {
                return true;
            }
            // Screenshot/region-picker overlays (for example Weixin's Alt+A
            // window) are transient topmost windows covering the monitor. They
            // are not app instances to adopt into a card: doing so resizes and
            // clips the picker to card bounds and makes full-screen capture
            // impossible. Keep them outside card management entirely.
            if (IsTransientTopmostOverlay(hWnd, exStyle))
            {
                return true;
            }
            var className = GetClassName(hWnd);
            if (ExcludedClasses.Contains(className))
            {
                return true;
            }
            if (Native.GetCloaked(hWnd) != 0)
            {
                return true;
            }
            Native.GetWindowThreadProcessId(hWnd, out var processId);
            if (processId == 0 || processId == _ownProcessId)
            {
                return true;
            }
            if (Native.GetWindowRect(hWnd, out var rect)
                && (rect.Width < 280 || rect.Height < 180)
                && ((!minimized) || (!visible && !trackedHidden)))
            {
                // Hidden WinForms/GDI/IME parking windows often inherit an app-like
                // title but have a 0x0/1x1 rectangle. Do not count them as instances.
                return true;
            }
            var processName = GetProcessName(processId);
            if (string.IsNullOrEmpty(processName) || ExcludedProcesses.Contains(processName)
                || IsUserExcludedProcess(processName))
            {
                return true;
            }
            candidates.Add(new WindowCandidate
            {
                Handle = hWnd,
                ProcessId = processId,
                Title = GetTitle(hWnd),
                ClassName = className,
                ProcessName = processName,
                AppUserModelId = WindowIdentityReader.GetAppUserModelId(hWnd),
                ImagePath = WindowIdentityReader.GetProcessPath(processId),
                IsMinimized = minimized,
            });
            return true;
        }, IntPtr.Zero);
        return candidates;
    }

    public static bool IsTransientTopmostOverlay(IntPtr hWnd, long? knownExStyle = null)
    {
        if (hWnd == IntPtr.Zero || !Native.IsWindow(hWnd))
        {
            return false;
        }
        var exStyle = knownExStyle ?? Native.GetWindowLongPtr(hWnd, Native.GWL_EXSTYLE).ToInt64();
        if ((exStyle & Native.WS_EX_TOPMOST) == 0)
        {
            return false;
        }
        if (!Native.GetWindowRect(hWnd, out var rect))
        {
            return false;
        }
        // Check the monitor the window belongs to, not just the primary one:
        // a full-screen picker on a secondary display must be recognized too.
        var screen = System.Windows.Forms.Screen.FromHandle(hWnd).Bounds;
        if (screen.Width <= 0 || screen.Height <= 0)
        {
            return false;
        }
        return rect.Width >= screen.Width - 4 && rect.Height >= screen.Height - 4;
    }

    /// <summary>
    /// Capture the original placement/style of a visible app window that is not
    /// currently managed, then move it offscreen without changing its chrome or
    /// minimizing it. Keeping the rendered surface alive avoids the black frame
    /// Chromium/Electron windows show after a hide/minimize/restore cycle.
    /// </summary>
    public ManagedWindow TrackAndPark(WindowCandidate candidate)
    {
        var hWnd = candidate.Handle;
        if (!_originalStates.TryGetValue(hWnd, out var original))
        {
            var originalStyle = Native.GetWindowLongPtr(hWnd, Native.GWL_STYLE).ToInt64();
            original = new OriginalWindowState
            {
                ProcessId = candidate.ProcessId,
                Style = originalStyle,
                ExStyle = Native.GetWindowLongPtr(hWnd, Native.GWL_EXSTYLE).ToInt64(),
                Placement = GetPlacement(hWnd),
                CustomChrome = !IsNativeFramedWindow(candidate.ClassName ?? "", originalStyle),
                ProcessName = candidate.ProcessName ?? "",
                Title = candidate.Title ?? "",
            };
            _originalStates[hWnd] = original;
            OriginalStatesDirty = true;
        }
        var managed = new ManagedWindow
        {
            Handle = hWnd,
            ProcessId = candidate.ProcessId,
            Title = candidate.Title ?? "",
            ClassName = candidate.ClassName ?? "",
            ProcessName = candidate.ProcessName ?? "",
            SlotIndex = 0,
            OriginalPlacement = original.Placement,
            OriginalStyle = original.Style,
            OriginalExStyle = original.ExStyle,
            // Keep the eventual managed-window classification while the window
            // is parked. If it is later promoted back into a card, PrepareManaged
            // applies the custom chrome and the card header/geometry match a
            // freshly attached window instead of treating it as native chrome.
            CustomChrome = original.CustomChrome,
            FitClientToTarget = IsSelfDrawnChromeShell(candidate.ClassName ?? "", original.Style),
            ChromeApplied = false,
        };
        if (Native.IsWindow(hWnd))
        {
            var x = -32000 - 64;
            var y = -32000;
            if (Native.IsIconic(hWnd) || !Native.IsWindowVisible(hWnd))
            {
                var placement = original.Placement;
                placement.length = Marshal.SizeOf<Native.WINDOWPLACEMENT>();
                placement.showCmd = Native.SW_SHOWNOACTIVATE;
                var width = Math.Max(320, placement.rcNormalPosition.Width);
                var height = Math.Max(240, placement.rcNormalPosition.Height);
                placement.rcNormalPosition = new Native.RECT
                {
                    Left = x,
                    Top = y,
                    Right = x + width,
                    Bottom = y + height,
                };
                Native.SetWindowPlacement(hWnd, ref placement);
                Native.ShowWindow(hWnd, Native.SW_SHOWNOACTIVATE);
            }
            Native.SetWindowPos(
                hWnd,
                IntPtr.Zero,
                x,
                y,
                0,
                0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | 0x0400);
        }
        return managed;
    }

    public ManagedWindow Attach(WindowCandidate candidate, int slotIndex)
    {
        var hWnd = candidate.Handle;
        if (!_originalStates.TryGetValue(hWnd, out var original))
        {
            var originalStyle = Native.GetWindowLongPtr(hWnd, Native.GWL_STYLE).ToInt64();
            original = new OriginalWindowState
            {
                ProcessId = candidate.ProcessId,
                Style = originalStyle,
                ExStyle = Native.GetWindowLongPtr(hWnd, Native.GWL_EXSTYLE).ToInt64(),
                Placement = GetPlacement(hWnd),
                CustomChrome = !IsNativeFramedWindow(candidate.ClassName ?? "", originalStyle),
                ProcessName = candidate.ProcessName ?? "",
                Title = candidate.Title ?? "",
            };
            _originalStates[hWnd] = original;
            OriginalStatesDirty = true;
        }
        if (Native.IsIconic(hWnd))
        {
            Native.ShowWindow(hWnd, Native.SW_RESTORE);
        }
        var managed = new ManagedWindow
        {
            Handle = hWnd,
            ProcessId = candidate.ProcessId,
            Title = candidate.Title ?? "",
            ClassName = candidate.ClassName ?? "",
            ProcessName = candidate.ProcessName ?? "",
            SlotIndex = slotIndex,
            OriginalPlacement = original.Placement,
            OriginalStyle = original.Style,
            OriginalExStyle = original.ExStyle,
            CustomChrome = original.CustomChrome,
            FitClientToTarget = IsSelfDrawnChromeShell(candidate.ClassName ?? "", original.Style),
        };
        if (IsApplicationFrameHostClass(candidate.ClassName ?? ""))
        {
            managed.CropTitlebarDip = MeasureApplicationFrameTitlebarDip(hWnd);
        }
        if (managed.CustomChrome)
        {
            if (Native.IsZoomed(hWnd))
            {
                Native.ShowWindow(hWnd, Native.SW_RESTORE);
            }
            ApplyCustomChrome(managed);
        }
        else
        {
            EnableDarkTitlebar(managed);
        }
        managed.ChromeApplied = true;
        var afterStyle = Native.GetWindowLongPtr(hWnd, Native.GWL_STYLE).ToInt64();
        AppLog.Write($"Attach: hwnd=0x{hWnd.ToInt64():X} class={candidate.ClassName} custom={managed.CustomChrome} style=0x{managed.OriginalStyle:X}->0x{afterStyle:X}");
        return managed;
    }

    /// <summary>
    /// Promote a window that was only parked as background (never attached as a
    /// managed card window) to a real managed window. Warm-parked managed
    /// windows already have ChromeApplied=true and are left untouched, avoiding
    /// a white repaint flash; background windows such as Weixin parked at
    /// startup still get the same custom chrome and fit mode as Attach.
    /// </summary>
    public void PrepareManaged(ManagedWindow managed)
    {
        if (managed.ChromeApplied || !Native.IsWindow(managed.Handle))
        {
            return;
        }
        managed.CustomChrome = !IsNativeFramedWindow(managed.ClassName ?? "", managed.OriginalStyle);
        managed.FitClientToTarget = IsSelfDrawnChromeShell(managed.ClassName ?? "", managed.OriginalStyle);
        if (managed.CustomChrome)
        {
            if (IsApplicationFrameHostClass(managed.ClassName ?? ""))
            {
                managed.CropTitlebarDip = MeasureApplicationFrameTitlebarDip(managed.Handle);
            }
            ApplyCustomChrome(managed);
        }
        else
        {
            EnableDarkTitlebar(managed);
        }
        managed.ChromeApplied = true;
        AppLog.Write($"PrepareManaged: hwnd=0x{managed.Handle.ToInt64():X} class={managed.ClassName} custom={managed.CustomChrome} fitClient={managed.FitClientToTarget}");
    }

    /// <summary>
    /// UWP Calculator/Settings etc. draw their own title strip inside CoreWindow
    /// (the ApplicationFrameTitleBarWindow child is only an input overlay).
    /// Measure ApplicationFrameInputSinkWindow top relative to the frame to crop
    /// exactly that title strip without cutting the first content row.
    /// </summary>
    private static double MeasureApplicationFrameTitlebarDip(IntPtr hWnd)
    {
        if (!Native.IsWindow(hWnd) || !Native.GetWindowRect(hWnd, out var frame))
        {
            return 33.0;
        }
        int? inputTop = null;
        Native.EnumChildWindows(hWnd, (child, _) =>
        {
            if (!string.Equals(GetClassName(child), "ApplicationFrameInputSinkWindow", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (Native.GetWindowRect(child, out var content))
            {
                inputTop = content.Top;
            }
            return true;
        }, IntPtr.Zero);
        var dpi = Native.GetDpiForWindow(hWnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        if (inputTop.HasValue && inputTop.Value > frame.Top)
        {
            var measured = (inputTop.Value - frame.Top) / scale;
            if (measured >= 20 && measured <= 80)
            {
                AppLog.Write($"UwpChrome: measured title strip {measured:0.##} DIP hwnd=0x{hWnd.ToInt64():X}");
                return measured;
            }
        }
        return 33.0;
    }

    public void Forget(IntPtr handle)
    {
        if (_originalStates.Remove(handle)) OriginalStatesDirty = true;
    }

    private static bool IsSelfDrawnChromeShell(string className, long originalStyle)
    {
        // These shells already paint a client-area title strip even with
        // WS_CAPTION, so their client area is aligned to the body and the strip
        // is cropped. Borderless shells had no WS_CAPTION originally.
        return (originalStyle & Native.WS_CAPTION) != Native.WS_CAPTION
            || string.Equals(className, "Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase)
            || className.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase)
            || IsSelfDrawnQtClassName(className)
            || IsConsoleShellClass(className)
            || IsApplicationFrameHostClass(className)
            || string.Equals(className, "mintty", StringComparison.OrdinalIgnoreCase);
    }

    public bool Position(ManagedWindow managed, Native.RECT target)
    {
        if (!Native.IsWindow(managed.Handle))
        {
            return false;
        }
        if (managed.ClippedToPeer != IntPtr.Zero)
        {
            // This window was warm-parked behind a peer and is becoming active
            // again. Its current region is the peer's clip, not its own crop;
            // force a rebuild instead of accepting the stale peer region.
            managed.ClippedToPeer = IntPtr.Zero;
            managed.HasCropRegion = false;
        }
        if (Native.IsIconic(managed.Handle))
        {
            return true;
        }
        if (!managed.CustomChrome && Native.IsZoomed(managed.Handle))
        {
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
        }
        if (managed.CustomChrome)
        {
            if (managed.CropTitlebar)
            {
                var dpi = Native.GetDpiForWindow(managed.Handle);
                var scale = dpi > 0 ? dpi / 96.0 : 1.0;
                var strip = (int)Math.Round(managed.CropTitlebarDip * scale);
                if (strip > 0 && target.Height > strip + 50)
                {
                    target.Top -= strip;
                }
            }
            if (managed.FitClientToTarget)
            {
                target = CompensateClientInsets(managed.Handle, target);
            }
        }
        // Card clipping is a common layout operation for both custom-chrome and
        // native-framed windows (e.g. PowerShell/Notepad) so switching an app in
        // one card never leaves an unclipped window edge or stale rounded mask.
        var needRegion = managed.ClipToCard || (managed.CustomChrome && managed.CropTitlebar);
        // A crop/clip region is deterministic from the target rect. If the
        // window already sits at that rect with a region for the same clip mode,
        // rebuilding both every periodic reposition pass only causes flicker
        // and wasted SetWindowPos/SetWindowRgn work.
        var regionStateOk = managed.HasCropRegion == needRegion;
        if (regionStateOk && Native.GetWindowRect(managed.Handle, out var current)
            && Math.Abs(current.Left - target.Left) <= 1
            && Math.Abs(current.Top - target.Top) <= 1
            && Math.Abs(current.Width - target.Width) <= 1
            && Math.Abs(current.Height - target.Height) <= 1)
        {
            return true;
        }
        if (target.Width <= 0 || target.Height <= 0)
        {
            return false;
        }
        var moved = false;
        // A window that already refused the card size is kept at its natural
        // size and centered directly on following passes; avoid re-attempting the
        // refused resize + recenter every tick (which can visibly jitter).
        if (managed.IsSizeConstrained && managed.NaturalWidth >= 120 && managed.NaturalHeight >= 120
            && Native.GetWindowRect(managed.Handle, out var stable)
            && Math.Abs(stable.Width - managed.NaturalWidth) <= 2
            && Math.Abs(stable.Height - managed.NaturalHeight) <= 2)
        {
            target = new Native.RECT
            {
                Left = target.Left + (target.Width - stable.Width) / 2,
                Top = target.Top + (target.Height - stable.Height) / 2,
                Right = target.Left + (target.Width - stable.Width) / 2 + stable.Width,
                Bottom = target.Top + (target.Height - stable.Height) / 2 + stable.Height,
            };
            moved = Native.SetWindowPos(
                managed.Handle, IntPtr.Zero, target.Left, target.Top, target.Width, target.Height,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }
        else
        {
            managed.IsSizeConstrained = false;
            managed.NaturalWidth = 0;
            managed.NaturalHeight = 0;
            moved = Native.SetWindowPos(
                managed.Handle,
                IntPtr.Zero,
                target.Left,
                target.Top,
                target.Width,
                target.Height,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }
        if (!moved)
        {
            AppLog.Write($"Position failed: hwnd=0x{managed.Handle.ToInt64():X} target={target.Left},{target.Top},{target.Width},{target.Height} err={Marshal.GetLastWin32Error()}");
        }
        // Some applications enforce a fixed natural window size (e.g. a compact
        // Weixin sign-in panel) and refuse SetWindowPos resizing. Place the
        // resulting real window centered in the target card instead of letting
        // it remain pinned to the card's top-left. This applies to any window
        // that reports the same clamped outer size after an attempted resize.
        if (moved && Native.GetWindowRect(managed.Handle, out var placed)
            && placed.Width > 0 && placed.Height > 0
            && (placed.Width < target.Width - 12 || placed.Height < target.Height - 12)
            && placed.Width >= 120 && placed.Height >= 120)
        {
            managed.IsSizeConstrained = true;
            managed.NaturalWidth = placed.Width;
            managed.NaturalHeight = placed.Height;
            AppLog.Write($"Position constrained center: hwnd=0x{managed.Handle.ToInt64():X} natural={placed.Width}x{placed.Height} -> target={target.Left},{target.Top},{target.Width}x{target.Height} (was {placed.Left},{placed.Top})");
            var centered = new Native.RECT
            {
                Left = target.Left + (target.Width - placed.Width) / 2,
                Top = target.Top + (target.Height - placed.Height) / 2,
                Right = target.Left + (target.Width - placed.Width) / 2 + placed.Width,
                Bottom = target.Top + (target.Height - placed.Height) / 2 + placed.Height,
            };
            Native.SetWindowPos(
                managed.Handle, IntPtr.Zero, centered.Left, centered.Top,
                centered.Width, centered.Height,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            target = centered;
        }
        if (managed.CustomChrome || managed.ClipToCard || managed.HasCropRegion)
        {
            if (needRegion)
            {
                var dpi = Native.GetDpiForWindow(managed.Handle);
                var scale = dpi > 0 ? dpi / 96.0 : 1.0;
                var strip = (int)Math.Round(managed.CropTitlebarDip * scale);
                IntPtr region;
                if (managed.ClipToCard && managed.ClipRadius > 0
                    && managed.ClipRect.Width > 0 && managed.ClipRect.Height > 0)
                {
                    var regionTop = managed.ClipRect.Top - target.Top;
                    if (managed.CropTitlebar)
                    {
                        regionTop = Math.Max(regionTop, strip);
                    }
                    var regionLeft = managed.ClipRect.Left - target.Left;
                    var regionRight = Math.Min(managed.ClipRect.Right - target.Left, target.Width);
                    var clientBottomLocal = target.Height;
                    if (managed.CustomChrome && managed.FitClientToTarget && TryGetClientScreenRect(managed.Handle, out var clientScreen))
                    {
                        clientBottomLocal = clientScreen.Bottom - target.Top;
                    }
                    var regionBottom = Math.Min(managed.ClipRect.Bottom - target.Top, clientBottomLocal);
                    region = Native.CreateRoundRectRgn(
                        regionLeft,
                        regionTop,
                        regionRight,
                        regionBottom,
                        managed.ClipRadius * 2,
                        managed.ClipRadius * 2);
                }
                else
                {
                    region = Native.CreateRectRgn(0, managed.CropTitlebar ? strip : 0, target.Width, target.Height);
                }
                Native.SetWindowRgn(managed.Handle, region, true);
                managed.HasCropRegion = true;
                managed.ClippedToPeer = IntPtr.Zero;
            }
            else if (managed.HasCropRegion)
            {
                Native.SetWindowRgn(managed.Handle, IntPtr.Zero, true);
                managed.HasCropRegion = false;
                managed.ClippedToPeer = IntPtr.Zero;
            }
        }
        return moved;
    }

    public bool TryGetClientScreenRect(IntPtr hWnd, out Native.RECT rect)
    {
        rect = default;
        if (!Native.GetClientRect(hWnd, out var client))
        {
            return false;
        }
        var origin = new Native.POINT { X = 0, Y = 0 };
        if (!Native.ClientToScreen(hWnd, ref origin))
        {
            return false;
        }
        rect = new Native.RECT
        {
            Left = origin.X,
            Top = origin.Y,
            Right = origin.X + client.Right,
            Bottom = origin.Y + client.Bottom,
        };
        return true;
    }

    private static Native.RECT CompensateClientInsets(IntPtr hWnd, Native.RECT target)
    {
        if (!Native.GetClientRect(hWnd, out var client)
            || !Native.GetWindowRect(hWnd, out var window))
        {
            return target;
        }
        var origin = new Native.POINT { X = 0, Y = 0 };
        if (!Native.ClientToScreen(hWnd, ref origin))
        {
            return target;
        }
        var left = origin.X - window.Left;
        var top = origin.Y - window.Top;
        var right = window.Right - (origin.X + client.Right);
        var bottom = window.Bottom - (origin.Y + client.Bottom);
        if (left < 0 || top < 0 || right < 0 || bottom < 0
            || left + right > 80 || top + bottom > 80)
        {
            return target;
        }
        return new Native.RECT
        {
            Left = target.Left - left,
            Top = target.Top - top,
            Right = target.Right + right,
            Bottom = target.Bottom + bottom,
        };
    }

    public void Restore(ManagedWindow managed)
    {
        var hWnd = managed.Handle;
        if (!Native.IsWindow(hWnd))
        {
            return;
        }
        if (managed.HasCropRegion)
        {
            Native.SetWindowRgn(hWnd, IntPtr.Zero, true);
            managed.HasCropRegion = false;
        }
        managed.ClippedToPeer = IntPtr.Zero;
        if (managed.CustomChrome)
        {
            Native.SetWindowLongPtr(hWnd, Native.GWL_STYLE, new IntPtr(managed.OriginalStyle));
            Native.SetWindowLongPtr(hWnd, Native.GWL_EXSTYLE, new IntPtr(managed.OriginalExStyle));
            Native.SetWindowPos(
                hWnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                Native.SWP_FRAMECHANGED | Native.SWP_NOMOVE | Native.SWP_NOSIZE
                | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }
        if (managed.DarkTitlebarChanged && managed.DarkTitlebarAttribute != 0)
        {
            Native.TrySetDarkTitlebar(hWnd, managed.DarkTitlebarAttribute, managed.PreviousDarkTitlebar);
        }
        var placement = managed.OriginalPlacement;
        placement.length = Marshal.SizeOf<Native.WINDOWPLACEMENT>();
        Native.SetWindowPlacement(hWnd, ref placement);
        if (managed.OriginalPlacement.showCmd == Native.SW_MAXIMIZE)
        {
            // A window that was originally maximized must come back to the full
            // work area, even if its stored normal rectangle was narrowed while
            // it lived inside a card.
            Native.ShowWindow(hWnd, Native.SW_RESTORE);
            Native.ShowWindow(hWnd, Native.SW_MAXIMIZE);
        }
    }

    public void Detach(ManagedWindow managed, bool minimize)
    {
        Restore(managed);
        if (minimize && Native.IsWindow(managed.Handle))
        {
            Native.ShowWindow(managed.Handle, Native.SW_MINIMIZE);
            // Some composited shells (Chromium) can keep a minimized DWM surface
            // visually stale above the desktop backdrop. Hiding the window is
            // deterministic and it remains registered for switching back.
            Native.ShowWindow(managed.Handle, Native.SW_HIDE);
        }
    }

    public void MinimizeWindow(IntPtr hWnd)
    {
        if (Native.IsWindow(hWnd) && !Native.IsIconic(hWnd))
        {
            Native.ShowWindow(hWnd, Native.SW_MINIMIZE);
        }
        if (Native.IsWindow(hWnd) && Native.IsWindowVisible(hWnd))
        {
            // Chromium/composited windows can leave a stale DWM surface when only
            // minimized; hide them as well. Tracked managed/background handles are
            // restored explicitly by the controller when selected again.
            Native.ShowWindow(hWnd, Native.SW_HIDE);
        }
    }

    /// <summary>
    /// Temporarily move a live card window outside the desktop for focus/other-page
    /// views without minimize/hide state transitions. Console hosts and WebView2
    /// surfaces can render stale or broken buffers after an iconic hidden round-trip.
    /// </summary>
    public void ParkOffscreen(ManagedWindow managed)
    {
        var hWnd = managed.Handle;
        if (!Native.IsWindow(hWnd)) return;
        if (Native.IsIconic(hWnd) || !Native.IsWindowVisible(hWnd))
        {
            Native.ShowWindow(hWnd, Native.SW_RESTORE);
            Native.ShowWindow(hWnd, Native.SW_SHOW);
        }
        var x = -32000 - Math.Max(0, managed.SlotIndex) * 64;
        Native.SetWindowPos(hWnd, IntPtr.Zero, x, -32000, 0, 0,
            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | 0x0400 /* SWP_NOSENDCHANGING */);
    }

    public void Unpark(ManagedWindow managed)
    {
        var hWnd = managed.Handle;
        if (!Native.IsWindow(hWnd)) return;
        ClearPeerRegion(managed);
        if (Native.IsIconic(hWnd))
        {
            Native.ShowWindow(hWnd, Native.SW_RESTORE);
        }
        if (!Native.IsWindowVisible(hWnd))
        {
            Native.ShowWindow(hWnd, Native.SW_SHOW);
        }
        managed.IsMinimized = false;
    }

    /// <summary>
    /// While a window is warm-parked behind its active card peer, copy the
    /// active window's region onto it. The outgoing Qt/Chromium frame (for
    /// example Weixin's rounded white top edge) must not show through the
    /// header strip the incoming app leaves uncovered. The parked surface keeps
    /// rendering at the same on-screen position, so switching back is still
    /// warm (no repaint/reload), then PositionManaged restores the normal region.
    /// </summary>
    public void ClipToPeer(ManagedWindow warm, ManagedWindow active)
    {
        if (!Native.IsWindow(warm.Handle) || !Native.IsWindow(active.Handle)) return;
        if (warm.ClippedToPeer == active.Handle && warm.HasCropRegion) return;
        var peerRegion = Native.CreateRectRgn(0, 0, 0, 0);
        if (peerRegion == IntPtr.Zero) return;
        try
        {
            // GetWindowRgn: 0 = error / no region set, 1 = empty region,
            // 2 = simple region (also what a rect yields), 3 = complex region.
            // When no region is set the peer occupies its whole rect, so clip
            // the warm window to that rect.
            var kind = Native.GetWindowRgn(active.Handle, peerRegion);
            if (kind == 0)
            {
                if (!Native.GetWindowRect(active.Handle, out var peerRect)) return;
                var width = peerRect.Right - peerRect.Left;
                var height = peerRect.Bottom - peerRect.Top;
                // Shift by the warm window's rect so region coordinates local.
                if (!Native.GetWindowRect(warm.Handle, out var warmRect)) return;
                Native.DeleteObject(peerRegion);
                peerRegion = Native.CreateRectRgn(
                    peerRect.Left - warmRect.Left, peerRect.Top - warmRect.Top,
                    peerRect.Left - warmRect.Left + width, peerRect.Top - warmRect.Top + height);
            }
            else if (kind == 1)
            {
                // Empty region: hide the warm window visually by moving it off.
                ParkOffscreen(warm);
                return;
            }
            else
            {
                // GetWindowRgn returns the region in the active window's local
                // coordinates. The warm window can have a different outer rect
                // (Qt/Chromium crop insets and DPI compensation differ), so the
                // region must be translated into the warm window's coordinates.
                if (!Native.GetWindowRect(active.Handle, out var activeRect)
                    || !Native.GetWindowRect(warm.Handle, out var warmRect))
                {
                    Native.DeleteObject(peerRegion);
                    return;
                }
                Native.OffsetRgn(
                    peerRegion,
                    activeRect.Left - warmRect.Left,
                    activeRect.Top - warmRect.Top);
            }
            if (peerRegion != IntPtr.Zero)
            {
                // SetWindowRgn takes ownership of the region on success.
                if (Native.SetWindowRgn(warm.Handle, peerRegion, true) != 0)
                {
                    warm.ClippedToPeer = active.Handle;
                    warm.HasCropRegion = true;
                }
                else
                {
                    Native.DeleteObject(peerRegion);
                }
            }
        }
        catch
        {
            Native.DeleteObject(peerRegion);
        }
    }

    private static void ClearPeerRegion(ManagedWindow managed)
    {
        if (managed.ClippedToPeer == IntPtr.Zero) return;
        managed.ClippedToPeer = IntPtr.Zero;
        if (Native.IsWindow(managed.Handle))
        {
            Native.SetWindowRgn(managed.Handle, IntPtr.Zero, true);
        }
        managed.HasCropRegion = false;
    }

    public void Activate(ManagedWindow managed)
    {
        if (!Native.IsWindow(managed.Handle))
        {
            return;
        }
        if (Native.IsIconic(managed.Handle) || !Native.IsWindowVisible(managed.Handle) || Native.GetCloaked(managed.Handle) != 0)
        {
            Native.ShowWindow(managed.Handle, Native.SW_RESTORE);
            Native.ShowWindow(managed.Handle, Native.SW_SHOW);
        }
        // Raise to the top of the normal window band before requesting focus. This
        // also uncovers a managed card app covered by an unrelated desktop window.
        Native.BringWindowToTop(managed.Handle);
        if (!Native.ActivateWindow(managed.Handle))
        {
            AppLog.Write($"Activate focus pending: hwnd=0x{managed.Handle.ToInt64():X}");
        }
    }

    /// <summary>主题热切换时刷新已接管原生标题栏的深浅色，不移动或重启窗口。</summary>
    public static void RefreshTitlebar(ManagedWindow managed)
    {
        if (managed.CustomChrome || !Native.IsWindow(managed.Handle)) return;
        var attribute = Native.DWMWA_USE_IMMERSIVE_DARK_MODE;
        if (!Native.TryGetDarkTitlebar(managed.Handle, attribute, out var previous))
        {
            attribute = Native.DWMWA_USE_IMMERSIVE_DARK_MODE_OLD;
            if (!Native.TryGetDarkTitlebar(managed.Handle, attribute, out previous)) return;
        }
        var target = UiTheme.IsLight ? 0 : 1;
        if (previous == target) return;
        if (Native.TrySetDarkTitlebar(managed.Handle, attribute, target))
        {
            managed.DarkTitlebarChanged = true;
            managed.DarkTitlebarAttribute = attribute;
            managed.PreviousDarkTitlebar = target;
        }
    }

    public bool Close(ManagedWindow managed)
    {
        if (Native.IsWindow(managed.Handle))
        {
            return Native.PostMessage(managed.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }
        return false;
    }

    public bool IsAlive(ManagedWindow managed)
    {
        if (!Native.IsWindow(managed.Handle))
        {
            return false;
        }
        Native.GetWindowThreadProcessId(managed.Handle, out var processId);
        return processId == managed.ProcessId;
    }

    public void UpdateMetadata(ManagedWindow managed)
    {
        managed.Title = GetTitle(managed.Handle);
        managed.IsMinimized = Native.IsIconic(managed.Handle)
            || Native.GetCloaked(managed.Handle) != 0
            || !Native.IsWindowVisible(managed.Handle);
    }

    public static string GetTitle(IntPtr hWnd)
    {
        var builder = new StringBuilder(512);
        Native.GetWindowText(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    public static string GetClassName(IntPtr hWnd)
    {
        var builder = new StringBuilder(256);
        Native.GetClassName(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }

    private static string GetProcessName(uint processId)
    {
        try
        {
            return Process.GetProcessById((int)processId).ProcessName;
        }
        catch
        {
            return "";
        }
    }

    private static Native.WINDOWPLACEMENT GetPlacement(IntPtr hWnd)
    {
        var placement = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
        Native.GetWindowPlacement(hWnd, ref placement);
        return placement;
    }

    private static void ApplyCustomChrome(ManagedWindow managed)
    {
        var style = managed.OriginalStyle;
        style &= ~(Native.WS_CAPTION | Native.WS_THICKFRAME | Native.WS_MINIMIZEBOX
            | Native.WS_MAXIMIZEBOX | Native.WS_SYSMENU | Native.WS_MAXIMIZE | Native.WS_MINIMIZE);
        style |= Native.WS_POPUP | Native.WS_VISIBLE | Native.WS_CLIPCHILDREN | Native.WS_CLIPSIBLINGS;
        Native.SetWindowLongPtr(managed.Handle, Native.GWL_STYLE, new IntPtr(style));
        var exStyle = managed.OriginalExStyle & ~Native.WS_EX_TOOLWINDOW;
        Native.SetWindowLongPtr(managed.Handle, Native.GWL_EXSTYLE, new IntPtr(exStyle));
        Native.SetWindowPos(
            managed.Handle,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            Native.SWP_FRAMECHANGED | Native.SWP_NOMOVE | Native.SWP_NOSIZE
            | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
    }

    private static void EnableDarkTitlebar(ManagedWindow managed)
    {
        var attribute = Native.DWMWA_USE_IMMERSIVE_DARK_MODE;
        if (!Native.TryGetDarkTitlebar(managed.Handle, attribute, out var previous))
        {
            attribute = Native.DWMWA_USE_IMMERSIVE_DARK_MODE_OLD;
            if (!Native.TryGetDarkTitlebar(managed.Handle, attribute, out previous))
            {
                return;
            }
        }
        var target = UiTheme.IsLight ? 0 : 1;
        if (previous == target)
        {
            return;
        }
        if (Native.TrySetDarkTitlebar(managed.Handle, attribute, target))
        {
            managed.DarkTitlebarChanged = true;
            managed.DarkTitlebarAttribute = attribute;
            managed.PreviousDarkTitlebar = previous;
        }
    }
}
