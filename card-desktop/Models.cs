using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace CardDesk;

public enum IconKind
{
    App,
    Chat,
    Globe,
    Shield,
    Folder,
    Terminal,
    Calculator,
    Settings,
    Battery,
    Cpu,
    Memory,
    Network,
    Clock,
    Tokens,
    Agent,
    Gear,
    Code,
    Pen,
    Grid,
    List,
    Switch,
    CloseApp,
    CloseCard,
    Add,
    Tray,
    ChevronDown,
    Update,
    Volume,
    Bluetooth,
    Search,
    Home,
    DesktopPet,
}

public enum WindowAction
{
    Minimize,
    Close,
}

public enum Side
{
    Left,
    Right,
}

public readonly record struct AppVisual(string Category, IconKind Icon, Color Accent);

public sealed class DeskSlot
{
    public bool HasWindow { get; set; }
    public IntPtr Handle { get; set; }
    public string AppKey { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public IconKind Icon { get; set; } = IconKind.App;
    public ImageSource? AppIcon { get; set; }
    public Color Accent { get; set; } = Color.FromRgb(159, 179, 200);
    public bool Minimized { get; set; }
    public bool NativeChrome { get; set; }
    public int BoundCount { get; set; }
    public int Span { get; set; }
    public bool Selected { get; set; }
}

public sealed class TopStatusItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Value { get; set; } = "";
    public IconKind Icon { get; set; } = IconKind.App;
    public Color Accent { get; set; } = Color.FromRgb(159, 179, 200);
    public string Tooltip { get; set; } = "";
}

public sealed class TopTrayItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public IconKind Icon { get; set; } = IconKind.App;
    public Color Accent { get; set; } = Color.FromRgb(159, 179, 200);
}

public sealed class BottomQuickAction
{
    public string Label { get; set; } = "";
    public int SlotIndex { get; set; }
    public IconKind Icon { get; set; } = IconKind.App;
    public Color Accent { get; set; } = Color.FromRgb(159, 179, 200);
}

public sealed class DeskMessage
{
    public DateTime Time { get; set; } = DateTime.Now;
    public string Source { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>True when the source was muted at the moment this message arrived.</summary>
    public bool Muted { get; set; }
}

public sealed class RecentAppItem
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public IconKind Icon { get; set; } = IconKind.App;
    public ImageSource? AppIcon { get; set; }
    public Color Accent { get; set; } = Color.FromRgb(159, 179, 200);
    public bool IsFixed { get; set; }
    public bool IsActive { get; set; }
    /// <summary>Number of live top-level instances found for this application.</summary>
    public int InstanceCount { get; set; }
    public int NotificationCount { get; set; }
    /// <summary>Number of detected notification-sound events for this app in the current session.</summary>
    public int AudioAlertCount { get; set; }
    public bool IsClosing { get; set; }
}

public sealed class InstalledAppInfo
{
    public string Name { get; set; } = "";
    public string AppId { get; set; } = "";
    public string ShortcutPath { get; set; } = "";
    public ImageSource? IconSource { get; set; }
}

public sealed class DeskState
{
    public DeskSlot[] Slots { get; set; } = new DeskSlot[3];
    public int[] ColumnSpans { get; set; } = new[] { 4, 4, 4 };
    public int[] VisibleCardIndices { get; set; } = new[] { 0, 1, 2 };
    public int[] PageCardIndices { get; set; } = new[] { 0, 1, 2 };
    public string CurrentLayout { get; set; } = "three";
    public string ViewMode { get; set; } = "desktop";
    public int CurrentPage { get; set; }
    public int PageCount { get; set; } = 1;
    public int MessageCount { get; set; }
    public int UnreadMessages { get; set; }
    public string LatestMessage { get; set; } = "";
    public List<RecentAppItem> RecentApps { get; set; } = new();
    public int SelectedCardIndex { get; set; }
    public List<TopTrayItem> PinnedTrayItems { get; set; } = new();
    public int ManagedCount { get; set; }
    public DateTime Now { get; set; } = DateTime.Now;
    public List<TopStatusItem> LeftItems { get; set; } = new();
    public List<TopStatusItem> RightItems { get; set; } = new();
    public string CurrentMode { get; set; } = "default";
    public string ModeLabel { get; set; } = "常规";
    public bool CycleModeEnabled { get; set; }
    public int CycleIntervalMinutes { get; set; } = 10;
    public int CycleRemainingSeconds { get; set; }
    public List<BottomQuickAction> QuickActions { get; set; } = new();
    public string BottomStatus { get; set; } = "";
    public bool IsDetail => ViewMode == "detail";
    public string PetState { get; set; } = "idle";
    public string PetStatusText { get; set; } = "本机状态 · 0 token";
    public string PetPeekLabel { get; set; } = "";
    public string PetSourceLabel { get; set; } = "内置回退";
    public string PetDebugSummary { get; set; } = "";
    public bool PetEnabled { get; set; }
    public int PetCardIndex { get; set; } = -1;
    public PetPlacementInfo? PetPlacement { get; set; }
}

public sealed class PetPlacementInfo
{
    public bool Visible { get; set; }
    public bool Animating { get; set; }
    public int Column { get; set; }
    public int CardIndex { get; set; }
    public PetPeekSide Side { get; set; }
    public Rect Rect { get; set; }
    public Rect Card { get; set; }
    public string State { get; set; } = "idle";
    public int Frame { get; set; }
    public bool IsWalking { get; set; }
}

public sealed record StatusItemDefinition(
    string Id,
    string Title,
    string ShortTitle,
    string Description,
    IconKind Icon,
    Side DefaultSide,
    bool DefaultVisible);

