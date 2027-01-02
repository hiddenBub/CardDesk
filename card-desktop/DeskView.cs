using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CardDesk;

public sealed class DeskView : FrameworkElement
{
    private readonly DispatcherTimer _tooltipTimer;
    private readonly DispatcherTimer _marqueeTimer;
    private readonly DispatcherTimer _recentPressTimer;
    private readonly DispatcherTimer _recentWobbleTimer;
    private readonly Stopwatch _recentPressClock = new();
    private string? _recentPressKey;
    private Point _recentPressPoint;
    private bool _recentPressSynthetic;
    private bool _recentEditMode;
    private double _recentWobblePhase;
    private readonly Dictionary<string, double> _recentWobbleOffsets = new(StringComparer.OrdinalIgnoreCase);
    private const double RecentLongPressSeconds = 2.0;
    private const double RecentWobbleAmplitudeDegrees = 4.0;
    private HoverTooltipWindow? _hoverTooltip;
    private string? _pendingTooltip;
    private Point _tooltipMouse;
    private int _marqueeCardIndex = -1;
    private double _marqueeOffset;
    private bool _overlayInputBlocked;
    private double _pageSlideOffset;
    private bool _selectionAnimActive;
    private Rect _selectionFrom;
    private Rect _selectionTo;
    private readonly Stopwatch _selectionClock = new();
    // The moving selection border lives in its own visual so a 60fps border
    // animation never invalidates/re-renders the full desktop visual tree.
    private readonly DrawingVisual _selectionLayer = new();
    private const double SelectionAnimDurationMs = 320;

    public DeskView()
    {
        _tooltipTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _tooltipTimer.Tick += (_, _) =>
        {
            _tooltipTimer.Stop();
            if (string.IsNullOrWhiteSpace(_pendingTooltip))
            {
                return;
            }
            _hoverTooltip ??= new HoverTooltipWindow();
            _hoverTooltip.ShowText(_pendingTooltip, _tooltipMouse);
        };
        _marqueeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _marqueeTimer.Tick += (_, _) =>
        {
            if (_marqueeCardIndex < 0)
            {
                _marqueeTimer.Stop();
                return;
            }
            _marqueeOffset += 1.6;
            InvalidateVisual();
        };
        _recentPressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _recentPressTimer.Tick += (_, _) => RecentPressTick();
        _recentWobbleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        _recentWobbleTimer.Tick += (_, _) =>
        {
            if (!_recentEditMode)
            {
                _recentWobbleTimer.Stop();
                return;
            }
            _recentWobblePhase += 0.38;
            InvalidateVisual();
        };
        AddVisualChild(_selectionLayer);
        Unloaded += (_, _) =>
        {
            HideTooltip();
            _recentPressTimer.Stop();
            _recentWobbleTimer.Stop();
            StopSelectionRendering();
            _selectionAnimActive = false;
            ClearSelectionLayer();
            _recentPressClock.Reset();
            _recentPressKey = null;
            _recentEditMode = false;
            _recentWobbleOffsets.Clear();
        };
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index)
    {
        if (index != 0) throw new ArgumentOutOfRangeException(nameof(index));
        return _selectionLayer;
    }