public sealed class StatusItemSettings
{
    public string Id { get; set; } = "";
    public bool Visible { get; set; }
    public Side Side { get; set; }
}

public static class StatusItemCatalog
{
    public static readonly StatusItemDefinition[] All =
    {
        new("battery", "电量", "电量", "当前电量与供电状态（Windows 电源信息）", IconKind.Battery, Side.Left, true),
        new("cpu", "CPU 占用", "CPU", "系统 CPU 占用率", IconKind.Cpu, Side.Left, true),
        new("memory", "内存占用", "内存", "系统内存占用率", IconKind.Memory, Side.Left, true),
        new("agent", "Agent 状态", "Agent", "DeepSeek Harness 当前会话的 Agent 状态", IconKind.Agent, Side.Right, true),
        new("tokens", "Token 用量", "Token", "当前会话累计消耗的 Token", IconKind.Tokens, Side.Right, true),
        new("clock", "时钟", "时间", "当前系统时间", IconKind.Clock, Side.Right, true),
        new("network", "网络", "网络", "网络是否在线", IconKind.Network, Side.Right, false),
    };

    public static StatusItemDefinition Get(string id)
    {
        return All.FirstOrDefault(item => item.Id == id) ?? All[0];
    }

    public static List<StatusItemSettings> CreateDefaults()
    {
        return All.Select(item => new StatusItemSettings
        {
            Id = item.Id,
            Visible = item.DefaultVisible,
            Side = item.DefaultSide,
        }).ToList();
    }
}

public sealed class CardConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string AppKey { get; set; } = "";
    public int Span { get; set; } = 4;
    /// <summary>Applications fixed to this card (maximum 3). AppKey mirrors the active/top application.</summary>
    public List<string> BoundApps { get; set; } = new();

    public bool HasApps() => BoundApps is { Count: > 0 };
    public int BoundCount() => BoundApps?.Count ?? 0;

    public bool HasBoundApp(string? key)
    {
        return !string.IsNullOrWhiteSpace(key)
            && BoundApps is not null
            && BoundApps.Any(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));
    }

    public bool TryAddBoundApp(string key, int limit = 3)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        BoundApps ??= new List<string>();
        var normalized = key.Trim().ToLowerInvariant();
        if (BoundApps.Any(item => string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase))) return false;
        if (BoundApps.Count >= limit) return false;
        BoundApps.Add(normalized);
        AppKey = normalized;
        return true;
    }

    public bool ActivateBoundApp(string key)
    {
        if (!HasBoundApp(key)) return false;
        var actual = BoundApps!.First(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));
        AppKey = actual;
        return true;
    }

    public void SetSingleApp(string? key)
    {
        BoundApps = new List<string>();
        if (!string.IsNullOrWhiteSpace(key))
        {
            var normalized = key.Trim().ToLowerInvariant();
            BoundApps.Add(normalized);
            AppKey = normalized;
        }
        else
        {
            AppKey = "";
        }
    }
}

public sealed class DeskSettings
{
    public List<StatusItemSettings> TopItems { get; set; } = StatusItemCatalog.CreateDefaults();
    public List<CardConfig> Cards { get; set; } = new();
    public List<string> PinnedTrayIds { get; set; } = new() { "volume", "clash" };
    public string CurrentMode { get; set; } = "default";
    public string Layout { get; set; } = "three";
    /// <summary>UI theme selected at startup: dark or light.</summary>
    public string Theme { get; set; } = "dark";
    /// <summary>UI language selected at startup: zh-CN or en-US.</summary>
    public string Language { get; set; } = "zh-CN";
    public int[] ThreeSpans { get; set; } = new[] { 4, 4, 4 };
    public int[] TwoSpans { get; set; } = new[] { 6, 6 };
    public string WallpaperPath { get; set; } = "";
    public int CurrentPage { get; set; }
    public bool CycleModeEnabled { get; set; } = false;
    public int CycleIntervalMinutes { get; set; } = 10;
    public bool RunAsAdministrator { get; set; } = false;
    /// <summary>Process names (case-insensitive, optional trailing *) CardDesk must never adopt or park.</summary>
    public List<string> ExcludedProcesses { get; set; } = new();
    /// <summary>Message-center sources (case-insensitive, optional trailing *) that stay silent.</summary>
    public List<string> MutedMessageSources { get; set; } = new();
    /// <summary>Optional directory with custom desktop-pet state sheets (idle.png, walk.png, ...). Empty = built-in provider chain.</summary>
    public string PetAssetDirectory { get; set; } = "";
    /// <summary>Optional directory with custom peek images (left/right/top/bottom.png). Empty = bundled + user defaults.</summary>
    public string PetPeekDirectory { get; set; } = "";
    /// <summary>User-defined scenario presets shown in the bottom rail after the built-in modes.</summary>
    public List<CustomScenarioMode> CustomModes { get; set; } = new();
    /// <summary>Global hotkey bindings: action id -> canonical gesture, empty string = disabled.</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = HotkeyCatalog.CreateDefaults();

    public DeskSettings Clone()
    {
        return new DeskSettings
        {
            TopItems = (TopItems ?? new()).Select(item => new StatusItemSettings
            {
                Id = item.Id,
                Visible = item.Visible,
                Side = item.Side,
            }).ToList(),
            Cards = (Cards ?? new()).Select(card => new CardConfig
            {
                Id = card.Id,
                AppKey = card.AppKey,
                Span = card.Span,
                BoundApps = (card.BoundApps ?? new()).ToList(),
            }).ToList(),
            PinnedTrayIds = (PinnedTrayIds ?? new()).ToList(),
            CurrentMode = CurrentMode,
            Layout = Layout,
            Theme = Theme,
            Language = Language,
            ThreeSpans = (ThreeSpans ?? new[] { 4, 4, 4 }).ToArray(),
            TwoSpans = (TwoSpans ?? new[] { 6, 6 }).ToArray(),
            WallpaperPath = WallpaperPath ?? "",
            CurrentPage = CurrentPage,
            CycleModeEnabled = CycleModeEnabled,
            CycleIntervalMinutes = CycleIntervalMinutes,
            RunAsAdministrator = RunAsAdministrator,
            ExcludedProcesses = (ExcludedProcesses ?? new()).ToList(),
            MutedMessageSources = (MutedMessageSources ?? new()).ToList(),
            PetAssetDirectory = PetAssetDirectory ?? "",
            PetPeekDirectory = PetPeekDirectory ?? "",
            CustomModes = (CustomModes ?? new()).Select(mode => mode.Clone()).ToList(),
            Hotkeys = new Dictionary<string, string>(Hotkeys ?? HotkeyCatalog.CreateDefaults(), StringComparer.OrdinalIgnoreCase),
        };
    }

    public void Normalize()
    {
        var defaults = StatusItemCatalog.CreateDefaults();
        var byId = (TopItems ?? new()).Where(item => !string.IsNullOrWhiteSpace(item.Id))
            .GroupBy(item => item.Id)
            .ToDictionary(group => group.Key, group => group.First());
        TopItems = defaults.Select(item =>
        {
            if (byId.TryGetValue(item.Id, out var existing))
            {
                item.Visible = existing.Visible;
                item.Side = existing.Side;
            }
            return item;
        }).ToList();

        if (Cards is null)
        {
            Cards = new List<CardConfig>();
        }
        if (Cards.Count == 0)
        {
        var mode = ScenarioModes.Get(CurrentMode == "custom" ? "default" : CurrentMode);
            Cards = mode.Targets.Select((target, index) => new CardConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                AppKey = target.Key,
                Span = 4,
            }).ToList();
            CurrentMode = mode.Id;
        }
        if (Cards.Count > 12)
        {
            Cards = Cards.Take(12).ToList();
        }
        CycleIntervalMinutes = Math.Clamp(CycleIntervalMinutes <= 0 ? 10 : CycleIntervalMinutes, 1, 240);
        ExcludedProcesses = (ExcludedProcesses ?? new())
            .Select(item => (item ?? "").Trim().ToLowerInvariant())
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(64)
            .ToList();
        MutedMessageSources = MessageStore.NormalizeSources(MutedMessageSources);
        PetAssetDirectory = (PetAssetDirectory ?? "").Trim();
        PetPeekDirectory = (PetPeekDirectory ?? "").Trim();
        CustomModes = CustomScenarioModes.Normalize(CustomModes);
        Hotkeys = HotkeyCatalog.NormalizeMap(Hotkeys);
        while (Cards.Count < 3)
        {
            Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0 });
        }
        while (Cards.Count % 3 != 0)
        {
            Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0 });
        }

        var seenIds = new HashSet<string>();
        foreach (var card in Cards)
        {
            if (string.IsNullOrWhiteSpace(card.Id) || !seenIds.Add(card.Id))
            {
                card.Id = Guid.NewGuid().ToString("N");
                seenIds.Add(card.Id);
            }
            card.BoundApps ??= new List<string>();
        }
        // Migrate the previous single-app-per-card format to fixed ownership
        // stacks (maximum 3 applications per card). AppKey remains the active/top
        // application for compatibility with layout, tests and window metadata.
        var seenApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in Cards)
        {
            var source = card.BoundApps is { Count: > 0 }
                ? card.BoundApps
                : (string.IsNullOrWhiteSpace(card.AppKey) ? new List<string>() : new List<string> { card.AppKey });
            var normalized = new List<string>();
            foreach (var raw in source)
            {
                var key = (raw ?? "").Trim().ToLowerInvariant();
                if (key.Length == 0 || normalized.Count >= 3 || !seenApps.Add(key)) continue;
                normalized.Add(key);
            }
            card.BoundApps = normalized;
            var active = (card.AppKey ?? "").Trim().ToLowerInvariant();
            card.AppKey = normalized.Contains(active, StringComparer.OrdinalIgnoreCase)
                ? active
                : (normalized.Count > 0 ? normalized[^1] : "");
        }

        if (Layout != "three" && Layout != "two" && Layout != "one")
        {
            Layout = "three";
        }
        Theme = string.Equals((Theme ?? "").Trim(), "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        Language = string.Equals((Language ?? "").Trim(), "en-US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";

        var threeCount = 3;
        if (ThreeSpans is null
            || ThreeSpans.Length != threeCount
            || ThreeSpans.Sum() != 12
            || ThreeSpans.Any(span => span < DeskGeometry.MinCardSpan))
        {
            ThreeSpans = DeskGeometry.EvenSpans(threeCount);
        }
        else if (Cards.Count == 3
                 && ThreeSpans.SequenceEqual(new[] { 4, 4, 4 })
                 && Cards.Select(card => card.Span).Sum() == 12
                 && Cards.All(card => card.Span >= DeskGeometry.MinCardSpan)
                 && !Cards.Select(card => card.Span).SequenceEqual(new[] { 4, 4, 4 }))
        {
            // Migrate a custom three-card split saved by the previous version.
            ThreeSpans = Cards.Select(card => card.Span).ToArray();
        }

        var twoCount = 2;
        if (TwoSpans is null
            || TwoSpans.Length != twoCount
            || TwoSpans.Sum() != 12
            || TwoSpans.Any(span => span < DeskGeometry.MinCardSpan))
        {
            TwoSpans = DeskGeometry.EvenSpans(twoCount);
        }
        if (WallpaperPath is null)
        {
            WallpaperPath = "";
        }
        CurrentPage = Math.Clamp(CurrentPage, 0, Math.Max(0, Cards.Count / 3 - 1));

        if (CurrentMode != "custom")
        {
            var preset = ScenarioModes.GetBuiltIn(CurrentMode);
            var custom = preset is null
                ? CustomModes.FirstOrDefault(mode => string.Equals(mode.Id, CurrentMode, StringComparison.OrdinalIgnoreCase))
                : null;
            var expectedKeys = preset?.Targets.Select(target => target.Key).ToArray()
                ?? custom?.AppKeys.ToArray();
            if (expectedKeys is null
                || Cards.Count != expectedKeys.Length
                || Cards.Any(card => card.BoundCount() != 1)
                || !Cards.Select(card => card.AppKey).SequenceEqual(expectedKeys, StringComparer.OrdinalIgnoreCase))
            {
                CurrentMode = "custom";
            }
        }

        if (PinnedTrayIds is null)
        {
            PinnedTrayIds = new List<string> { "volume", "clash" };
        }
        PinnedTrayIds = PinnedTrayIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().Take(4).ToList();
    }
}