    public DeskState State { get; set; } = new();
    public bool IsRecentEditMode => _recentEditMode;
    public string RecentWobbleAnglesForVerification()
    {
        if (!_recentEditMode) return "inactive";
        return string.Join(",", (State.RecentApps ?? new List<RecentAppItem>()).Select(item => GetRecentWobbleAngleDegrees(item.Key).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)));
    }

    public event Action? LayoutChanged;
    public event Action? LayoutSettled;
    public event Action<string>? ModeRequested;
    public event Action<int>? QuickActionRequested;
    public event Action? ResetRatiosRequested;
    public event Action? SettingsRequested;
    public event Action<int, WindowAction>? WindowControlRequested;
    public event Action<int>? CardActivateRequested;
    public event Action<int>? SelectCardRequested;
    public event Action<int, int>? CardAppMoveRequested;
    public event Action? TrayMenuRequested;
    public event Action<string>? PinnedTrayRequested;
    public event Action<string>? LayoutRequested;
    public event Action? ReturnDesktopRequested;
    public event Action? WallpaperRequested;
    public event Action<int>? PageRequested;
    public event Action<int>? PageSelectedRequested;
    public event Action<int>? CardAddRequested;
    public event Action<int>? CardAppsRequested;
    public event Action? MessagesRequested;
    public event Action<string>? RecentAppRequested;
    public event Action<string>? RecentAppNewInstanceRequested;
    public event Action<string>? RecentAppDeleteRequested;
    public event Action? AppCatalogRequested;
    public event Action? PetPokeRequested;
    public event Action<DrawingContext>? PetDrawRequested;
    public void InvalidatePet()
    {
        RenderStats.PetInvalidates++;
        InvalidateVisual();
    }

    /// <summary>Whole-shell redraw request from the controller, tracked for perf diagnostics.</summary>
    public void RefreshShell()
    {
        RenderStats.ShellInvalidates++;
        InvalidateVisual();
    }

    /// <summary>主题热切换：刷子已由 UiTheme 回调刷新，这里强制整体重绘。</summary>
    public void RefreshTheme()
    {
        RefreshShell();
    }

    /// <summary>Horizontal slide shared with the native card windows during a page switch.</summary>
    public void SetPageSlideOffset(double offsetDip)
    {
        if (Math.Abs(_pageSlideOffset - offsetDip) < 0.01)
        {
            return;
        }
        _pageSlideOffset = offsetDip;
        InvalidateVisual();
    }

    public double PageSlideOffsetForVerification => _pageSlideOffset;

    /// <summary>Moves the orange selected-card frame from the previous card to the new one.</summary>
    public void AnimateSelectionFrame(Rect from, Rect to)
    {
        if (from.IsEmpty || to.IsEmpty)
        {
            return;
        }
        _selectionFrom = from;
        _selectionTo = to;
        AppLog.Write($"SelectionFrame: start from={from.Left:0},{from.Top:0} to={to.Left:0},{to.Top:0}");
        StopSelectionRendering();
        _selectionClock.Restart();
        _selectionAnimActive = true;
        // The moving frame is a separate visual child, so the shell must be
        // redrawn once here to remove the previous static selected border.
        InvalidateVisual();
        CompositionTarget.Rendering += OnSelectionFrameRendering;
        RenderSelectionLayer();
    }

    public void CancelSelectionAnimation()
    {
        _selectionAnimActive = false;
        StopSelectionRendering();
        ClearSelectionLayer();
        InvalidateVisual();
    }

    private void StopSelectionRendering()
    {
        CompositionTarget.Rendering -= OnSelectionFrameRendering;
        _selectionClock.Stop();
    }

    private void OnSelectionFrameRendering(object? sender, EventArgs e)
    {
        if (!_selectionAnimActive)
        {
            StopSelectionRendering();
            ClearSelectionLayer();
            InvalidateVisual();
            return;
        }
        var progress = Math.Clamp(_selectionClock.Elapsed.TotalMilliseconds / SelectionAnimDurationMs, 0, 1);
        RenderSelectionLayer(progress);
        if (progress >= 1)
        {
            _selectionAnimActive = false;
            StopSelectionRendering();
            ClearSelectionLayer();
            // Clearing the layer alone does not repaint the shell's static
            // border. Without this invalidation the selected frame vanishes
            // after every transition until some unrelated RefreshShell call.
            InvalidateVisual();
            AppLog.Write("SelectionFrame: complete");
        }
    }

    /// <summary>Draws only the moving border, independent of the full shell.</summary>
    private void RenderSelectionLayer(double? progressOverride = null)
    {
        using var dc = _selectionLayer.RenderOpen();
        if (!_selectionAnimActive) return;
        var progress = progressOverride
            ?? Math.Clamp(_selectionClock.Elapsed.TotalMilliseconds / SelectionAnimDurationMs, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);
        double Lerp(double a, double b) => a + (b - a) * eased;
        var rect = new Rect(
            Lerp(_selectionFrom.Left, _selectionTo.Left),
            Lerp(_selectionFrom.Top, _selectionTo.Top),
            Lerp(_selectionFrom.Width, _selectionTo.Width),
            Lerp(_selectionFrom.Height, _selectionTo.Height));
        dc.DrawRoundedRectangle(null, SelectionPen, rect, DeskGeometry.CardRadius, DeskGeometry.CardRadius);
    }

    private void ClearSelectionLayer()
    {
        using var _ = _selectionLayer.RenderOpen();
    }

    public string ThemeBrushSummary => $"primary={TextPrimary.Color} pill={PillFill.Color} card={CardFill.Color} root={RootBrush.GradientStops[0].Color}";

    private const double ModeButtonWidth = 94;
    private const double BottomControlHeight = 42;
    private const double BottomControlYOffset = 34;
    private const double BottomCaptionYOffset = 14;
    private const double StatusPillWidth = 330;
    private const double CardToolbarStartX = 190;
    private const double TopActionHeight = 34;
    private const double PinnedTrayIconSize = 34;

    private static readonly FontFamily UiFont = new("Microsoft YaHei UI");
    private static readonly Typeface RegularTypeface = new(UiFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface SemiBoldTypeface = new(UiFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface BoldTypeface = new(UiFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly SolidColorBrush TextPrimary = UiTheme.Brush(242, 246, 250);
    private static readonly SolidColorBrush TextSecondary = UiTheme.Brush(147, 168, 186);
    private static readonly SolidColorBrush TextMuted = UiTheme.Brush(93, 114, 133);
    private static readonly SolidColorBrush Accent = UiTheme.Brush(255, 138, 61);
    private static readonly SolidColorBrush AccentStrong = UiTheme.Brush(255, 107, 44);
    private static readonly SolidColorBrush White = UiTheme.Brush(255, 255, 255);
    private static readonly SolidColorBrush DarkInk = MakeRawBrush(27, 18, 11);
    private static readonly SolidColorBrush CardFill = UiTheme.Brush(17, 26, 35);
    private static readonly SolidColorBrush CardStroke = UiTheme.Brush(38, 56, 71);
    private static readonly SolidColorBrush PillFill = UiTheme.Brush(16, 26, 35);
    private static readonly SolidColorBrush PillHover = UiTheme.Brush(23, 38, 52);
    private static readonly SolidColorBrush PillStroke = UiTheme.Brush(36, 54, 69);
    private static readonly SolidColorBrush TopBarFill = UiTheme.Brush(10, 17, 24);
    private static readonly SolidColorBrush BottomBarFill = UiTheme.Brush(10, 18, 26);
    private static readonly SolidColorBrush DividerBrush = UiTheme.Brush(29, 43, 56);
    private static readonly SolidColorBrush TrackBrush = UiTheme.Brush(45, 64, 81);
    private static readonly SolidColorBrush SwitchOffBrush = UiTheme.Brush(43, 59, 74);
    private static readonly SolidColorBrush Green = UiTheme.Brush(74, 222, 128);
    private static readonly SolidColorBrush Blue = UiTheme.Brush(77, 163, 255);
    private static readonly SolidColorBrush Amber = UiTheme.Brush(255, 180, 84);
    private static readonly SolidColorBrush Purple = UiTheme.Brush(181, 156, 255);
    private static readonly SolidColorBrush Red = UiTheme.Brush(248, 113, 113);

    private static readonly SolidColorBrush WorkTintBrush = UiTheme.Brush(0, 0, 0, 34);
    private static readonly Pen WorkTintBorderPen = MakePen(UiTheme.Brush(0, 0, 0, 80), 1);
    private static readonly SolidColorBrush IconTileBrush = UiTheme.Brush(0, 0, 0, 28);
    private static readonly Pen IconTilePen = MakePen(UiTheme.Brush(0, 0, 0, 70), 1);
    private static readonly SolidColorBrush WallpaperScrimBrush = UiTheme.Brush(6, 11, 17, 92);
    private static readonly Pen DividerPen = MakePen(DividerBrush, 1);
    private static readonly Pen CardStrokePen = MakePen(CardStroke, 1);
    private static readonly Pen PillStrokePen = MakePen(PillStroke, 1);
    private static readonly Pen AccentPen = MakePen(Accent, 1.4);
    private static readonly Pen SelectionPen = MakePen(Accent, 2.0);
    private static readonly Pen WhitePen = MakePen(White, 2.2);
    private static readonly Pen DarkPen = MakePen(DarkInk, 2.2);
    private static readonly Pen SecondaryPen = MakePen(TextSecondary, 1.8);

    private static readonly LinearGradientBrush RootBrush = MakeLinear(
        new Point(0, 0), new Point(0.35, 1),
        Color.FromRgb(6, 11, 17), Color.FromRgb(13, 21, 30));
    private static readonly LinearGradientBrush TopBarBrush = MakeLinear(
        new Point(0, 0), new Point(0, 1),
        Color.FromRgb(12, 21, 30), Color.FromRgb(9, 16, 23));
    private static readonly LinearGradientBrush BottomBarBrush = MakeLinear(
        new Point(0, 0), new Point(0, 1),
        Color.FromRgb(12, 20, 29), Color.FromRgb(8, 14, 21));
    private static readonly LinearGradientBrush OrangeButtonBrush = MakeLinear(
        new Point(0, 0), new Point(1, 1),
        Color.FromRgb(255, 158, 77), Color.FromRgb(255, 107, 44));
    private static readonly LinearGradientBrush CardGradientBrush = MakeLinear(
        new Point(0, 0), new Point(0, 1),
        Color.FromRgb(19, 29, 39), Color.FromRgb(13, 22, 30));
    private static readonly SolidColorBrush ShadowBrush = UiTheme.Brush(0, 0, 0, 72);
    private static readonly SolidColorBrush ShadowSoftBrush = UiTheme.Brush(0, 0, 0, 34);
    private static readonly RadialGradientBrush OrangeGlow = MakeGlow(Color.FromArgb(44, 255, 138, 61));
    private static readonly RadialGradientBrush BlueGlow = MakeGlow(Color.FromArgb(34, 77, 163, 255));

    private static readonly Geometry ShieldGeometry = Geometry.Parse("M12,3 L19,6 V12 C19,16 16,19.5 12,21 C8,19.5 5,16 5,12 V6 Z");
    private static readonly Geometry ShieldCheckGeometry = Geometry.Parse("M8.5,12 L11,14.5 L15.5,9.5");
    private static readonly Geometry FolderGeometry = Geometry.Parse("M3,7.5 C3,6.1 4.1,5 5.5,5 H9 L11,7 H18.5 C19.9,7 21,8.1 21,9.5 V17 C21,18.4 19.9,19.5 18.5,19.5 H5.5 C4.1,19.5 3,18.4 3,17 Z");
    private static readonly Geometry FolderLineGeometry = Geometry.Parse("M3,10 H21");
    private static readonly Geometry TerminalChevronGeometry = Geometry.Parse("M7,9 L10.5,12 L7,15");
    private static readonly Geometry TerminalLineGeometry = Geometry.Parse("M12.5,15 H16.5");
    private static readonly Geometry PenGeometry = Geometry.Parse("M4,20 L5.5,14 L16,3.5 L20.5,8 L10,18.5 Z");
    private static readonly Geometry PenLine1 = Geometry.Parse("M14,5.5 L18.5,10");
    private static readonly Geometry PenLine2 = Geometry.Parse("M5.5,14 L10,18.5");
    private static readonly Geometry CodeLeft = Geometry.Parse("M8,6 L3,12 L8,18");
    private static readonly Geometry CodeRight = Geometry.Parse("M16,6 L21,12 L16,18");
    private static readonly Geometry Wifi1 = Geometry.Parse("M3,9 C6,5.5 18,5.5 21,9");
    private static readonly Geometry Wifi2 = Geometry.Parse("M6,13 C8,10.8 16,10.8 18,13");
    private static readonly Geometry Wifi3 = Geometry.Parse("M9,17 C10,15.8 14,15.8 15,17");
    private static readonly Geometry ClockHands = Geometry.Parse("M12,7 V12 L15.5,14");
    private static readonly Geometry HomeGeometry = Geometry.Parse("M3,11 L12,3 L21,11 V21 H15 V15 H9 V21 H3 Z");
    private static readonly Geometry ChatTailGeometry = Geometry.Parse("M7,17 L5.5,21 L11,17");
    private static readonly Geometry TokenRing1 = Geometry.Parse("M4,11.5 C6,13 18,13 20,11.5");
    private static readonly Geometry TokenRing2 = Geometry.Parse("M4,17 C6,20 18,20 20,17");
    private static readonly Geometry PetEarsGeometry = Geometry.Parse("M7.5,13.5 C4.5,11 4,7.5 6.5,7.5 C8,7.5 9,9 9.5,10.5 M16.5,13.5 C19.5,11 20,7.5 17.5,7.5 C16,7.5 15,9 14.5,10.5");
    private static readonly Geometry VolumeBodyGeometry = Geometry.Parse("M4,10 H8 L13,6 V18 L8,14 H4 Z");
    private static readonly Geometry VolumeWave1Geometry = Geometry.Parse("M16,9 C18,11 18,13 16,15");
    private static readonly Geometry VolumeWave2Geometry = Geometry.Parse("M18.5,6.5 C22,10 22,14 18.5,17.5");
    private static readonly Geometry BluetoothGeometry = Geometry.Parse("M7,7 L17,17 L12,21 V3 L17,7 L7,17");

    private static readonly Dictionary<Brush, Pen> IconPenCache = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<Color, SolidColorBrush> AccentBrushCache = new();

    private static SolidColorBrush GetAccentBrush(Color color)
    {
        if (AccentBrushCache.TryGetValue(color, out var brush)) return brush;
        brush = new SolidColorBrush(color);
        brush.Freeze();
        AccentBrushCache[color] = brush;
        return brush;
    }

    private static Pen GetIconPen(Brush brush)
    {
        if (IconPenCache.TryGetValue(brush, out var pen)) return pen;
        pen = new Pen(brush, 2.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        IconPenCache[brush] = pen;
        return pen;
    }

    private string? _hoverKey;
    private SplitterDrag? _drag;
    private CardDrag? _cardDrag;
    private ImageBrush? _wallpaperBrush;
    private readonly List<(Rect Rect, string Key)> _topHits = new();
    private readonly Dictionary<string, string> _topTooltips = new();

    private sealed class SplitterDrag
    {
        public int Index { get; set; }
        public int PrefixBefore { get; set; }
        public int[] OriginalSpans { get; set; } = Array.Empty<int>();
    }

    private sealed class CardDrag
    {
        public int SourceIndex { get; init; }
        public string AppKey { get; init; } = "";
        public Point StartPoint { get; init; }
        public Point CurrentPoint { get; set; }
        public int TargetIndex { get; set; } = -1;
        public bool Started { get; set; }
    }

    private sealed record TopActionLayout(string Key, string Label, IconKind Icon, Rect Rect, bool Enabled);

    private sealed record CardToolbarLayout(List<(int Index, Rect Rect)> Chips, List<TopActionLayout> Actions, double DividerX, double EndX);

    public void SetHoverForTest(string? key)
    {
        _hoverKey = key;
        UpdateTooltip(key);
        UpdateMarquee(key);
        InvalidateVisual();
    }

    private void RegisterTopHit(Rect rect, string key, string tooltip)
    {
        _topHits.Add((rect, key));
        _topTooltips[key] = tooltip;
    }

    private static string StatusTooltip(TopStatusItem item)
    {
        return string.IsNullOrWhiteSpace(item.Tooltip) ? item.Title : item.Tooltip;
    }

    private void UpdateTooltip(string? key)
    {
        ToolTip = null;
        _tooltipTimer.Stop();
        _hoverTooltip?.HideTooltip();
        string? text = null;
        if (!string.IsNullOrWhiteSpace(key))
        {
            if (_topTooltips.TryGetValue(key, out var top))
            {
                text = top;
            }
            else if (key.StartsWith("split:", StringComparison.Ordinal)) text = "拖动调整卡片宽度（12 列网格）";
            else if (key.StartsWith("mode:", StringComparison.Ordinal)) text = "切换情景模式";
            else if (key.StartsWith("quick:", StringComparison.Ordinal)) text = "聚焦卡片";
            else if (key.StartsWith("close:", StringComparison.Ordinal)) text = "关闭";
            else if (key.StartsWith("carddrag:", StringComparison.Ordinal)) text = "按住拖动到其他卡片可移动应用；单击可聚焦卡片";
            else if (key.StartsWith("cardapps:", StringComparison.Ordinal)) text = "查看卡片应用";
            else if (key.StartsWith("add:", StringComparison.Ordinal)) text = "添加应用（可选择其他卡片的应用移入）";
            else if (key.StartsWith("page:", StringComparison.Ordinal)
                && int.TryParse(key.Substring("page:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pageIndex))
            {
                text = Loc.F("切换到屏幕 {0}", pageIndex + 1);
            }
            else if (key.StartsWith("card:", StringComparison.Ordinal)) text = State.ViewMode == "focus" ? "返回三屏卡片布局" : "点击卡片聚焦";
            else if (key.StartsWith("layout:", StringComparison.Ordinal)) text = "切换分屏布局";
            else if (key == "return") text = "返回桌面（三分屏）";
            else if (key == "topreturn") text = "返回主页（三分屏）";
            else if (key == "wallpaper") text = "设置壁纸";
            else if (key == "reset") text = "重置当前网格";
            else if (key == "settings") text = "设置";
            else if (key == "messages") text = "消息中心";
            else if (key == "catalog") text = "应用目录";
            else if (key.StartsWith("removerecent:", StringComparison.Ordinal))
            {
                var recentKey = key.Substring("removerecent:".Length);
                var recent = State.RecentApps?.FirstOrDefault(item => item.Key == recentKey);
                var title = recent is not null && !string.IsNullOrWhiteSpace(recent.Title) ? recent.Title : recentKey;
                text = recent?.IsClosing == true
                    ? Loc.F("正在关闭“{0}”…", title)
                    : Loc.F("关闭并移除“{0}”（关闭所有实例）", title);
            }
            else if (key.StartsWith("recent:", StringComparison.Ordinal))
            {
                var recentKey = key.Substring("recent:".Length);
                var recent = State.RecentApps?.FirstOrDefault(item => item.Key == recentKey);
                var recentTitle = recent is not null && !string.IsNullOrWhiteSpace(recent.Title) ? recent.Title : recentKey;
                text = _recentEditMode
                    ? Loc.F("{0} · 点击空白处退出编辑", recentTitle)
                    : Loc.F("{0} · 右键新建实例 · 长按 2 秒可删除", recentTitle);
            }
        }
        _pendingTooltip = text;
        if (!string.IsNullOrWhiteSpace(text))
        {
            _tooltipTimer.Start();
        }
    }

    private void HideTooltip()
    {
        _tooltipTimer.Stop();
        _pendingTooltip = null;
        _hoverTooltip?.HideTooltip();
    }

    private void UpdateMarquee(string? key)
    {
        var cardIndex = -1;
        if (key is not null && key.StartsWith("card:", StringComparison.Ordinal))
        {
            int.TryParse(key.Substring("card:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out cardIndex);
        }
        if (cardIndex != _marqueeCardIndex)
        {
            _marqueeCardIndex = cardIndex;
            _marqueeOffset = 0;
        }
        if (cardIndex >= 0)
        {
            if (!_marqueeTimer.IsEnabled)
            {
                _marqueeTimer.Start();
            }
        }
        else
        {
            _marqueeTimer.Stop();
            _marqueeOffset = 0;
        }
    }

    public void SetWallpaper(string? path)
    {
        _wallpaperBrush = null;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.DecodePixelWidth = 2560;
                image.EndInit();
                image.Freeze();
                var brush = new ImageBrush(image)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center,
                };
                brush.Freeze();
                _wallpaperBrush = brush;
            }
            catch
            {
                _wallpaperBrush = null;
            }
        }
        InvalidateVisual();
    }

    public void RenderPreview(DrawingContext dc, double width, double height)
    {
        var oldWidth = Width;
        var oldHeight = Height;
        Width = width;
        Height = height;
        Measure(new Size(width, height));
        Arrange(new Rect(0, 0, width, height));
        OnRender(dc);
        Width = oldWidth;
        Height = oldHeight;
    }

    protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
    {
        // The backdrop is drawn entirely by OnRender. Treat the full working area
        // as hit-testable so the top bar, card gaps and placeholders receive mouse
        // input even though no WPF Background brush is set.
        return new PointHitTestResult(this, hitTestParameters.HitPoint);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        RenderStats.Render();
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (_wallpaperBrush is not null)
        {
            dc.DrawRectangle(_wallpaperBrush, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(WallpaperScrimBrush, null, new Rect(0, 0, width, height));
        }
        else
        {
            dc.DrawRectangle(RootBrush, null, new Rect(0, 0, width, height));
        }
        dc.DrawEllipse(OrangeGlow, null, new Point(width * 0.10, DeskGeometry.TopBarHeight + height * 0.14), width * 0.30, height * 0.34);
        dc.DrawEllipse(BlueGlow, null, new Point(width * 0.89, height * 0.80), width * 0.27, height * 0.36);

        if (_drag is not null)
        {
            DrawGridGuides(dc, width, height);
        }
        DrawTopBar(dc, width);
        DrawBottomBar(dc, width, height);
        var sliding = Math.Abs(_pageSlideOffset) > 0.01;
        if (sliding)
        {
            dc.PushTransform(new TranslateTransform(_pageSlideOffset, 0));
        }
        DrawCards(dc, width, height);
        DrawSplitters(dc, width, height);
        PetDrawRequested?.Invoke(dc);
        if (sliding)
        {
            dc.Pop();
        }
        DrawCardDrag(dc);
    }

    private void DrawTopBar(DrawingContext dc, double width)
    {
        _topHits.Clear();
        _topTooltips.Clear();
        var detail = State.IsDetail;
        if (detail)
        {
            dc.DrawRectangle(CardGradientBrush, null, new Rect(0, 0, width, DeskGeometry.TopBarHeight));
            dc.DrawLine(DividerPen, new Point(0, DeskGeometry.TopBarHeight - 1), new Point(width, DeskGeometry.TopBarHeight - 1));
        }
        double toolbarEnd = 20;
        if (!detail)
        {
            var toolbar = GetCardToolbarLayout();
            if (toolbar.DividerX > 0)
            {
                dc.DrawLine(DividerPen, new Point(toolbar.DividerX, 21), new Point(toolbar.DividerX, 49));
            }
            foreach (var action in toolbar.Actions)
            {
                var hoveredAction = _hoverKey == action.Key && action.Enabled;
                var fill = hoveredAction ? PillHover : PillFill;
                var border = hoveredAction ? AccentPen : MakePen(PillStroke, 1);
                dc.DrawRoundedRectangle(fill, border, action.Rect, 12, 12);
                var iconBrush = action.Enabled ? (hoveredAction ? Accent : TextSecondary) : TextMuted;
                var labelBrush = action.Enabled ? TextPrimary : TextMuted;
                DrawIcon(dc, action.Icon, action.Rect.Left + 9, action.Rect.Top + 10, 15, iconBrush);
                DrawText(dc, action.Label, action.Rect.Left + 29, action.Rect.Top + 9, 11.5, SemiBoldTypeface, labelBrush, action.Rect.Width - 34);
                RegisterTopHit(action.Rect, action.Key, action.Key == "top:page"
                    ? Loc.F("切换页面（第 {0}/{1} 屏）", State.CurrentPage + 1, State.PageCount)
                    : Loc.T(action.Label));
            }
            toolbarEnd = toolbar.EndX;
        }

        var trayRect = GetTrayButtonRect(width);
        var pinnedTray = GetPinnedTrayRects(width);
        var rightBound = pinnedTray.Count > 0 ? pinnedTray[0].Rect.Left - 8 : trayRect.Left - 10;
        var rightItems = LayoutStatusItems(State.RightItems, 0, true, rightBound);
        foreach (var entry in rightItems)
        {
            DrawStatusItem(dc, entry.Item, entry.Rect);
            RegisterTopHit(entry.Rect, $"status:{entry.Item.Id}", StatusTooltip(entry.Item));
        }

        foreach (var entry in pinnedTray)
        {
            var hoveredTray = _hoverKey == $"pinnedtray:{entry.Item.Id}";
            dc.DrawRoundedRectangle(hoveredTray ? PillHover : PillFill, hoveredTray ? AccentPen : MakePen(PillStroke, 1), entry.Rect, 11, 11);
            DrawIcon(dc, entry.Item.Icon, entry.Rect.Left + 8, entry.Rect.Top + 8, 18, new SolidColorBrush(entry.Item.Accent));
            RegisterTopHit(entry.Rect, $"pinnedtray:{entry.Item.Id}", entry.Item.Title);
        }

        var trayHovered = _hoverKey == "tray";
        dc.DrawRoundedRectangle(trayHovered ? PillHover : PillFill, trayHovered ? AccentPen : MakePen(PillStroke, 1), trayRect, 13, 13);
        DrawIcon(dc, IconKind.Tray, trayRect.Left + 9, trayRect.Top + 10, 16, trayHovered ? Accent : TextSecondary);
        DrawIcon(dc, IconKind.ChevronDown, trayRect.Left + 27, trayRect.Top + 14, 12, trayHovered ? Accent : TextSecondary);
        RegisterTopHit(trayRect, "tray", "系统托盘");

        var rightEdge = rightItems.Count > 0
            ? rightItems[0].Rect.Left
            : (pinnedTray.Count > 0 ? pinnedTray[0].Rect.Left : trayRect.Left);
        var leftX = toolbarEnd + 14;
        if (!detail)
        {
            foreach (var entry in LayoutStatusItems(State.LeftItems, leftX, false, 0))
            {
                if (entry.Rect.Right > rightEdge - 14)
                {
                    break;
                }
                DrawStatusItem(dc, entry.Item, entry.Rect);
                RegisterTopHit(entry.Rect, $"status:{entry.Item.Id}", StatusTooltip(entry.Item));
            }
        }

    }

    private void DrawStatusItem(DrawingContext dc, TopStatusItem item, Rect rect)
    {
        var hovered = _hoverKey == $"status:{item.Id}";
        dc.DrawRoundedRectangle(hovered ? PillHover : PillFill, hovered ? AccentPen : MakePen(PillStroke, 1), rect, 14, 14);
        var hasValue = !string.IsNullOrWhiteSpace(item.Value);
        var iconLeft = hasValue ? rect.Left + 13 : rect.Left + (rect.Width - 18) / 2;
        DrawIcon(dc, item.Icon, iconLeft, rect.Top + 13, 18, new SolidColorBrush(item.Accent));
        if (hasValue)
        {
            DrawText(dc, item.Value, rect.Left + 37, rect.Top + 11, 13.5, SemiBoldTypeface, TextPrimary, rect.Width - 45);
        }
    }

    private void DrawBottomBar(DrawingContext dc, double width, double height)
    {
        var barTop = height - DeskGeometry.BottomBarHeight;

        if (State.IsDetail)
        {
            DrawRecentDock(dc, GetBottomRailStart(), barTop);
            DrawReturnDesktopIcon(dc);
            DrawBottomStatus(dc, width, barTop);
            return;
        }

        DrawText(dc, "情景模式", GetBottomRailStart(), barTop + BottomCaptionYOffset, 9.5, SemiBoldTypeface, TextSecondary, 120);
        foreach (var entry in GetModeButtons())
        {
            var mode = entry.Mode;
            var rect = entry.Rect;
            var active = State.CurrentMode == mode.Id;
            var hovered = _hoverKey == $"mode:{mode.Id}";
            var fill = active ? (Brush)OrangeButtonBrush : (hovered ? PillHover : PillFill);
            var border = active ? AccentPen : (hovered ? AccentPen : MakePen(PillStroke, 1));
            dc.DrawRoundedRectangle(fill, border, rect, 14, 14);
            var ink = active ? (Brush)DarkInk : TextPrimary;
            DrawIcon(dc, mode.Icon, rect.Left + 14, rect.Top + 12, 18, ink);
            DrawText(dc, mode.Label, rect.Left + 40, rect.Top + 11, 13, SemiBoldTypeface, ink, rect.Width - 48);
        }

        var dockStartX = GetQuickStartX();
        DrawRecentDock(dc, dockStartX, barTop);
        DrawPageDots(dc, width, barTop);
        DrawReturnDesktopIcon(dc);
        DrawBottomStatus(dc, width, barTop);
    }

    private List<(int Index, Rect Rect)> GetPageDotRects(double width, double barTop)
    {
        var result = new List<(int, Rect)>();
        if (State.IsDetail || State.PageCount <= 1) return result;
        const double hit = 18;
        const double gap = 4;
        var total = State.PageCount * hit + (State.PageCount - 1) * gap;
        var startX = Math.Max(8, (width - total) / 2);
        var y = barTop + 2;
        for (var i = 0; i < State.PageCount; i++)
        {
            result.Add((i, new Rect(startX + i * (hit + gap), y, hit, hit)));
        }
        return result;
    }

    private void DrawPageDots(DrawingContext dc, double width, double barTop)
    {
        foreach (var (index, rect) in GetPageDotRects(width, barTop))
        {
            var active = State.CurrentPage == index;
            var hovered = _hoverKey == $"page:{index}";
            var center = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
            var radius = active ? 4.0 : 3.0;
            var fill = active ? (Brush)TextPrimary : (hovered ? Accent : MakeBrush(112, 124, 136));
            dc.DrawEllipse(fill, null, center, radius, radius);
        }
    }

    private void DrawLayoutSection(DrawingContext dc, double startX, double barTop)
    {
        DrawText(dc, "壁纸", startX, barTop + BottomCaptionYOffset, 9.5, SemiBoldTypeface, TextSecondary, 160);
        var wallpaperRect = GetWallpaperRect(startX);
        var wallpaperHovered = _hoverKey == "wallpaper";
        dc.DrawRoundedRectangle(wallpaperHovered ? PillHover : PillFill, wallpaperHovered ? AccentPen : MakePen(PillStroke, 1), wallpaperRect, 14, 14);
        DrawText(dc, "壁纸", wallpaperRect.Left, wallpaperRect.Top + 11, 12.5, SemiBoldTypeface, TextPrimary, wallpaperRect.Width, TextAlignment.Center);
    }

    private void DrawRecentDock(DrawingContext dc, double startX, double barTop)
    {
        DrawText(dc, "工作台", startX, barTop + BottomCaptionYOffset, 9.5, SemiBoldTypeface, TextSecondary, 120);
        var catalog = GetAppCatalogRect(startX);
        var catalogHovered = _hoverKey == "catalog";
        dc.DrawRoundedRectangle(catalogHovered ? PillHover : PillFill, catalogHovered ? AccentPen : MakePen(PillStroke, 1), catalog, 13, 13);
        DrawIcon(dc, IconKind.Grid, catalog.Left + 12, catalog.Top + 12, 18, catalogHovered ? Accent : TextSecondary);
        foreach (var entry in GetRecentAppButtons(startX))
        {
            // Every workspace icon tile wobbles around its own center in edit
            // mode; the app catalog above stays upright.
            var wobbleAngle = _recentEditMode ? GetRecentWobbleAngleDegrees(entry.Item.Key) : 0.0;
            var rotate = _recentEditMode && Math.Abs(wobbleAngle) > 0.001;
            if (rotate)
            {
                var center = new Point(entry.Rect.Left + entry.Rect.Width / 2, entry.Rect.Top + entry.Rect.Height / 2);
                dc.PushTransform(new RotateTransform(wobbleAngle, center.X, center.Y));
            }
            var removeHovered = _recentEditMode && _hoverKey == $"removerecent:{entry.Item.Key}";
            var hovered = _hoverKey == $"recent:{entry.Item.Key}" || removeHovered;
            var active = entry.Item.IsActive;
            var fill = active ? MakeBrush(36, 47, 58) : hovered ? PillHover : PillFill;
            var border = active || hovered ? AccentPen : MakePen(PillStroke, 1);
            dc.DrawRoundedRectangle(fill, border, entry.Rect, 11, 11);
            if (entry.Item.IsClosing)
            {
                dc.PushOpacity(0.45);
            }
            const double workspaceIconSize = 30;
            var iconRect = new Rect(
                entry.Rect.Left + (entry.Rect.Width - workspaceIconSize) / 2,
                entry.Rect.Top + (entry.Rect.Height - workspaceIconSize) / 2,
                workspaceIconSize,
                workspaceIconSize);
            if (entry.Item.AppIcon is not null)
            {
                dc.DrawImage(entry.Item.AppIcon, iconRect);
            }
            else
            {
                DrawIcon(dc, entry.Item.Icon, iconRect.Left, iconRect.Top, workspaceIconSize, active ? Accent : new SolidColorBrush(entry.Item.Accent));
            }
            var badgeCount = Math.Max(entry.Item.NotificationCount, entry.Item.AudioAlertCount);
            if (!_recentEditMode && !entry.Item.IsClosing && badgeCount > 0)
            {
                var badgeCenter = new Point(entry.Rect.Right - 6, entry.Rect.Top + 6);
                var badgeText = badgeCount > 99 ? "99+" : badgeCount.ToString(CultureInfo.InvariantCulture);
                var badgeRadius = badgeText.Length > 2 ? 9.5 : badgeText.Length > 1 ? 8.5 : 7.5;
                // 红色实心圆不变；仅把外框和数字调整为淡灰色风格
                dc.DrawEllipse(MakeBrush(239, 68, 68), new Pen(MakeBrush(215, 220, 225), 1.4), badgeCenter, badgeRadius, badgeRadius);
                DrawText(dc, badgeText, badgeCenter.X - badgeRadius, badgeCenter.Y - 6.2, 9.0, SemiBoldTypeface, MakeBrush(225, 230, 235), badgeRadius * 2, TextAlignment.Center);
            }
            if (entry.Item.IsClosing)
            {
                dc.Pop();
                var spinCenter = new Point(entry.Rect.Right - 4, entry.Rect.Top + 4);
                dc.DrawEllipse(null, new Pen(Accent, 1.5), spinCenter, 5.2, 5.2);
            }
            else if (_recentEditMode)
            {
                // Delete affordance is revealed only in long-press edit mode.
                var badge = GetRecentRemoveVisualRect(entry.Rect);
                var badgeHovered = _hoverKey == $"removerecent:{entry.Item.Key}";
                var badgeFill = badgeHovered ? MakeBrush(248, 113, 113) : MakeBrush(13, 24, 34);
                var badgeBorder = badgeHovered ? Brushes.White : PillStroke;
                dc.DrawEllipse(badgeFill, new Pen(badgeBorder, 1), new Point(badge.Left + badge.Width / 2, badge.Top + badge.Height / 2), badge.Width / 2, badge.Height / 2);
                var bx = badge.Left + badge.Width / 2;
                var by = badge.Top + badge.Height / 2;
                var xPen = new Pen(badgeHovered ? Brushes.White : TextSecondary, 1.45) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(xPen, new Point(bx - 2.7, by - 2.7), new Point(bx + 2.7, by + 2.7));
                dc.DrawLine(xPen, new Point(bx + 2.7, by - 2.7), new Point(bx - 2.7, by + 2.7));
            }
            if (rotate)
            {
                dc.Pop();
            }
        }
    }

    private static Rect GetRecentRemoveVisualRect(Rect iconRect)
    {
        return new Rect(iconRect.Right - 11, iconRect.Top - 3, 14, 14);
    }

    private double GetRecentWobbleAngleDegrees(string key)
    {
        // Every button gets its own random initial phase on entering edit mode.
        // Buttons therefore start at different angles and swing in different
        // directions instead of moving as one synchronized row.
        if (!_recentWobbleOffsets.TryGetValue(key, out var offset))
        {
            offset = Random.Shared.NextDouble() * Math.PI * 2.0;
            _recentWobbleOffsets[key] = offset;
        }
        return Math.Sin(_recentWobblePhase + offset) * RecentWobbleAmplitudeDegrees;
    }

    private static Rect GetRecentRemoveHitRect(Rect iconRect)
    {
        // Ends just before the next 36px icon (next rect starts at +42 DIP).
        return new Rect(iconRect.Right - 13, iconRect.Top - 6, 18, 18);
    }

    private List<(RecentAppItem Item, Rect Rect)> GetRecentAppButtons(double startX)
    {
        var result = new List<(RecentAppItem, Rect)>();
        var y = ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset;
        var x = startX + 42 + 8;
        var items = (State.RecentApps ?? new List<RecentAppItem>()).Take(20).ToList();
        var gap = items.Count <= 16 ? 6 : items.Count <= 18 ? 4 : items.Count <= 19 ? 2 : 0;
        foreach (var item in items)
        {
            result.Add((item, new Rect(x, y, 42, 42)));
            x += 42 + gap;
        }
        return result;
    }

    private Rect GetAppCatalogRect(double startX)
    {
        return new Rect(startX, ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset, 42, 42);
    }

    private double GetRecentDockRight(double startX)
    {
        var recent = GetRecentAppButtons(startX);
        return recent.Count > 0 ? recent[^1].Rect.Right : GetAppCatalogRect(startX).Right;
    }

    private void DrawReturnDesktopIcon(DrawingContext dc)
    {
        var rect = GetReturnDesktopRect();
        var hovered = _hoverKey == "return";
        dc.DrawRoundedRectangle(hovered ? PillHover : PillFill, AccentPen, rect, 14, 14);
        DrawIcon(dc, IconKind.Home, rect.Left + (rect.Width - 20) / 2, rect.Top + (rect.Height - 20) / 2, 20, Accent);

        var settingsRect = GetBottomSettingsRect();
        var settingsHovered = _hoverKey == "settings";
        dc.DrawRoundedRectangle(settingsHovered ? PillHover : PillFill, settingsHovered ? AccentPen : MakePen(PillStroke, 1), settingsRect, 14, 14);
        DrawIcon(dc, IconKind.Gear, settingsRect.Left + (settingsRect.Width - 20) / 2, settingsRect.Top + (settingsRect.Height - 20) / 2, 20, settingsHovered ? Accent : TextSecondary);
    }

    private void DrawBottomStatus(DrawingContext dc, double width, double barTop)
    {
        var statusRect = GetStatusRect(width);
        if (statusRect.Width > 80)
        {
            var hovered = _hoverKey == "messages";
            DrawText(dc, "消息", statusRect.Left, barTop + BottomCaptionYOffset, 9.5, SemiBoldTypeface, TextSecondary, statusRect.Width);
            dc.DrawRoundedRectangle(hovered ? PillHover : PillFill, hovered ? AccentPen : MakePen(PillStroke, 1), statusRect, 14, 14);
            dc.DrawEllipse(State.UnreadMessages > 0 ? Accent : TextMuted, null, new Point(statusRect.Left + 18, statusRect.Top + 21), 4.5, 4.5);
            var messageText = State.MessageCount > 0
                ? (State.UnreadMessages > 0 ? Loc.F("{0} 条未读 · {1}", State.UnreadMessages, Loc.T(State.LatestMessage)) : Loc.T(State.LatestMessage))
                : "暂无消息";
            var text = string.IsNullOrWhiteSpace(State.BottomStatus) ? messageText : State.BottomStatus;
            DrawText(dc, text, statusRect.Left + 32, statusRect.Top + 11, 12, RegularTypeface, TextPrimary, statusRect.Width - 44);
        }
    }

    private void DrawCards(DrawingContext dc, double width, double height)
    {
        var columns = DeskGeometry.ColumnRects(width, height, State.ColumnSpans);
        var indices = State.VisibleCardIndices ?? Array.Empty<int>();
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            var cardIndex = indices[columnIndex];
            if (cardIndex < 0 || cardIndex >= State.Slots.Length)
            {
                continue;
            }
            var card = columns[columnIndex];
            var slot = State.Slots[cardIndex] ?? new DeskSlot();
            var accentBrush = new SolidColorBrush(slot.Accent);
            var hovered = _hoverKey is not null && (_hoverKey.StartsWith($"close:{cardIndex}") || _hoverKey.StartsWith($"cardapps:{cardIndex}") || _hoverKey.StartsWith($"add:{cardIndex}") || _hoverKey.StartsWith($"carddrag:{cardIndex}") || _hoverKey == $"card:{cardIndex}");
            dc.DrawRoundedRectangle(ShadowSoftBrush, null, new Rect(card.Left + 2, card.Top + 8, card.Width, card.Height), DeskGeometry.CardRadius + 4, DeskGeometry.CardRadius + 4);
            dc.DrawRoundedRectangle(ShadowBrush, null, new Rect(card.Left + 1, card.Top + 4, card.Width, card.Height), DeskGeometry.CardRadius + 2, DeskGeometry.CardRadius + 2);
            var borderPen = cardIndex == State.SelectedCardIndex && !_selectionAnimActive ? SelectionPen : (hovered ? AccentPen : CardStrokePen);
            dc.DrawRoundedRectangle(CardGradientBrush, borderPen, card, DeskGeometry.CardRadius, DeskGeometry.CardRadius);

            var showHeader = !slot.HasWindow || slot.Minimized || !slot.NativeChrome;
            if (showHeader)
            {
                DrawCardHeader(dc, card, slot, cardIndex, accentBrush);
                dc.DrawLine(DividerPen, new Point(card.Left + 12, card.Top + DeskGeometry.CardHeaderHeight), new Point(card.Right - 12, card.Top + DeskGeometry.CardHeaderHeight));
            }

            if (!slot.HasWindow || slot.Minimized)
            {
                DrawPlaceholder(dc, card, slot, accentBrush);
            }
        }
    }

    private void DrawCardHeader(DrawingContext dc, Rect card, DeskSlot slot, int index, Brush accentBrush)
    {
        var tile = new Rect(card.Left + 12, card.Top + 8, 26, 26);
        var draggingThis = _cardDrag is { Started: true } && _cardDrag.SourceIndex == index;
        var tileHovered = _hoverKey == $"carddrag:{index}" || draggingThis;
        dc.DrawRoundedRectangle(WorkTintBrush, tileHovered ? AccentPen : WorkTintBorderPen, tile, 8, 8);
        if (slot.AppIcon is not null)
        {
            dc.DrawImage(slot.AppIcon, new Rect(tile.Left + 4, tile.Top + 4, 18, 18));
        }
        else
        {
            DrawIcon(dc, slot.Icon, tile.Left + 6, tile.Top + 6, 14, accentBrush);
        }
        var maxTextWidth = Math.Max(10, card.Width - 46 - 96);
        DrawCardTitle(dc, slot.Title, card.Left + 46, card.Top + 5, maxTextWidth, index);
        DrawText(dc, slot.Category, card.Left + 46, card.Top + 22, 9.5, SemiBoldTypeface, accentBrush, maxTextWidth);

        // Action buttons must also be available when the app is only a stored
        // binding waiting for a window (failed/slow launch). Otherwise a stuck
        // "waiting" card cannot be switched, added to, or removed.
        if (slot.HasWindow || !string.IsNullOrWhiteSpace(slot.AppKey))
        {
            var closeCenter = new Point(card.Right - 20, card.Top + 20);
            var addCenter = new Point(card.Right - 52, card.Top + 20);
            var appsCenter = new Point(card.Right - 84, card.Top + 20);
            DrawHeaderControl(dc, closeCenter, WindowAction.Close, index, _hoverKey == $"close:{index}");
            DrawHeaderIconControl(dc, addCenter, IconKind.Add, _hoverKey == $"add:{index}");
            DrawHeaderIconControl(dc, appsCenter, IconKind.List, _hoverKey == $"cardapps:{index}");
        }
    }

    private void DrawHeaderIconControl(DrawingContext dc, Point center, IconKind icon, bool hovered)
    {
        if (hovered)
        {
            dc.DrawEllipse(PillHover, null, center, 11, 11);
        }
        DrawIcon(dc, icon, center.X - 6, center.Y - 6, 12, hovered ? Accent : TextSecondary);
    }

    private void DrawCardTitle(DrawingContext dc, string text, double x, double y, double maxWidth, int cardIndex)
    {
        text = Loc.T(text);
        var formatted = MakeText(text, 12.5, SemiBoldTypeface, TextPrimary);
        formatted.MaxTextWidth = 100000;
        formatted.MaxLineCount = 1;
        formatted.Trimming = TextTrimming.None;
        var textWidth = formatted.WidthIncludingTrailingWhitespace;
        if (textWidth <= maxWidth)
        {
            dc.DrawText(formatted, new Point(x, y));
            return;
        }
        dc.PushClip(new RectangleGeometry(new Rect(x, y - 2, maxWidth, 20)));
        if (_marqueeCardIndex == cardIndex && _marqueeTimer.IsEnabled)
        {
            var total = textWidth + 36;
            var shift = _marqueeOffset % total;
            dc.DrawText(formatted, new Point(x - shift, y));
            dc.DrawText(formatted, new Point(x - shift + total, y));
        }
        else
        {
            formatted.MaxTextWidth = maxWidth;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(formatted, new Point(x, y));
        }
        dc.Pop();
    }

    private void DrawHeaderControl(DrawingContext dc, Point center, WindowAction action, int index, bool hovered)
    {
        var circle = new Rect(center.X - 11, center.Y - 11, 22, 22);
        if (hovered)
        {
            dc.DrawEllipse(action == WindowAction.Close ? MakeBrush(248, 113, 113, 60) : PillHover, null, center, 11, 11);
        }
        var pen = hovered && action == WindowAction.Close ? MakePen(Red, 1.8) : SecondaryPen;
        if (action == WindowAction.Close)
        {
            dc.DrawLine(pen, new Point(center.X - 4, center.Y - 4), new Point(center.X + 4, center.Y + 4));
            dc.DrawLine(pen, new Point(center.X + 4, center.Y - 4), new Point(center.X - 4, center.Y + 4));
        }
        else
        {
            dc.DrawLine(pen, new Point(center.X - 5, center.Y), new Point(center.X + 5, center.Y));
        }
    }

    private void DrawPlaceholder(DrawingContext dc, Rect card, DeskSlot slot, Brush accentBrush)
    {
        var body = DeskGeometry.BodyRect(card, false);
        var centerX = body.Left + body.Width / 2;
        var centerY = body.Top + body.Height / 2;
        var iconTile = new Rect(centerX - 34, centerY - 76, 68, 68);
        dc.DrawRoundedRectangle(IconTileBrush, IconTilePen, iconTile, 22, 22);
        DrawIcon(dc, slot.Icon, iconTile.Left + 20, iconTile.Top + 20, 28, accentBrush);
        var title = slot.HasWindow ? "已最小化" : slot.Title;
        var subtitle = slot.HasWindow ? "点击卡片恢复窗口" : (string.IsNullOrWhiteSpace(slot.Subtitle) ? "等待窗口" : slot.Subtitle);
        DrawText(dc, title, body.Left, centerY + 4, 17, SemiBoldTypeface, TextPrimary, body.Width, TextAlignment.Center);
        DrawText(dc, subtitle, body.Left, centerY + 32, 11.5, RegularTypeface, TextSecondary, body.Width, TextAlignment.Center);
    }

    private void DrawGridGuides(DrawingContext dc, double width, double height)
    {
        var guideBrush = MakeBrush(255, 138, 61, 18);
        foreach (var track in DeskGeometry.GridTrackRects(width, height))
        {
            dc.DrawRoundedRectangle(guideBrush, null, track, 10, 10);
        }
    }

    private void DrawSplitters(DrawingContext dc, double width, double height)
    {
        if (State.IsDetail) return;
        var columns = DeskGeometry.ColumnRects(width, height, State.ColumnSpans);
        if (columns.Length < 2) return;
        for (var i = 0; i < columns.Length - 1; i++)
        {
            var gapLeft = columns[i].Right;
            var gapRight = columns[i + 1].Left;
            if (gapRight - gapLeft < 2) continue;
            var x = (gapLeft + gapRight) / 2;
            var y = columns[i].Top + columns[i].Height / 2;
            var active = _hoverKey == $"split:{i}" || (_drag is not null && _drag.Index == i);
            var bar = new Rect(x - 2.5, y - 32, 5, 64);
            var fill = active ? (Brush)Accent : MakeBrush(92, 105, 118);
            dc.DrawRoundedRectangle(fill, null, bar, 2.5, 2.5);
        }
    }

    private static void DrawBrandGlyph(DrawingContext dc, Rect badge)
    {
        var x = badge.Left + 9;
        var y = badge.Top + 9;
        dc.DrawRoundedRectangle(White, null, new Rect(x, y, 5, 22), 2, 2);
        dc.DrawRoundedRectangle(White, null, new Rect(x + 7.5, y, 5, 12), 2, 2);
        dc.DrawRoundedRectangle(White, null, new Rect(x + 15, y, 5, 22), 2, 2);
    }

    private List<(TopStatusItem Item, Rect Rect)> LayoutStatusItems(List<TopStatusItem> items, double startX, bool fromRight, double rightBound)
    {
        var result = new List<(TopStatusItem, Rect)>();
        if (items is null || items.Count == 0)
        {
            return result;
        }
        var widths = items.Select(item => MeasureStatusWidth(item)).ToArray();
        var total = widths.Sum() + 8 * (items.Count - 1);
        var x = fromRight ? rightBound - total : startX;
        for (var i = 0; i < items.Count; i++)
        {
            result.Add((items[i], new Rect(x, 13, widths[i], 44)));
            x += widths[i] + 8;
        }
        return result;
    }

    private double MeasureStatusWidth(TopStatusItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Value))
        {
            return 46;
        }
        var textWidth = MeasureWidth(item.Value, 13.5, SemiBoldTypeface);
        return 14 + 18 + 8 + textWidth + 14;
    }

    private Rect GetBottomSettingsRect()
    {
        return new Rect(72, ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset - 1, 44, 44);
    }

    private double GetQuickStartX()
    {
        return GetBottomRailStart() + GetModeButtonsTotalWidth() + 28;
    }

    private double GetModeButtonWidth(ScenarioMode mode)
    {
        var textWidth = MeasureWidth(Loc.T(mode.Label ?? ""), 13, SemiBoldTypeface);
        return Math.Max(ModeButtonWidth, 40 + textWidth + 14);
    }

    private double GetModeButtonsTotalWidth()
    {
        var total = 0.0;
        foreach (var mode in ScenarioModes.All)
        {
            total += GetModeButtonWidth(mode) + 8;
        }
        return Math.Max(0, total - 8);
    }

    private List<(ScenarioMode Mode, Rect Rect)> GetModeButtons()
    {
        var result = new List<(ScenarioMode, Rect)>();
        var y = ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset;
        var x = GetBottomRailStart();
        foreach (var mode in ScenarioModes.All)
        {
            var width = GetModeButtonWidth(mode);
            result.Add((mode, new Rect(x, y, width, BottomControlHeight)));
            x += width + 8;
        }
        return result;
    }

    private List<(string Id, string Label, Rect Rect)> GetLayoutButtons(double startX)
    {
        var result = new List<(string Id, string Label, Rect Rect)>();
        var y = ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset;
        var x = startX;
        foreach (var item in new[]
                 {
                     (Id: "three", Label: "三屏"),
                     (Id: "two", Label: "两屏"),
                     (Id: "one", Label: "单屏"),
                 })
        {
            var width = 12 + MeasureWidth(Loc.T(item.Label), 12.5, SemiBoldTypeface) + 12;
            result.Add((item.Id, item.Label, new Rect(x, y, width, BottomControlHeight)));
            x += width + 8;
        }
        return result;
    }

    private Rect GetReturnDesktopRect()
    {
        return new Rect(20, ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset - 1, 44, 44);
    }

    private static double GetBottomRailStart()
    {
        return 20 + 44 + 8 + 44 + 18;
    }

    private Rect GetWallpaperRect(double startX)
    {
        var y = ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset;
        var width = 12 + MeasureWidth(Loc.T("壁纸"), 12.5, SemiBoldTypeface) + 12;
        return new Rect(startX, y, width, BottomControlHeight);
    }

    private Rect GetDetailTopReturnRect()
    {
        var width = 9 + 15 + 6 + MeasureWidth(Loc.T("返回桌面"), 11.5, SemiBoldTypeface) + 10;
        return new Rect(CardToolbarStartX, 18, width, TopActionHeight);
    }

    private static Rect GetDetailBrandRect()
    {
        return new Rect(12, 6, 182, 46);
    }

    public List<Rect> GetDetailOverlayRects()
    {
        var result = new List<Rect>();
        if (!State.IsDetail)
        {
            return result;
        }
        result.Add(GetTrayButtonRect(ActualWidth));
        result.Add(GetDetailBrandRect());
        result.Add(new Rect(0, 0, ActualWidth, DeskGeometry.TopBarHeight));
        var pinned = GetPinnedTrayRects(ActualWidth);
        foreach (var entry in pinned)
        {
            result.Add(entry.Rect);
        }
        var rightBound = pinned.Count > 0 ? pinned[0].Rect.Left - 8 : GetTrayButtonRect(ActualWidth).Left - 10;
        foreach (var entry in LayoutStatusItems(State.RightItems, 0, true, rightBound))
        {
            result.Add(entry.Rect);
        }
        result.Add(GetReturnDesktopRect());
        result.Add(GetBottomSettingsRect());
        var dockStart = GetBottomRailStart();
        foreach (var entry in GetRecentAppButtons(dockStart))
        {
            result.Add(entry.Rect);
        }
        result.Add(GetAppCatalogRect(dockStart));
        var status = GetStatusRect(ActualWidth);
        if (status.Width > 80)
        {
            result.Add(status);
        }
        return result;
    }

    private CardToolbarLayout GetCardToolbarLayout()
    {
        var chips = new List<(int Index, Rect Rect)>();
        var x = 20.0;
        var actions = new List<TopActionLayout>();
        var dividerX = 0.0;
        if (State.PageCount > 1)
        {
            dividerX = x + 6;
            x = dividerX + 10;
            var label = $"{State.CurrentPage + 1}/{State.PageCount}";
            var width = 9 + 15 + 6 + MeasureWidth(label, 11.5, SemiBoldTypeface) + 10;
            actions.Add(new TopActionLayout("top:page", label, IconKind.Switch, new Rect(x, 18, width, TopActionHeight), true));
            x += width + 6;
        }
        var endX = actions.Count > 0 ? x - 6 : 20.0;
        return new CardToolbarLayout(chips, actions, dividerX, endX);
    }

    private Rect GetTrayButtonRect(double width)
    {
        return new Rect(width - 20 - 50, 17, 50, 36);
    }

    private List<(TopTrayItem Item, Rect Rect)> GetPinnedTrayRects(double width)
    {
        var result = new List<(TopTrayItem, Rect)>();
        var items = State.PinnedTrayItems ?? new List<TopTrayItem>();
        var count = Math.Min(items.Count, 4);
        if (count == 0)
        {
            return result;
        }
        var tray = GetTrayButtonRect(width);
        var total = count * PinnedTrayIconSize + (count - 1) * 6;
        var x = tray.Left - 10 - total;
        for (var i = 0; i < count; i++)
        {
            result.Add((items[i], new Rect(x, 18, PinnedTrayIconSize, PinnedTrayIconSize)));
            x += PinnedTrayIconSize + 6;
        }
        return result;
    }

    private Rect GetStatusRect(double width)
    {
        var startX = State.IsDetail ? GetBottomRailStart() : GetQuickStartX();
        var contentRight = GetRecentDockRight(startX);
        var available = width - 20 - contentRight - 20;
        if (available < 160)
        {
            return Rect.Empty;
        }
        var statusWidth = Math.Min(StatusPillWidth, available);
        return new Rect(width - 20 - statusWidth, ActualHeight - DeskGeometry.BottomBarHeight + BottomControlYOffset, statusWidth, BottomControlHeight);
    }

    private string? HitKey(Point point)
    {
        foreach (var hit in _topHits)
        {
            if (hit.Rect.Contains(point)) return hit.Key;
        }
        if (GetTrayButtonRect(ActualWidth).Contains(point))
        {
            return "tray";
        }
        foreach (var entry in GetPinnedTrayRects(ActualWidth))
        {
            if (entry.Rect.Contains(point)) return $"pinnedtray:{entry.Item.Id}";
        }

        if (State.IsDetail)
        {
            if (GetReturnDesktopRect().Contains(point)) return "return";
            if (GetBottomSettingsRect().Contains(point)) return "settings";
            var detailStatus = GetStatusRect(ActualWidth);
            if (detailStatus.Width > 80 && detailStatus.Contains(point)) return "messages";
            var detailDockStart = GetBottomRailStart();
            if (GetAppCatalogRect(detailDockStart).Contains(point)) return "catalog";
            foreach (var entry in GetRecentAppButtons(detailDockStart))
            {
                if (_recentEditMode && !entry.Item.IsClosing && GetRecentRemoveHitRect(entry.Rect).Contains(point)) return $"removerecent:{entry.Item.Key}";
                if (entry.Rect.Contains(point)) return $"recent:{entry.Item.Key}";
            }
            if (point.Y <= DeskGeometry.TopBarHeight) return "topreturn";
            return null;
        }

        if (State.PetEnabled && State.PetPlacement is { Visible: true } petPlacement
            && petPlacement.Rect.Contains(point)
            && point.Y >= petPlacement.Rect.Top + petPlacement.Rect.Height * 0.35)
        {
            return "pet:poke";
        }
        var toolbar = GetCardToolbarLayout();
        foreach (var chip in toolbar.Chips)
        {
            if (chip.Rect.Contains(point)) return $"selectcard:{chip.Index}";
        }
        foreach (var action in toolbar.Actions)
        {
            if (action.Rect.Contains(point) && action.Enabled) return action.Key;
        }
        foreach (var entry in GetModeButtons())
        {
            if (entry.Rect.Contains(point)) return $"mode:{entry.Mode.Id}";
        }
        var layoutStart = GetQuickStartX();
        if (GetAppCatalogRect(layoutStart).Contains(point)) return "catalog";
        foreach (var entry in GetRecentAppButtons(layoutStart))
        {
            if (_recentEditMode && !entry.Item.IsClosing && GetRecentRemoveHitRect(entry.Rect).Contains(point)) return $"removerecent:{entry.Item.Key}";
            if (entry.Rect.Contains(point)) return $"recent:{entry.Item.Key}";
        }
        foreach (var entry in GetPageDotRects(ActualWidth, ActualHeight - DeskGeometry.BottomBarHeight))
        {
            if (entry.Rect.Contains(point)) return $"page:{entry.Index}";
        }
        if (GetReturnDesktopRect().Contains(point)) return "return";
        if (GetBottomSettingsRect().Contains(point)) return "settings";
        var bottomStatus = GetStatusRect(ActualWidth);
        if (bottomStatus.Width > 80 && bottomStatus.Contains(point)) return "messages";

        var columns = DeskGeometry.ColumnRects(ActualWidth, ActualHeight, State.ColumnSpans);
        for (var i = 0; i < columns.Length - 1; i++)
        {
            var gap = new Rect(columns[i].Right, columns[i].Top, columns[i + 1].Left - columns[i].Right, columns[i].Height);
            if (gap.Contains(point)) return $"split:{i}";
        }
        var indices = State.VisibleCardIndices ?? Array.Empty<int>();
        for (var columnIndex = 0; columnIndex < columns.Length && columnIndex < indices.Length; columnIndex++)
        {
            var cardIndex = indices[columnIndex];
            if (cardIndex < 0 || cardIndex >= State.Slots.Length)
            {
                continue;
            }
            var card = columns[columnIndex];
            if (!card.Contains(point)) continue;
            var slot = State.Slots[cardIndex];
            if (slot.HasWindow || !string.IsNullOrWhiteSpace(slot.AppKey))
            {
                var add = new Rect(card.Right - 64, card.Top + 8, 24, 24);
                var cardApps = new Rect(card.Right - 96, card.Top + 8, 24, 24);
                if (add.Contains(point)) return $"add:{cardIndex}";
                if (cardApps.Contains(point)) return $"cardapps:{cardIndex}";
                var close = new Rect(card.Right - 32, card.Top + 8, 24, 24);
                if (close.Contains(point)) return $"close:{cardIndex}";
            }
            var showHeader = !slot.HasWindow || slot.Minimized || !slot.NativeChrome;
            var icon = new Rect(card.Left + 12, card.Top + 8, 26, 26);
            if (showHeader && icon.Contains(point) && !string.IsNullOrWhiteSpace(slot.AppKey)
                && !string.Equals(slot.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase))
            {
                return $"carddrag:{cardIndex}";
            }
            return $"card:{cardIndex}";
        }
        return null;
    }

    private void BeginRecentPress(string hitKey, Point point, bool synthetic = false)
    {
        if (_recentEditMode || _recentPressKey is not null) return;
        _recentPressKey = hitKey;
        _recentPressPoint = point;
        _recentPressSynthetic = synthetic;
        _tooltipMouse = point;
        _recentPressClock.Restart();
        _recentPressTimer.Start();
        HideTooltip();
    }

    private void CancelRecentPress(bool releaseCapture)
    {
        _recentPressTimer.Stop();
        _recentPressClock.Reset();
        _recentPressKey = null;
        _recentPressSynthetic = false;
        if (releaseCapture && IsMouseCaptured && _drag is null)
        {
            ReleaseMouseCapture();
        }
    }

    private void RecentPressTick()
    {
        if (_recentPressKey is null || _recentEditMode)
        {
            _recentPressTimer.Stop();
            return;
        }
        if (_recentPressClock.Elapsed < TimeSpan.FromSeconds(RecentLongPressSeconds))
        {
            return;
        }
        // Releasing or drifting away before the threshold cancels; a stationary
        // press that is still on the same recent button enters delete edit mode.
        if (HitKey(_recentPressPoint) != _recentPressKey)
        {
            CancelRecentPress(true);
            return;
        }
        _recentPressTimer.Stop();
        _recentEditMode = true;
        _recentWobblePhase = 0;
        _recentWobbleOffsets.Clear();
        foreach (var item in State.RecentApps ?? new List<RecentAppItem>())
        {
            _recentWobbleOffsets[item.Key] = Random.Shared.NextDouble() * Math.PI * 2.0;
        }
        _hoverKey = null;
        HideTooltip();
        _recentWobbleTimer.Start();
        AppLog.Write($"RecentEdit: enter trigger={_recentPressKey} buttons={State.RecentApps?.Count ?? 0} holdMs={_recentPressClock.ElapsedMilliseconds}");
        InvalidateVisual();
    }

    public void ExitRecentEditMode()
    {
        if (!_recentEditMode) return;
        _recentPressTimer.Stop();
        _recentWobbleTimer.Stop();
        _recentPressClock.Reset();
        _recentPressKey = null;
        _recentPressSynthetic = false;
        _recentEditMode = false;
        _recentWobblePhase = 0;
        _recentWobbleOffsets.Clear();
        _hoverKey = null;
        HideTooltip();
        if (IsMouseCaptured && _drag is null) ReleaseMouseCapture();
        AppLog.Write($"RecentEdit: exit buttons={State.RecentApps?.Count ?? 0}");
        InvalidateVisual();
    }

    /// <summary>Local verification hook: exercises the same press timer as pointer input.</summary>
    public bool BeginRecentPressForVerification(string appKey)
    {
        if (_recentEditMode || _recentPressKey is not null) return false;
        var dockStart = State.IsDetail ? GetBottomRailStart() : GetQuickStartX();
        var entry = GetRecentAppButtons(dockStart)
            .FirstOrDefault(item => string.Equals(item.Item.Key, appKey, StringComparison.OrdinalIgnoreCase));
        if (entry.Item is null || entry.Item.IsClosing) return false;
        BeginRecentPress($"recent:{entry.Item.Key}", new Point(entry.Rect.Left + entry.Rect.Width / 2, entry.Rect.Top + entry.Rect.Height / 2), synthetic: true);
        return true;
    }

    public void CancelRecentPressForVerification()
    {
        if (!_recentEditMode) CancelRecentPress(true);
    }

    public void SetOverlayInputBlocked(bool blocked)
    {
        _overlayInputBlocked = blocked;
        if (blocked)
        {
            HideTooltip();
            _hoverKey = null;
            Cursor = Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_overlayInputBlocked) return;
        var point = e.GetPosition(this);
        _tooltipMouse = point;
        if (_recentPressKey is not null && !_recentPressSynthetic && !_recentEditMode
            && (point - _recentPressPoint).Length > 8.0)
        {
            CancelRecentPress(true);
        }
        if (_cardDrag is not null)
        {
            UpdateCardDrag(point);
            return;
        }
        if (_drag is not null)
        {
            DragTo(point);
            return;
        }
        var key = HitKey(point);
        if (key != _hoverKey)
        {
            _hoverKey = key;
            UpdateTooltip(key);
            UpdateMarquee(key);
            Cursor = key?.StartsWith("split:", StringComparison.Ordinal) == true
                ? Cursors.SizeWE
                : key?.StartsWith("carddrag:", StringComparison.Ordinal) == true
                    ? Cursors.SizeAll
                    : key is not null ? Cursors.Hand : Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        HideTooltip();
        UpdateMarquee(null);
        if (_drag is null && _hoverKey is not null)
        {
            _hoverKey = null;
            Cursor = Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_overlayInputBlocked)
        {
            e.Handled = true;
            return;
        }
        if (!e.Handled && State.PageCount > 1 && State.ViewMode != "detail")
        {
            PageRequested?.Invoke(e.Delta > 0 ? -1 : 1);
            e.Handled = true;
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_overlayInputBlocked)
        {
            e.Handled = true;
            return;
        }
        HideTooltip();
        var point = e.GetPosition(this);
        var key = HitKey(point);
        if (_recentEditMode && key is null)
        {
            ExitRecentEditMode();
            e.Handled = true;
            return;
        }
        if (_recentEditMode && key is not null && !key.StartsWith("removerecent:", StringComparison.Ordinal))
        {
            ExitRecentEditMode();
            // Clicking another recent icon only leaves edit mode; it must not
            // accidentally switch the workspace app. Other controls stay usable.
            if (key.StartsWith("recent:", StringComparison.Ordinal))
            {
                e.Handled = true;
                return;
            }
        }
        if (key is null)
        {
            return;
        }
        if (key.StartsWith("split:", StringComparison.Ordinal))
        {
            var index = int.Parse(key.Substring("split:".Length), CultureInfo.InvariantCulture);
            var spans = (State.ColumnSpans ?? Array.Empty<int>()).ToArray();
            var prefixBefore = 0;
            for (var i = 0; i < index && i < spans.Length; i++)
            {
                prefixBefore += spans[i];
            }
            _drag = new SplitterDrag
            {
                Index = index,
                PrefixBefore = prefixBefore,
                OriginalSpans = spans,
            };
            _hoverKey = key;
            CaptureMouse();
            Cursor = Cursors.SizeWE;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (key.StartsWith("carddrag:", StringComparison.Ordinal))
        {
            var dragIndex = int.Parse(key.Substring("carddrag:".Length), CultureInfo.InvariantCulture);
            if (BeginCardDrag(dragIndex, point))
            {
                e.Handled = true;
                return;
            }
        }
        if (key.StartsWith("recent:", StringComparison.Ordinal))
        {
            var recentKey = key.Substring("recent:".Length);
            var recent = State.RecentApps?.FirstOrDefault(item => string.Equals(item.Key, recentKey, StringComparison.OrdinalIgnoreCase));
            if (recent is null || recent.IsClosing) { e.Handled = true; return; }
            BeginRecentPress(key, point);
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (key == "settings") SettingsRequested?.Invoke();
        else if (key == "tray") TrayMenuRequested?.Invoke();
        else if (key.StartsWith("pinnedtray:", StringComparison.Ordinal)) PinnedTrayRequested?.Invoke(key.Substring("pinnedtray:".Length));
        else if (key.StartsWith("selectcard:", StringComparison.Ordinal)) SelectCardRequested?.Invoke(int.Parse(key.Substring("selectcard:".Length), CultureInfo.InvariantCulture));
        else if (key == "top:page") PageRequested?.Invoke(1);
        else if (key.StartsWith("page:", StringComparison.Ordinal)) PageSelectedRequested?.Invoke(int.Parse(key.Substring("page:".Length), CultureInfo.InvariantCulture));
        else if (key == "topreturn") ReturnDesktopRequested?.Invoke();
        else if (key.StartsWith("cardapps:", StringComparison.Ordinal)) CardAppsRequested?.Invoke(int.Parse(key.Substring("cardapps:".Length), CultureInfo.InvariantCulture));
        else if (key.StartsWith("add:", StringComparison.Ordinal)) CardAddRequested?.Invoke(int.Parse(key.Substring("add:".Length), CultureInfo.InvariantCulture));
        else if (key == "return") ReturnDesktopRequested?.Invoke();
        else if (key == "wallpaper") WallpaperRequested?.Invoke();
        else if (key == "messages") MessagesRequested?.Invoke();
        else if (key.StartsWith("removerecent:", StringComparison.Ordinal)) RecentAppDeleteRequested?.Invoke(key.Substring("removerecent:".Length));
        else if (key == "catalog")
        {
            AppLog.Write("DeskView: catalog click");
            AppCatalogRequested?.Invoke();
        }
        else if (key == "pet:poke") PetPokeRequested?.Invoke();
        else if (key.StartsWith("layout:", StringComparison.Ordinal)) LayoutRequested?.Invoke(key.Substring("layout:".Length));
        else if (key == "reset") ResetRatiosRequested?.Invoke();
        else if (key.StartsWith("mode:", StringComparison.Ordinal)) ModeRequested?.Invoke(key.Substring("mode:".Length));
        else if (key.StartsWith("quick:", StringComparison.Ordinal)) QuickActionRequested?.Invoke(int.Parse(key.Substring("quick:".Length), CultureInfo.InvariantCulture));
        else if (key.StartsWith("close:", StringComparison.Ordinal)) WindowControlRequested?.Invoke(int.Parse(key.Substring("close:".Length), CultureInfo.InvariantCulture), WindowAction.Close);
        else if (key.StartsWith("card:", StringComparison.Ordinal)) CardActivateRequested?.Invoke(int.Parse(key.Substring("card:".Length), CultureInfo.InvariantCulture));
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_overlayInputBlocked)
        {
            e.Handled = true;
            return;
        }
        if (_cardDrag is not null)
        {
            var cardDrag = _cardDrag;
            _cardDrag = null;
            ReleaseMouseCapture();
            var point = e.GetPosition(this);
            if (!cardDrag.Started)
            {
                CardActivateRequested?.Invoke(cardDrag.SourceIndex);
            }
            else
            {
                var target = FindCardAt(point);
                if (target == cardDrag.SourceIndex) target = -1;
                if (target >= 0)
                {
                    CardAppMoveRequested?.Invoke(cardDrag.SourceIndex, target);
                }
                AppLog.Write($"CardDrag: end key={cardDrag.AppKey} from={cardDrag.SourceIndex} to={target} dropped={target >= 0}");
            }
            _hoverKey = HitKey(point);
            _tooltipMouse = point;
            Cursor = _hoverKey?.StartsWith("split:", StringComparison.Ordinal) == true
                ? Cursors.SizeWE
                : _hoverKey?.StartsWith("carddrag:", StringComparison.Ordinal) == true
                    ? Cursors.SizeAll
                    : _hoverKey is not null ? Cursors.Hand : Cursors.Arrow;
            UpdateTooltip(_hoverKey);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_recentPressKey is not null)
        {
            var pressedKey = _recentPressKey;
            var wasEdit = _recentEditMode;
            var point = e.GetPosition(this);
            var releasedKey = HitKey(point);
            CancelRecentPress(true);
            if (!wasEdit && string.Equals(releasedKey, pressedKey, StringComparison.Ordinal))
            {
                RecentAppRequested?.Invoke(pressedKey.Substring("recent:".Length));
            }
            _hoverKey = HitKey(point);
            Cursor = _hoverKey?.StartsWith("split:", StringComparison.Ordinal) == true
                ? Cursors.SizeWE
                : _hoverKey is not null ? Cursors.Hand : Cursors.Arrow;
            _tooltipMouse = point;
            UpdateTooltip(_hoverKey);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_drag is null)
        {
            return;
        }
        _drag = null;
        ReleaseMouseCapture();
        LayoutSettled?.Invoke();
        _hoverKey = HitKey(e.GetPosition(this));
        Cursor = _hoverKey?.StartsWith("split:", StringComparison.Ordinal) == true ? Cursors.SizeWE : Cursors.Arrow;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (_overlayInputBlocked)
        {
            e.Handled = true;
            return;
        }
        var point = e.GetPosition(this);
        var key = HitKey(point);
        if (key is null || !key.StartsWith("recent:", StringComparison.Ordinal))
        {
            return;
        }
        var recentKey = key.Substring("recent:".Length);
        var recent = State.RecentApps?.FirstOrDefault(item =>
            string.Equals(item.Key, recentKey, StringComparison.OrdinalIgnoreCase));
        if (recent is null || recent.IsClosing)
        {
            e.Handled = true;
            return;
        }
        if (_recentPressKey is not null)
        {
            CancelRecentPress(true);
        }
        if (_recentEditMode)
        {
            ExitRecentEditMode();
        }
        HideTooltip();
        AppLog.Write($"DeskView: recent new-instance click key={recentKey}");
        RecentAppNewInstanceRequested?.Invoke(recentKey);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_recentPressKey is not null)
        {
            if (_recentEditMode)
            {
                _recentPressTimer.Stop();
                _recentPressClock.Reset();
                _recentPressKey = null;
            }
            else
            {
                CancelRecentPress(false);
            }
        }
        if (_drag is not null)
        {
            _drag = null;
            LayoutSettled?.Invoke();
            InvalidateVisual();
        }
        if (_cardDrag is not null)
        {
            _cardDrag = null;
            InvalidateVisual();
        }
    }

    private void DragTo(Point point)
    {
        if (_drag is null || State.ColumnSpans is null || _drag.Index < 0 || _drag.Index >= State.ColumnSpans.Length - 1)
        {
            return;
        }
        if (_drag.OriginalSpans.Length != State.ColumnSpans.Length)
        {
            return;
        }
        var metrics = DeskGeometry.GetGridMetrics(ActualWidth, ActualHeight);
        var prefix = (int)Math.Round((point.X - metrics.Area.Left + DeskGeometry.Gap / 2) / metrics.Step);
        var pair = _drag.OriginalSpans[_drag.Index] + _drag.OriginalSpans[_drag.Index + 1];
        prefix = Math.Clamp(
            prefix,
            _drag.PrefixBefore + DeskGeometry.MinCardSpan,
            _drag.PrefixBefore + pair - DeskGeometry.MinCardSpan);
        var nextFirst = prefix - _drag.PrefixBefore;
        var nextSecond = pair - nextFirst;
        if (State.ColumnSpans[_drag.Index] == nextFirst && State.ColumnSpans[_drag.Index + 1] == nextSecond)
        {
            return;
        }
        State.ColumnSpans[_drag.Index] = nextFirst;
        State.ColumnSpans[_drag.Index + 1] = nextSecond;
        LayoutChanged?.Invoke();
        InvalidateVisual();
    }

    private bool BeginCardDrag(int cardIndex, Point point)
    {
        if (cardIndex < 0 || cardIndex >= State.Slots.Length) return false;
        var slot = State.Slots[cardIndex];
        if (slot is null || string.IsNullOrWhiteSpace(slot.AppKey)
            || string.Equals(slot.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        var showHeader = !slot.HasWindow || slot.Minimized || !slot.NativeChrome;
        if (!showHeader) return false;
        _cardDrag = new CardDrag
        {
            SourceIndex = cardIndex,
            AppKey = slot.AppKey,
            StartPoint = point,
            CurrentPoint = point,
        };
        _hoverKey = null;
        HideTooltip();
        CaptureMouse();
        Cursor = Cursors.SizeAll;
        InvalidateVisual();
        return true;
    }

    private void UpdateCardDrag(Point point)
    {
        if (_cardDrag is null) return;
        _cardDrag.CurrentPoint = point;
        if (!_cardDrag.Started)
        {
            if ((point - _cardDrag.StartPoint).Length < 8.0) return;
            _cardDrag.Started = true;
            _hoverKey = null;
            HideTooltip();
            Cursor = Cursors.SizeAll;
            AppLog.Write($"CardDrag: begin key={_cardDrag.AppKey} from={_cardDrag.SourceIndex}");
        }
        var target = FindCardAt(point);
        if (target == _cardDrag.SourceIndex) target = -1;
        _cardDrag.TargetIndex = target;
        Cursor = Cursors.SizeAll;
        InvalidateVisual();
    }

    private int FindCardAt(Point point)
    {
        var columns = DeskGeometry.ColumnRects(ActualWidth, ActualHeight, State.ColumnSpans);
        var indices = State.VisibleCardIndices ?? Array.Empty<int>();
        for (var i = 0; i < columns.Length && i < indices.Length; i++)
        {
            if (columns[i].Contains(point)) return indices[i];
        }
        return -1;
    }

    private void DrawCardDrag(DrawingContext dc)
    {
        var drag = _cardDrag;
        if (drag is null || !drag.Started) return;
        var columns = DeskGeometry.ColumnRects(ActualWidth, ActualHeight, State.ColumnSpans);
        var indices = State.VisibleCardIndices ?? Array.Empty<int>();
        var targetColumn = Array.IndexOf(indices, drag.TargetIndex);
        if (targetColumn >= 0 && targetColumn < columns.Length)
        {
            var targetSlot = drag.TargetIndex >= 0 && drag.TargetIndex < State.Slots.Length
                ? State.Slots[drag.TargetIndex]
                : null;
            var allowed = targetSlot is not null && targetSlot.BoundCount < CardPlacementPlanner.AppsPerCard;
            var highlight = allowed ? Accent : MakeBrush(248, 113, 113);
            var fill = allowed ? MakeBrush(24, 255, 138, 61) : MakeBrush(22, 248, 113, 113);
            dc.DrawRoundedRectangle(fill, new Pen(highlight, 2.6), columns[targetColumn], DeskGeometry.CardRadius, DeskGeometry.CardRadius);
        }
        if (drag.SourceIndex < 0 || drag.SourceIndex >= State.Slots.Length) return;
        var sourceSlot = State.Slots[drag.SourceIndex];
        var title = string.IsNullOrWhiteSpace(sourceSlot?.Title) ? "应用" : sourceSlot!.Title;
        var label = drag.TargetIndex >= 0 && drag.TargetIndex != drag.SourceIndex
            ? Loc.F("移动到卡片 {0}：{1}", drag.TargetIndex + 1, title)
            : Loc.F("拖动应用：{0}", title);
        var width = Math.Clamp(MeasureWidth(label, 12, SemiBoldTypeface) + 56, 120, 270);
        var x = Math.Clamp(drag.CurrentPoint.X + 16, 8, Math.Max(8, ActualWidth - width - 8));
        var y = Math.Clamp(drag.CurrentPoint.Y + 18, 8, Math.Max(8, ActualHeight - 56));
        var pill = new Rect(x, y, width, 44);
        dc.DrawRoundedRectangle(PillFill, AccentPen, pill, 13, 13);
        if (sourceSlot?.AppIcon is not null)
        {
            dc.DrawImage(sourceSlot.AppIcon, new Rect(pill.Left + 8, pill.Top + 10, 24, 24));
        }
        else
        {
            DrawIcon(dc, sourceSlot?.Icon ?? IconKind.App, pill.Left + 8, pill.Top + 10, 24, Accent);
        }
        DrawText(dc, label, pill.Left + 42, pill.Top + 12, 12, SemiBoldTypeface, TextPrimary, width - 52);
    }

    private void DrawText(DrawingContext dc, string text, double x, double y, double fontSize, Typeface typeface, Brush brush, double maxWidth = double.PositiveInfinity, TextAlignment alignment = TextAlignment.Left)
    {
        text = Loc.T(text);
        var formatted = MakeText(text, fontSize, typeface, brush, maxWidth, alignment);
        dc.DrawText(formatted, new Point(x, y));
    }

    private FormattedText MakeText(string text, double fontSize, Typeface typeface, Brush brush, double maxWidth = double.PositiveInfinity, TextAlignment alignment = TextAlignment.Left)
    {
        var formatted = new FormattedText(
            text ?? "",
            CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            Trimming = TextTrimming.CharacterEllipsis,
        };
        if (!double.IsInfinity(maxWidth))
        {
            formatted.MaxTextWidth = Math.Max(1, maxWidth);
            formatted.TextAlignment = alignment;
        }
        return formatted;
    }

    private double MeasureWidth(string text, double fontSize, Typeface typeface)
    {
        return MakeText(text, fontSize, typeface, TextPrimary).WidthIncludingTrailingWhitespace;
    }

    private static void DrawIcon(DrawingContext dc, IconKind kind, double x, double y, double size, Brush brush)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        var scale = size / 24.0;
        dc.PushTransform(new ScaleTransform(scale, scale));
        var pen = new Pen(brush, 2.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        switch (kind)
        {
            case IconKind.Chat:
                dc.DrawRoundedRectangle(null, pen, new Rect(3, 4, 18, 13), 4, 4);
                dc.DrawGeometry(null, pen, Geometry.Parse("M7,17 L5.5,21 L11,17"));
                dc.DrawEllipse(brush, null, new Point(8, 10.5), 1.15, 1.15);
                dc.DrawEllipse(brush, null, new Point(12, 10.5), 1.15, 1.15);
                dc.DrawEllipse(brush, null, new Point(16, 10.5), 1.15, 1.15);
                break;
            case IconKind.Globe:
                dc.DrawEllipse(null, pen, new Point(12, 12), 8, 8);
                dc.DrawLine(pen, new Point(4, 12), new Point(20, 12));
                dc.DrawEllipse(null, pen, new Point(12, 12), 3.4, 8);
                break;
            case IconKind.Shield:
                dc.DrawGeometry(null, pen, ShieldGeometry);
                dc.DrawGeometry(null, pen, ShieldCheckGeometry);
                break;
            case IconKind.Folder:
                dc.DrawGeometry(null, pen, FolderGeometry);
                dc.DrawGeometry(null, pen, FolderLineGeometry);
                break;
            case IconKind.Terminal:
                dc.DrawRoundedRectangle(null, pen, new Rect(3, 4, 18, 16), 3, 3);
                dc.DrawGeometry(null, pen, TerminalChevronGeometry);
                dc.DrawGeometry(null, pen, TerminalLineGeometry);
                break;
            case IconKind.Calculator:
                dc.DrawRoundedRectangle(null, pen, new Rect(5, 3, 14, 18), 3, 3);
                dc.DrawLine(pen, new Point(8, 8), new Point(16, 8));
                for (var row = 0; row < 3; row++)
                {
                    for (var col = 0; col < 3; col++)
                    {
                        dc.DrawEllipse(brush, null, new Point(8.5 + col * 3.5, 12 + row * 3), 0.85, 0.85);
                    }
                }
                break;
            case IconKind.Gear:
            case IconKind.Settings:
                DrawGear(dc, pen, brush);
                break;
            case IconKind.Battery:
                dc.DrawRoundedRectangle(null, pen, new Rect(3, 7, 15, 10), 2.5, 2.5);
                dc.DrawRoundedRectangle(brush, null, new Rect(19, 10, 2.5, 4), 1, 1);
                dc.DrawRoundedRectangle(brush, null, new Rect(6, 9.5, 3, 5), 1, 1);
                dc.DrawRoundedRectangle(brush, null, new Rect(10, 9.5, 3, 5), 1, 1);
                dc.DrawRoundedRectangle(brush, null, new Rect(14, 9.5, 2, 5), 1, 1);
                break;
            case IconKind.Cpu:
                dc.DrawRoundedRectangle(null, pen, new Rect(7, 7, 10, 10), 2, 2);
                dc.DrawRoundedRectangle(null, pen, new Rect(10, 10, 4, 4), 1, 1);
                foreach (var offset in new[] { 9.5, 12.0, 14.5 })
                {
                    dc.DrawLine(pen, new Point(offset, 3.5), new Point(offset, 7));
                    dc.DrawLine(pen, new Point(offset, 17), new Point(offset, 20.5));
                    dc.DrawLine(pen, new Point(3.5, offset), new Point(7, offset));
                    dc.DrawLine(pen, new Point(17, offset), new Point(20.5, offset));
                }
                break;
            case IconKind.Memory:
                dc.DrawRoundedRectangle(null, pen, new Rect(3, 7, 18, 10), 2.5, 2.5);
                for (var i = 0; i < 4; i++)
                {
                    dc.DrawRoundedRectangle(brush, null, new Rect(6 + i * 3.3, 10, 2, 4), 0.8, 0.8);
                }
                break;
            case IconKind.Network:
                dc.DrawGeometry(null, pen, Wifi1);
                dc.DrawGeometry(null, pen, Wifi2);
                dc.DrawGeometry(null, pen, Wifi3);
                dc.DrawEllipse(brush, null, new Point(12, 20), 1.25, 1.25);
                break;
            case IconKind.Clock:
                dc.DrawEllipse(null, pen, new Point(12, 12), 8, 8);
                dc.DrawGeometry(null, pen, ClockHands);
                break;
            case IconKind.Tokens:
                dc.DrawEllipse(null, pen, new Point(12, 6.5), 8, 3);
                dc.DrawLine(pen, new Point(4, 6.5), new Point(4, 17));
                dc.DrawLine(pen, new Point(20, 6.5), new Point(20, 17));
                dc.DrawGeometry(null, pen, Geometry.Parse("M4,11.5 C6,13 18,13 20,11.5"));
                dc.DrawGeometry(null, pen, Geometry.Parse("M4,17 C6,20 18,20 20,17"));
                break;
            case IconKind.Agent:
                dc.DrawRoundedRectangle(null, pen, new Rect(4, 7, 16, 12), 4, 4);
                dc.DrawLine(pen, new Point(12, 3), new Point(12, 7));
                dc.DrawEllipse(brush, null, new Point(12, 3), 1.25, 1.25);
                dc.DrawEllipse(brush, null, new Point(9, 12.5), 1.4, 1.4);
                dc.DrawEllipse(brush, null, new Point(15, 12.5), 1.4, 1.4);
                dc.DrawLine(pen, new Point(9, 16), new Point(15, 16));
                break;
            case IconKind.DesktopPet:
                dc.DrawEllipse(brush, null, new Point(12, 12), 7.0, 7.0);
                dc.DrawGeometry(null, pen, Geometry.Parse("M7.5,13.5 C4.5,11 4,7.5 6.5,7.5 C8,7.5 9,9 9.5,10.5 M16.5,13.5 C19.5,11 20,7.5 17.5,7.5 C16,7.5 15,9 14.5,10.5"));
                dc.DrawEllipse(DarkInk, null, new Point(9.5, 12), 1.0, 1.0);
                dc.DrawEllipse(DarkInk, null, new Point(14.5, 12), 1.0, 1.0);
                break;
            case IconKind.Code:
                dc.DrawGeometry(null, pen, CodeLeft);
                dc.DrawGeometry(null, pen, CodeRight);
                break;
            case IconKind.Pen:
                dc.DrawGeometry(null, pen, PenGeometry);
                dc.DrawGeometry(null, pen, PenLine1);
                dc.DrawGeometry(null, pen, PenLine2);
                break;
            case IconKind.Grid:
                dc.DrawRoundedRectangle(null, pen, new Rect(3.5, 3.5, 7, 7), 1.8, 1.8);
                dc.DrawRoundedRectangle(null, pen, new Rect(13.5, 3.5, 7, 7), 1.8, 1.8);
                dc.DrawRoundedRectangle(null, pen, new Rect(3.5, 13.5, 7, 7), 1.8, 1.8);
                dc.DrawRoundedRectangle(null, pen, new Rect(13.5, 13.5, 7, 7), 1.8, 1.8);
                break;
            case IconKind.List:
                dc.DrawLine(pen, new Point(9, 6), new Point(20, 6));
                dc.DrawLine(pen, new Point(9, 12), new Point(20, 12));
                dc.DrawLine(pen, new Point(9, 18), new Point(20, 18));
                dc.DrawEllipse(brush, null, new Point(5, 6), 1.2, 1.2);
                dc.DrawEllipse(brush, null, new Point(5, 12), 1.2, 1.2);
                dc.DrawEllipse(brush, null, new Point(5, 18), 1.2, 1.2);
                break;
            case IconKind.Switch:
                dc.DrawLine(pen, new Point(4, 8), new Point(19, 8));
                dc.DrawLine(pen, new Point(16, 5), new Point(19, 8));
                dc.DrawLine(pen, new Point(16, 11), new Point(19, 8));
                dc.DrawLine(pen, new Point(20, 16), new Point(5, 16));
                dc.DrawLine(pen, new Point(8, 13), new Point(5, 16));
                dc.DrawLine(pen, new Point(8, 19), new Point(5, 16));
                break;
            case IconKind.CloseApp:
                dc.DrawRoundedRectangle(null, pen, new Rect(4, 4, 16, 16), 4, 4);
                dc.DrawLine(pen, new Point(9, 9), new Point(15, 15));
                dc.DrawLine(pen, new Point(15, 9), new Point(9, 15));
                break;
            case IconKind.CloseCard:
                dc.DrawRoundedRectangle(null, pen, new Rect(3, 5, 18, 14), 4, 4);
                dc.DrawLine(pen, new Point(9, 9), new Point(15, 15));
                dc.DrawLine(pen, new Point(15, 9), new Point(9, 15));
                break;
            case IconKind.Add:
                dc.DrawLine(pen, new Point(12, 5), new Point(12, 19));
                dc.DrawLine(pen, new Point(5, 12), new Point(19, 12));
                break;
            case IconKind.Tray:
                dc.DrawLine(pen, new Point(12, 4), new Point(12, 15));
                dc.DrawLine(pen, new Point(8.5, 7.5), new Point(12, 4));
                dc.DrawLine(pen, new Point(15.5, 7.5), new Point(12, 4));
                dc.DrawLine(pen, new Point(5, 16), new Point(19, 16));
                dc.DrawLine(pen, new Point(5, 16), new Point(7, 20));
                dc.DrawLine(pen, new Point(19, 16), new Point(17, 20));
                dc.DrawLine(pen, new Point(7, 20), new Point(17, 20));
                break;
            case IconKind.ChevronDown:
                dc.DrawLine(pen, new Point(6, 9), new Point(12, 15));
                dc.DrawLine(pen, new Point(12, 15), new Point(18, 9));
                break;
            case IconKind.Update:
                dc.DrawEllipse(null, pen, new Point(12, 12), 7.5, 7.5);
                dc.DrawLine(pen, new Point(12, 16), new Point(12, 8));
                dc.DrawLine(pen, new Point(8.5, 11.5), new Point(12, 8));
                dc.DrawLine(pen, new Point(15.5, 11.5), new Point(12, 8));
                break;
            case IconKind.Volume:
                dc.DrawGeometry(null, pen, Geometry.Parse("M4,10 H8 L13,6 V18 L8,14 H4 Z"));
                dc.DrawGeometry(null, pen, Geometry.Parse("M16,9 C18,11 18,13 16,15"));
                dc.DrawGeometry(null, pen, Geometry.Parse("M18.5,6.5 C22,10 22,14 18.5,17.5"));
                break;
            case IconKind.Bluetooth:
                dc.DrawGeometry(null, pen, Geometry.Parse("M7,7 L17,17 L12,21 V3 L17,7 L7,17"));
                break;
            case IconKind.Search:
                dc.DrawEllipse(null, pen, new Point(10, 10), 6, 6);
                dc.DrawLine(pen, new Point(14.5, 14.5), new Point(20, 20));
                break;
            case IconKind.Home:
                dc.DrawGeometry(null, pen, HomeGeometry);
                break;
            default:
                dc.DrawRoundedRectangle(null, pen, new Rect(4, 4, 16, 16), 4, 4);
                dc.DrawEllipse(brush, null, new Point(9, 9), 1.2, 1.2);
                dc.DrawEllipse(brush, null, new Point(15, 9), 1.2, 1.2);
                dc.DrawEllipse(brush, null, new Point(12, 15), 1.2, 1.2);
                break;
        }
        dc.Pop();
        dc.Pop();
    }

    private static void DrawGear(DrawingContext dc, Pen pen, Brush brush)
    {
        dc.DrawEllipse(null, pen, new Point(12, 12), 3.4, 3.4);
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4;
            var inner = 5.5;
            var outer = 8.5;
            dc.DrawLine(pen,
                new Point(12 + Math.Cos(angle) * inner, 12 + Math.Sin(angle) * inner),
                new Point(12 + Math.Cos(angle) * outer, 12 + Math.Sin(angle) * outer));
        }
        dc.DrawEllipse(brush, null, new Point(12, 12), 1.1, 1.1);
    }

    private static SolidColorBrush MakeBrush(byte r, byte g, byte b, byte a = 255)
    {
        return UiTheme.Brush(r, g, b, a);
    }

    private static SolidColorBrush MakeRawBrush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(Brush brush, double thickness)
    {
        // WPF 的 Brush 允许被本地 Color 变更的 SolidColorBrush 作为 Pen.Brush 使用，
        // 这里不 Freeze，避免固定初始颜色导致热切换不跟随。
        return new Pen(brush, thickness);
    }

    private static SolidColorBrush MakeSolidBrush(Color color)
    {
        var brush = new SolidColorBrush(UiTheme.MapColor(color));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush MakeLinear(Point start, Point end, Color from, Color to)
    {
        var brush = new LinearGradientBrush(UiTheme.MapColor(from), UiTheme.MapColor(to), start, end);
        UiTheme.OnChanged += () =>
        {
            if (brush.IsFrozen) return;
            brush.StartPoint = start;
            brush.EndPoint = end;
            brush.GradientStops.Clear();
            brush.GradientStops.Add(new GradientStop(UiTheme.MapColor(from), 0));
            brush.GradientStops.Add(new GradientStop(UiTheme.MapColor(to), 1));
        };
        return brush;
    }

    private static RadialGradientBrush MakeGlow(Color color)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
        };
        var mapped = UiTheme.MapColor(color);
        brush.GradientStops.Add(new GradientStop(mapped, 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, mapped.R, mapped.G, mapped.B), 1));
        UiTheme.OnChanged += () =>
        {
            if (brush.IsFrozen) return;
            var next = UiTheme.MapColor(color);
            brush.GradientStops.Clear();
            brush.GradientStops.Add(new GradientStop(next, 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, next.R, next.G, next.B), 1));
        };
        return brush;
    }
}