public sealed record ModeTarget(
    string Key,
    string Label,
    string[] ProcessPatterns,
    string LaunchPath,
    string? ArgumentsTemplate,
    bool UseWorkspaceAsWorkingDirectory,
    IconKind Icon)
{
    public bool Matches(string processName, string title)
    {
        var process = (processName ?? "").ToLowerInvariant();
        return ProcessPatterns.Any(pattern => process.Contains(pattern.ToLowerInvariant()));
    }
    public bool IsLocalPet => string.Equals(Key, "desktop-pet", StringComparison.OrdinalIgnoreCase);
}

public sealed record ScenarioMode(
    string Id,
    string Label,
    string Description,
    IconKind Icon,
    ModeTarget[] Targets);

public static class ScenarioModes
{
    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string ProgramFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static readonly string SystemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);

    public static readonly ModeTarget DshTarget = new(
        "dsh",
        "AI 对话",
        new[] { "deepseek" },
        Path.Combine(LocalAppData, "Programs", "DeepSeek Harness", "DeepSeek Harness.exe"),
        null,
        false,
        IconKind.Chat);

    public static readonly ModeTarget DesktopPetTarget = new(
        "desktop-pet",
        "鲸鱼娘",
        Array.Empty<string>(),
        "",
        null,
        false,
        IconKind.DesktopPet);

    public static readonly ModeTarget EdgeTarget = new(
        "edge",
        "浏览器",
        new[] { "msedge" },
        Path.Combine(ProgramFilesX86, "Microsoft", "Edge", "Application", "msedge.exe"),
        null,
        false,
        IconKind.Globe);

    public static readonly ModeTarget ClashTarget = new(
        "clash",
        "网络",
        new[] { "clash-verge", "clash" },
        @"C:\Program Files\Clash Verge\clash-verge.exe",
        null,
        false,
        IconKind.Shield);

    public static readonly ModeTarget CodeTarget = new(
        "code",
        "VS Code",
        new[] { "code" },
        Path.Combine(LocalAppData, "Programs", "Microsoft VS Code", "Code.exe"),
        "\"{workspace}\"",
        false,
        IconKind.Code);

    public static readonly ModeTarget TerminalTarget = new(
        "terminal",
        "终端",
        new[] { "powershell", "pwsh", "windowsterminal" },
        Path.Combine(SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
        "-NoLogo",
        true,
        IconKind.Terminal);

    public static readonly ModeTarget NotepadTarget = new(
        "notepad",
        "草稿",
        new[] { "notepad" },
        Path.Combine(SystemDirectory, "notepad.exe"),
        null,
        false,
        IconKind.Pen);

    public static readonly ModeTarget ExplorerTarget = new(
        "explorer",
        "文件",
        new[] { "explorer" },
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
        null,
        false,
        IconKind.Folder);

    public static readonly ScenarioMode DefaultMode = new(
        "default",
        "常规",
        "AI 对话、浏览器、网络",
        IconKind.Grid,
        new[] { DshTarget, EdgeTarget, ClashTarget });

    public static readonly ScenarioMode ProgrammingMode = new(
        "programming",
        "编程",
        "AI 对话、VS Code 工作区、PowerShell 终端",
        IconKind.Code,
        new[] { DshTarget, CodeTarget, TerminalTarget });

    public static readonly ScenarioMode CopywritingMode = new(
        "copywriting",
        "文案",
        "AI 对话、资料浏览器、记事本草稿",
        IconKind.Pen,
        new[] { DshTarget, EdgeTarget with { Label = "资料" }, NotepadTarget });

    public static readonly ScenarioMode[] BuiltIn =
    {
        DefaultMode,
        ProgrammingMode,
        CopywritingMode,
    };

    private static ScenarioMode[] _all = BuiltIn;

    /// <summary>Built-in presets followed by the currently registered custom presets.</summary>
    public static ScenarioMode[] All => _all;

    public static void SetCustomModes(IEnumerable<ScenarioMode>? customModes)
    {
        var customs = (customModes ?? Array.Empty<ScenarioMode>())
            .Where(mode => mode is not null)
            .ToArray();
        _all = BuiltIn.Concat(customs).ToArray();
    }

    public static ScenarioMode? GetBuiltIn(string? id)
    {
        return BuiltIn.FirstOrDefault(mode => mode.Id == id);
    }

    public static ScenarioMode Get(string? id)
    {
        return All.FirstOrDefault(mode => mode.Id == id) ?? DefaultMode;
    }
}

public static class AppCatalog
{
    private static Dictionary<string, ModeTarget> _dynamicTargets = new(StringComparer.OrdinalIgnoreCase);
    public static readonly ModeTarget[] All =
    {
        ScenarioModes.DshTarget,
        ScenarioModes.DesktopPetTarget,
        ScenarioModes.EdgeTarget,
        ScenarioModes.ClashTarget,
        ScenarioModes.CodeTarget,
        ScenarioModes.TerminalTarget,
        ScenarioModes.NotepadTarget,
        ScenarioModes.ExplorerTarget,
    };
    private static readonly HashSet<string> StaticKeys = new(All.Select(t => t.Key), StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> ResolvedExecutables = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource> InstalledIconSources = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource?> AppIconCache = new(StringComparer.OrdinalIgnoreCase);

    public static ModeTarget? Get(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }
        var staticTarget = All.FirstOrDefault(target => target.Key == key);
        if (staticTarget is not null)
        {
            return staticTarget;
        }
        if (_dynamicTargets.TryGetValue(key, out var dynamicTarget))
        {
            return IsSelfTarget(dynamicTarget) ? null : dynamicTarget;
        }
        var created = CreateDynamicTarget(key);
        return IsSelfTarget(created) ? null : created;
    }

    public static bool MatchesAnyWindow(string? appKey, string processName, string title)
    {
        var target = Get(appKey);
        if (target is not null && target.Matches(processName, title))
        {
            return true;
        }
        var normalized = (appKey ?? "").Trim();
        if (!normalized.Contains('!', StringComparison.Ordinal))
        {
            return false;
        }
        var bang = normalized.IndexOf('!');
        var appPart = bang > 0 && bang + 1 < normalized.Length ? normalized.Substring(bang + 1) : "";
        var packagePart = bang > 0 ? normalized.Substring(0, bang) : normalized;
        var process = (processName ?? "").ToLowerInvariant();
        if (appPart.Length >= 4 && !appPart.StartsWith("app", StringComparison.OrdinalIgnoreCase)
            && (process.Contains(appPart.ToLowerInvariant()) || appPart.Contains(process, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        if (packagePart.Length >= 4
            && (process.Contains(packagePart.ToLowerInvariant()) || packagePart.Contains(process, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        if (string.Equals(processName, "SystemSettings", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(title)
                && (title.Contains("Settings", StringComparison.OrdinalIgnoreCase)
                    || title.Contains("设置", StringComparison.Ordinal)))
            {
                return true;
            }
        }
        if (string.Equals(processName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            var dynamicTarget = Get(normalized);
            if (dynamicTarget is not null)
            {
                var expected = dynamicTarget.Label.Trim();
                if (!string.IsNullOrEmpty(expected)
                    && title.Contains(expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                // A localized AppFrame title is not always equal to the refreshed
                // marketing label (e.g. "Windows 安全中心" vs "Windows Security").
                // Keep the fallback tied to the immutable AppID identity, not a
                // mutable display string and not an application-specific title.
                if (appPart.Length >= 6
                    && packagePart.Length >= 6
                    && title.Length > 0
                    && normalized.Contains('_', StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        return false;
    }

    public static ModeTarget[] GetAllTargets()
    {
        return All.Concat(_dynamicTargets.Values).Where(target => !IsSelfTarget(target)).ToArray();
    }

    private static bool IsSelfName(string? name)
    {
        var value = (name ?? "").Trim();
        return value.Equals("车机桌面", StringComparison.OrdinalIgnoreCase)
            || value.Equals("CardDesk", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSelfApp(InstalledAppInfo app)
    {
        if (app is null) return false;
        if (IsSelfName(app.Name)) return true;
        if ((app.AppId ?? "").IndexOf("carddesk", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if ((app.ShortcutPath ?? "").IndexOf("carddesk", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    public static bool IsSelfTarget(ModeTarget target)
    {
        if (target is null) return false;
        if (IsSelfName(target.Label)) return true;
        if ((target.Key ?? "").IndexOf("carddesk", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        var hint = ResolveExecutableHint(target);
        try
        {
            var own = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(hint) && !string.IsNullOrWhiteSpace(own)
                && string.Equals(Path.GetFullPath(hint), Path.GetFullPath(own), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch
        {
        }
        return false;
    }

    /// <summary>
    /// Canonical identity for picker de-duplication: treats aliases of the
    /// same executable as one app while leaving distinct programs selectable.
    /// </summary>
    public static string AppIdentityKey(ModeTarget target)
    {
        var key = (target.Key ?? "").Trim().ToLowerInvariant();
        var executable = ResolveExecutableHint(target);
        var exeName = string.IsNullOrWhiteSpace(executable) ? "" : Path.GetFileName(executable).ToLowerInvariant();
        if (key is "dsh" or "com.deepseek.dsh" || exeName == "deepseek harness.exe") return "canonical:dsh";
        if (key is "edge" or "msedge" || exeName == "msedge.exe") return "canonical:edge";
        if (key is "clash" or "io.github.clash-verge-rev.clash-verge-rev" || exeName == "clash-verge.exe") return "canonical:clash";
        if (key is "explorer" or "microsoft.windows.explorer" || exeName == "explorer.exe") return "canonical:explorer";
        if (!string.IsNullOrWhiteSpace(executable))
        {
            return "exe:" + Path.GetFullPath(executable).ToLowerInvariant();
        }
        return "appid:" + key;
    }

    /// <summary>Targets shown by add/switch picker; aliases and CardDesk itself are removed.</summary>
    public static ModeTarget[] GetCardPickerTargets()
    {
        var ownExecutable = "";
        try { ownExecutable = Environment.ProcessPath ?? ""; } catch { }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ModeTarget>();
        foreach (var target in GetAllTargets())
        {
            var hint = ResolveExecutableHint(target);
            if (!string.IsNullOrWhiteSpace(ownExecutable) && !string.IsNullOrWhiteSpace(hint)
                && Path.GetFileName(hint).Equals(Path.GetFileName(ownExecutable), StringComparison.OrdinalIgnoreCase)
                && AppIdentityKey(target).StartsWith("exe:", StringComparison.Ordinal))
            {
                continue;
            }
            if (string.Equals(target.Label, "车机桌面", StringComparison.OrdinalIgnoreCase)) continue;
            if (seen.Add(AppIdentityKey(target)))
            {
                result.Add(target);
            }
        }
        return result.ToArray();
    }

    public static ImageSource? GetInstalledIconSource(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (string.Equals(key, "desktop-pet", StringComparison.OrdinalIgnoreCase))
        {
            return AppIconCache.GetValueOrDefault("desktop-pet");
        }
        if (!InstalledIconSources.TryGetValue(key, out var icon))
        {
            var app = InstalledAppService.GetAll().FirstOrDefault(item =>
                string.Equals(item.AppId, key, StringComparison.OrdinalIgnoreCase));
            icon = app?.IconSource;
            if (icon is not null) InstalledIconSources[key] = icon;
        }
        return icon;
    }

    /// <summary>
    /// Real icon for a workspace app: installed Start-menu icon first, otherwise
    /// the associated icon of the target executable. Null falls back to the
    /// existing vector icon so the workspace still renders.
    /// </summary>
    public static ImageSource? GetAppIconSource(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (AppIconCache.TryGetValue(key, out var cached)) return cached;
        if (string.Equals(key, "desktop-pet", StringComparison.OrdinalIgnoreCase))
        {
            var petIcon = DesktopPetIconCache.Icon;
            AppIconCache[key] = petIcon;
            return petIcon;
        }
        ImageSource? icon = GetInstalledIconSource(key);
        if (icon is null)
        {
            var target = Get(key);
            var hint = target is null ? null : ResolveExecutableHint(target);
            if (!string.IsNullOrWhiteSpace(hint)
                && hint.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && File.Exists(hint))
            {
                icon = InstalledAppService.GetIconForPath(hint);
            }
        }
        AppIconCache[key] = icon;
        return icon;
    }

    public static void RefreshInstalledTargets()
    {
        try
        {
            foreach (var app in InstalledAppService.GetAll())
            {
                if (string.IsNullOrWhiteSpace(app.AppId) || StaticKeys.Contains(app.AppId))
                {
                    continue;
                }
                AddInstalledTarget(app);
            }
        }
        catch
        {
        }
    }

    public static void AddInstalledTarget(InstalledAppInfo app)
    {
        if (string.IsNullOrWhiteSpace(app.AppId) || StaticKeys.Contains(app.AppId) || IsSelfApp(app))
        {
            return;
        }
        var patterns = BuildPatterns(app);
        var isTaskManager = IsTaskManagerApp(app);
        var launchPath = ResolveLaunchPath(app);
        if (isTaskManager)
        {
            patterns = patterns.Concat(new[] { "taskmgr" }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            launchPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "Taskmgr.exe");
        }
        var icon = ResolveIcon(app);
        var executable = !string.IsNullOrWhiteSpace(launchPath)
            && File.Exists(launchPath) && launchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? launchPath
            : ShortcutExecutableResolver.Resolve(app);
        // Shell namespace entries such as This PC have no shortcut executable
        // and their localized display name may differ from the window title
        // (e.g. App Name "此电脑" but Explorer window title "This PC"). They are
        // rendered by explorer.exe, so use that process identity for matching.
        if (string.IsNullOrWhiteSpace(executable)
            && (string.Equals(app.AppId, "Microsoft.Windows.Computer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(app.AppId, "Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase)))
        {
            executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        }
        if (!string.IsNullOrWhiteSpace(executable))
        {
            ResolvedExecutables[app.AppId] = executable;
        }
        // Git Bash is a launcher: git-bash.exe starts the real mintty.exe
        // terminal window. Match the terminal process, never a generic token
        // such as the truncated "microsoft" from a dotted shell AppID.
        var isGitBashLauncher = string.Equals(app.Name?.Trim(), "Git Bash", StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(executable)
                && string.Equals(Path.GetFileName(executable), "git-bash.exe", StringComparison.OrdinalIgnoreCase));
        if (isGitBashLauncher)
        {
            patterns = patterns.Concat(new[] { "mintty" }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        var isNvidiaControlPanel = string.Equals(app.Name?.Trim(), "NVIDIA Control Panel", StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(app.AppId)
                && app.AppId.IndexOf("NVIDIACorp.NVIDIAControlPanel", StringComparison.OrdinalIgnoreCase) >= 0);
        if (isNvidiaControlPanel)
        {
            patterns = patterns.Concat(new[] { "nvcplui" }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        if (app.IconSource is not null)
        {
            InstalledIconSources[app.AppId] = app.IconSource;
        }
        _dynamicTargets[app.AppId] = new ModeTarget(
            app.AppId,
            string.IsNullOrWhiteSpace(app.Name) ? Path.GetFileName(app.AppId) : app.Name,
            patterns,
            launchPath,
            null,
            false,
            icon);
    }

    private static bool IsTaskManagerApp(InstalledAppInfo app)
    {
        if (app is null) return false;
        var name = (app.Name ?? "").Trim();
        if (name.Equals("任务管理器", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Task Manager", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return (app.AppId ?? "").IndexOf("5E8FC15D-96C5-8C7D-B1AF-2757B67E4C6D", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static bool IsTaskManagerTarget(ModeTarget target)
    {
        if (target is null) return false;
        var label = (target.Label ?? "").Trim();
        if (label.Equals("任务管理器", StringComparison.OrdinalIgnoreCase)
            || label.Equals("Task Manager", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if ((target.Key ?? "").IndexOf("5E8FC15D-96C5-8C7D-B1AF-2757B67E4C6D", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }
        var hint = ResolveExecutableHint(target);
        return !string.IsNullOrWhiteSpace(hint)
            && string.Equals(Path.GetFileName(hint), "Taskmgr.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Executable path inferred from the shell AppID shortcut, if any.</summary>
    public static string? ResolveExecutableHint(ModeTarget target)
    {
        if (ResolvedExecutables.TryGetValue(target.Key, out var resolved))
        {
            return resolved;
        }
        if (!string.IsNullOrWhiteSpace(target.LaunchPath)
            && File.Exists(target.LaunchPath)
            && target.LaunchPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return target.LaunchPath;
        }
        return null;
    }

    private static ModeTarget CreateDynamicTarget(string key)
    {
        // Dotted shell identities such as Microsoft.VisualStudioCode are not
        // file extensions; keep the complete leaf as the fallback display name.
        var leaf = Path.GetFileName(key);
        var display = leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || leaf.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(leaf)
            : leaf;
        var fake = new InstalledAppInfo { Name = string.IsNullOrWhiteSpace(display) ? key : display, AppId = key };
        AddInstalledTarget(fake);
        return _dynamicTargets.TryGetValue(key, out var target) ? target : null!;
    }

    private static string[] BuildPatterns(InstalledAppInfo app)
    {
        var patterns = new List<string>();
        if (string.IsNullOrWhiteSpace(app.AppId))
        {
            return new[] { "unknown" };
        }
        if (!IsAumid(app.AppId))
        {
            // Only real file-like shortcuts have an extension to strip. Shell
            // identities can legitimately contain dots (Microsoft.VisualStudioCode);
            // treating ".VisualStudioCode" as an extension produced the broad pattern
            // "microsoft", which falsely matched hidden Microsoft Defender windows.
            var file = Path.GetFileName(app.AppId);
            var shortcutExtension = Path.GetExtension(file);
            if (shortcutExtension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".msc", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".cpl", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".url", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".com", StringComparison.OrdinalIgnoreCase)
                || shortcutExtension.Equals(".scr", StringComparison.OrdinalIgnoreCase))
            {
                file = Path.GetFileNameWithoutExtension(file);
            }
            if (!string.IsNullOrWhiteSpace(file))
            {
                patterns.Add(file.ToLowerInvariant());
            }
        }
        else
        {
            var package = app.AppId.Split('!')[0];
            var packagePrefix = package.Split('_')[0];
            if (!string.IsNullOrWhiteSpace(app.Name))
            {
                patterns.Add(app.Name.ToLowerInvariant());
            }
            if (!string.IsNullOrWhiteSpace(package))
            {
                patterns.Add(package.ToLowerInvariant());
            }
            if (!string.IsNullOrWhiteSpace(packagePrefix))
            {
                patterns.Add(packagePrefix.ToLowerInvariant());
            }
        }
        if (!string.IsNullOrWhiteSpace(app.Name))
        {
            patterns.Add(app.Name.ToLowerInvariant());
        }
        if (patterns.Count == 0)
        {
            patterns.Add(app.AppId.ToLowerInvariant());
        }
        return patterns.Distinct().ToArray();
    }

    private static string ResolveLaunchPath(InstalledAppInfo app)
    {
        if (!IsAumid(app.AppId))
        {
            var resolved = ResolveKnownFolderPath(app.AppId);
            if (resolved is not null)
            {
                return resolved;
            }
            if (app.AppId.Contains('\\'))
            {
                return app.AppId;
            }
            if (app.AppId.Contains('!'))
            {
                return "aumid:" + app.AppId;
            }
            if (Path.IsPathRooted(app.AppId))
            {
                return app.AppId;
            }
            if (File.Exists(app.AppId)
                || app.AppId.Contains(':')
                || app.AppId.Contains('/'))
            {
                return app.AppId;
            }
            // AppID is a shell AppsFolder identity such as Microsoft.Windows.ControlPanel.
            return "aumid:" + app.AppId;
        }
        return "aumid:" + app.AppId;
    }

    public static string? ResolveKnownFolderPath(string appId)
    {
        if (!appId.StartsWith("{", StringComparison.Ordinal))
        {
            return null;
        }
        var brace = appId.IndexOf('}');
        if (brace <= 1 || brace + 1 >= appId.Length || appId[brace + 1] != '\\')
        {
            return null;
        }
        var guid = appId.Substring(1, brace - 1);
        if (!Guid.TryParse(guid, out var normalized))
        {
            return null;
        }
        var folder = normalized.ToString("B").ToUpperInvariant() switch
        {
            "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}" =>
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System)),
            "{F38BF404-1D43-42F2-9305-67DE0B28FC23}" => Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "{6D809377-6AF0-444B-8957-A3773F02200E}" =>
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}" =>
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}" =>
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64"),
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }
        var relative = appId.Substring(brace + 2).Replace('/', '\\').TrimStart('\\');
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }
        var candidate = Path.Combine(folder, relative);
        return File.Exists(candidate) ? candidate : null;
    }

    private static IconKind ResolveIcon(InstalledAppInfo app)
    {
        var name = (app.Name ?? "").ToLowerInvariant();
        if (name.Contains("edge") || name.Contains("chrome") || name.Contains("browser"))
        {
            return IconKind.Globe;
        }
        return IconKind.App;
    }

    private static bool IsAumid(string appId)
    {
        return appId.Contains('!') || (appId.Contains('_') && !appId.Contains(":\\"));
    }
}

public static class DeskGeometry
{
    public const double TopBarHeight = 58;
    public const double BottomBarHeight = 84;
    public const double OuterMargin = 20;
    public const double Gap = 18;
    public const double CardHeaderHeight = 40;
    public const double WindowInset = 8;
    public const double CardRadius = 22;
    public const double MiddleTopGap = 10;
    public const double MiddleBottomGap = 10;
    public const int GridColumns = 12;
    public const int MinCardSpan = 2;

    public readonly record struct GridMetrics(Rect Area, double TrackWidth, double Step);

    public static Rect MiddleAreaRect(double width, double height)
    {
        var areaWidth = Math.Max(0, width - OuterMargin * 2);
        var areaHeight = Math.Max(0, height - TopBarHeight - BottomBarHeight - MiddleTopGap - MiddleBottomGap);
        return new Rect(OuterMargin, TopBarHeight + MiddleTopGap, areaWidth, areaHeight);
    }

    public static GridMetrics GetGridMetrics(double width, double height)
    {
        var area = MiddleAreaRect(width, height);
        var track = Math.Max(1, (area.Width - Gap * (GridColumns - 1)) / GridColumns);
        return new GridMetrics(area, track, track + Gap);
    }

    public static int[] EvenSpans(int count)
    {
        if (count <= 1)
        {
            return new[] { GridColumns };
        }
        count = Math.Clamp(count, 1, 6);
        var result = new int[count];
        var baseSpan = GridColumns / count;
        var remainder = GridColumns % count;
        for (var i = 0; i < count; i++)
        {
            result[i] = baseSpan + (i < remainder ? 1 : 0);
        }
        return result;
    }

    public static Rect[] GridTrackRects(double width, double height)
    {
        var metrics = GetGridMetrics(width, height);
        var result = new Rect[GridColumns];
        for (var i = 0; i < GridColumns; i++)
        {
            result[i] = new Rect(metrics.Area.Left + i * metrics.Step, metrics.Area.Top, metrics.TrackWidth, metrics.Area.Height);
        }
        return result;
    }

    public static Rect[] ColumnRects(double width, double height, int[] spans)
    {
        if (spans is null || spans.Length == 0)
        {
            return Array.Empty<Rect>();
        }
        var metrics = GetGridMetrics(width, height);
        var result = new Rect[spans.Length];
        var x = metrics.Area.Left;
        for (var i = 0; i < spans.Length; i++)
        {
            var span = Math.Max(1, spans[i]);
            var cardWidth = span * metrics.TrackWidth + (span - 1) * Gap;
            result[i] = new Rect(x, metrics.Area.Top, cardWidth, metrics.Area.Height);
            x += cardWidth + Gap;
        }
        return result;
    }

    public static Rect CardRect(double width, double height, int[] spans, int slotIndex)
    {
        var columns = ColumnRects(width, height, spans);
        return slotIndex >= 0 && slotIndex < columns.Length ? columns[slotIndex] : Rect.Empty;
    }

    public static Rect BodyRect(Rect card, bool nativeChrome)
    {
        if (nativeChrome)
        {
            return new Rect(
                card.Left + WindowInset,
                card.Top + WindowInset,
                Math.Max(0, card.Width - WindowInset * 2),
                Math.Max(0, card.Height - WindowInset * 2));
        }
        return new Rect(
            card.Left + WindowInset,
            card.Top + CardHeaderHeight,
            Math.Max(0, card.Width - WindowInset * 2),
            Math.Max(0, card.Height - CardHeaderHeight - WindowInset));
    }
}

public static class AppVisuals
{
    public static AppVisual Describe(string processName, string title)
    {
        var process = (processName ?? "").ToLowerInvariant();
        var windowTitle = title ?? "";
        if (process.Contains("deepseek"))
        {
            return new AppVisual("AI 对话", IconKind.Chat, Color.FromRgb(255, 138, 61));
        }
        if (process.Contains("msedge") || process.Contains("chrome") || process.Contains("firefox") || process.Contains("brave"))
        {
            return new AppVisual("浏览器", IconKind.Globe, Color.FromRgb(77, 163, 255));
        }
        if (process.Contains("clash") || process.Contains("verge"))
        {
            return new AppVisual("网络", IconKind.Shield, Color.FromRgb(71, 215, 160));
        }
        if (process.Contains("explorer"))
        {
            return new AppVisual("文件", IconKind.Folder, Color.FromRgb(255, 200, 87));
        }
        if (process.Contains("windowsterminal") || process.Contains("powershell") || process.Contains("pwsh") || process.Contains("cmd"))
        {
            return new AppVisual("终端", IconKind.Terminal, Color.FromRgb(125, 211, 252));
        }
        if (process.Contains("notepad"))
        {
            return new AppVisual("草稿", IconKind.Pen, Color.FromRgb(255, 209, 102));
        }
        if (process.Contains("code"))
        {
            return new AppVisual("编辑器", IconKind.Code, Color.FromRgb(167, 139, 250));
        }
        if (process.Contains("calculator") || windowTitle.Contains("Calculator", StringComparison.OrdinalIgnoreCase))
        {
            return new AppVisual("计算器", IconKind.Calculator, Color.FromRgb(140, 158, 255));
        }
        if (process.Contains("systemsettings") || windowTitle.Equals("Settings", StringComparison.OrdinalIgnoreCase))
        {
            return new AppVisual("设置", IconKind.Settings, Color.FromRgb(122, 167, 255));
        }
        return new AppVisual("应用", IconKind.App, Color.FromRgb(159, 179, 200));
    }
}
