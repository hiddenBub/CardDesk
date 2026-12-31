using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Data;

namespace CardDesk;

public sealed class AppPickerWindow : Window
{
    private static readonly SolidColorBrush BackgroundBrush = UiTheme.Brush(11, 18, 25);
    private static readonly SolidColorBrush SurfaceBrush = UiTheme.Brush(17, 27, 36);
    private static readonly SolidColorBrush SurfaceAltBrush = UiTheme.Brush(21, 34, 46);
    private static readonly SolidColorBrush StrokeBrush = UiTheme.Brush(36, 54, 69);
    private static readonly SolidColorBrush TextPrimary = UiTheme.Brush(242, 246, 250);
    private static readonly SolidColorBrush TextSecondary = UiTheme.Brush(147, 168, 186);

    public string? Result { get; private set; }
    private bool _closing;
    private Action? _scrollToEndForVerification;
    private List<PickerRow>? _rowsForVerification;
    private TextBox? _searchForVerification;
    private ListBox? _pickerList;
    private List<PickerRow>? _pickerRows;

    /// <summary>Drives the same scroller/thumb path used by wheel input for automated visual checks.</summary>
    public void ScrollToEndForVerification()
    {
        _scrollToEndForVerification?.Invoke();
    }

    /// <summary>Exercises the same modal-result path as a click on a visible row.</summary>
    public void AcceptTargetForVerification(string appKey)
    {
        var row = _rowsForVerification?.FirstOrDefault(item => item.Target is not null
            && (!item.UsedByOther || item.MoveAllowed)
            && string.Equals(item.Target.Key, appKey, StringComparison.OrdinalIgnoreCase));
        if (row?.Target is null) return;
        Result = row.Target.Key;
        Close();
    }

    public void FilterForVerification(string query)
    {
        if (_searchForVerification is not null) _searchForVerification.Text = query;
    }

    public AppPickerWindow(
        string title,
        string currentKey,
        IReadOnlyCollection<string> usedKeys,
        bool allowEmpty,
        IReadOnlyCollection<string>? restrictKeys = null,
        string? subtitle = null,
        IReadOnlyDictionary<string, string>? usedOwnersByIdentity = null,
        bool allowMoveUsed = false,
        IReadOnlyCollection<string>? pinnedIdentities = null)
    {
        Title = title;
        Width = 420;
        Height = restrictKeys is null ? 610 : Math.Clamp(220 + restrictKeys.Count * 62, 300, 560);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        Foreground = TextPrimary;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;
        Content = BuildContent(title, currentKey, usedKeys, allowEmpty, restrictKeys, subtitle,
            usedOwnersByIdentity, allowMoveUsed, pinnedIdentities);
        Loc.Apply(this);
        Loaded += (_, _) => Loc.Apply(this);
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) =>
        {
            if (_closing || !IsVisible) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing && IsVisible) Close();
            }));
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            var mode = UiTheme.IsLight ? 0 : 1;
            if (!Native.TrySetDarkTitlebar(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, mode))
            {
                Native.TrySetDarkTitlebar(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, mode);
            }
        };
    }

    private UIElement BuildContent(
        string title,
        string currentKey,
        IReadOnlyCollection<string> usedKeys,
        bool allowEmpty,
        IReadOnlyCollection<string>? restrictKeys,
        string? subtitle,
        IReadOnlyDictionary<string, string>? usedOwnersByIdentity,
        bool allowMoveUsed,
        IReadOnlyCollection<string>? pinnedIdentities)
    {
        var panel = new Border
        {
            Background = BackgroundBrush,
            BorderBrush = StrokeBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(20, 18, 14, 18),
        };
        var root = new Grid { Margin = new Thickness(0), ClipToBounds = true };
        panel.Child = root;
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel();
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimary,
        });
        header.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(subtitle) ? "选择要放入这张卡片的软件" : subtitle,
            FontSize = 11.5,
            Foreground = TextSecondary,
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var search = new TextBox
        {
            Margin = new Thickness(0, 10, 0, 0),
            Height = 34,
            Padding = new Thickness(10, 6, 10, 6),
            Background = SurfaceBrush,
            Foreground = TextPrimary,
            BorderBrush = StrokeBrush,
            BorderThickness = new Thickness(1),
            FontSize = 12,
            ToolTip = "搜索应用名称",
        };
        header.Children.Add(search);
        _searchForVerification = search;

        var targets = restrictKeys is null
            ? AppCatalog.GetCardPickerTargets()
            : restrictKeys
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .Select(key => AppCatalog.Get(key))
                .Where(target => target is not null)
                .Cast<ModeTarget>()
                .GroupBy(target => target.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToArray();
        var currentTarget = AppCatalog.Get(currentKey);
        var currentIdentity = currentTarget is null ? "" : AppCatalog.AppIdentityKey(currentTarget);
        var usedIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var usedKey in usedKeys)
        {
            var usedTarget = AppCatalog.Get(usedKey);
            if (usedTarget is not null) usedIdentities.Add(AppCatalog.AppIdentityKey(usedTarget));
        }
        var rows = new List<PickerRow>();
        _rowsForVerification = rows;
        _pickerRows = rows;
        void RebuildList(string? query)
        {
            rows.Clear();
            var filter = (query ?? "").Trim();
            foreach (var target in targets)
            {
                if (filter.Length > 0
                    && !target.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    && !target.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var identity = AppCatalog.AppIdentityKey(target);
                var usedByOther = usedIdentities.Contains(identity) && identity != currentIdentity;
                var pinned = usedByOther && pinnedIdentities is not null && pinnedIdentities.Contains(identity);
                var ownerLabel = "";
                if (usedByOther && !pinned && usedOwnersByIdentity is not null)
                {
                    usedOwnersByIdentity.TryGetValue(identity, out ownerLabel);
                }
                rows.Add(new PickerRow
                {
                    Target = target,
                    Visual = AppVisuals.Describe(target.ProcessPatterns.FirstOrDefault() ?? "", ""),
                    Current = identity == currentIdentity && currentIdentity.Length > 0,
                    UsedByOther = usedByOther,
                    Pinned = pinned,
                    MoveAllowed = allowMoveUsed && usedByOther && !pinned && !string.IsNullOrEmpty(ownerLabel),
                    OwnerLabel = ownerLabel ?? "",
                });
            }
            if (allowEmpty && filter.Length == 0)
            {
                rows.Add(new PickerRow { Empty = true });
            }
        }
        RebuildList(null);
        var list = new ListBox
        {
            ItemsSource = rows,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Focusable = false,
            ItemContainerStyle = BuildPickerItemStyle(),
        };
        _pickerList = list;
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        // Keep ListBox's own scroll viewer active for recycling virtualization;
        // hide its native scrollbars and mirror offset into the themed thin track.
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Hidden);
        ScrollViewer.SetCanContentScroll(list, true);
        list.ItemTemplate = BuildPickerItemTemplate();
        list.Margin = new Thickness(0, 14, 8, 12);
        ScrollViewer? listScroller = null;
        var stageTrack = new Border
        {
            Width = 5,
            Background = Brush(242, 245, 248),
            CornerRadius = new CornerRadius(3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 14, 0, 12),
            IsHitTestVisible = false,
        };
        var stageThumb = new Border
        {
            Width = 5,
            CornerRadius = new CornerRadius(3),
            Background = Brush(140, 151, 163),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
        };
        stageTrack.Child = stageThumb;
        double GetVerticalOffset()
        {
            return listScroller?.VerticalOffset ?? 0;
        }
        double GetScrollableHeight()
        {
            return Math.Max(0, (listScroller?.ScrollableHeight ?? 0));
        }
        void ScrollBy(double delta)
        {
            listScroller?.ScrollToVerticalOffset(Math.Clamp(GetVerticalOffset() + delta, 0, GetScrollableHeight()));
        }
        void ResetScroll()
        {
            BindScroller();
            listScroller?.ScrollToTop();
            UpdateStageThumb();
        }
        _scrollToEndForVerification = () =>
        {
            BindScroller();
            listScroller?.ScrollToEnd();
            UpdateStageThumb();
        };
        void UpdateStageThumb()
        {
            if (listScroller is null)
            {
                return;
            }
            var extent = Math.Max(1, listScroller.ExtentHeight);
            var viewport = Math.Min(extent, Math.Max(1, listScroller.ViewportHeight));
            var trackHeight = Math.Max(0, stageTrack.ActualHeight);
            stageThumb.Height = Math.Clamp(trackHeight * (viewport / extent), 32, Math.Max(32, trackHeight));
            var travel = Math.Max(0, trackHeight - stageThumb.Height);
            var max = Math.Max(0, extent - viewport);
            var offset = max > 0 ? Math.Clamp(listScroller.VerticalOffset / max, 0, 1) : 0;
            stageThumb.Margin = new Thickness(0, offset * travel, 0, 0);
        }

        void BindScroller()
        {
            if (listScroller is not null) return;
            listScroller = FindDescendant<ScrollViewer>(list);
            if (listScroller is null) return;
            listScroller.ScrollChanged += (_, _) => UpdateStageThumb();
            UpdateStageThumb();
        }

        stageTrack.SizeChanged += (_, _) => UpdateStageThumb();
        list.Loaded += (_, _) => BindScroller();
        list.ApplyTemplate();
        list.PreviewMouseWheel += (_, e) =>
        {
            BindScroller();
            ScrollBy(-e.Delta / 12.0);
            e.Handled = true;
            UpdateStageThumb();
        };
        var stageGrid = new Grid();
        stageGrid.Children.Add(list);
        stageGrid.Children.Add(stageTrack);
        Grid.SetRow(stageGrid, 1);
        root.Children.Add(stageGrid);
        list.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && FindAncestor<ListBoxItem>(source) is { DataContext: PickerRow row })
            {
                e.Handled = true;
                if (row.Empty)
                {
                    Result = "";
                    Close();
                }
                else if ((!row.UsedByOther || row.MoveAllowed) && row.Target is not null)
                {
                    Result = row.Target.Key;
                    Close();
                }
            }
        };
        search.TextChanged += (_, _) =>
        {
            RebuildList(search.Text);
            list.ItemsSource = null;
            list.ItemsSource = rows;
            if (rows.Count > 0) list.ScrollIntoView(rows[0]);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ResetScroll();
                Dispatcher.BeginInvoke(new Action(ResetScroll), System.Windows.Threading.DispatcherPriority.ContextIdle);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        };
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var cancel = BuildPillButton("取消", false);
        cancel.Width = 90;
        cancel.Click += (_, _) =>
        {
            Result = null;
            Close();
        };
        footer.Children.Add(cancel);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        panel.Child = root;
        return panel;
    }

    public void RefreshLanguage()
    {
        Loc.Apply(this);
        if (_pickerList is not null && _pickerRows is not null)
        {
            _pickerList.ItemsSource = null;
            _pickerList.ItemsSource = _pickerRows;
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var mode = UiTheme.IsLight ? 0 : 1;
        if (!Native.TrySetDarkTitlebar(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, mode))
        {
            Native.TrySetDarkTitlebar(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, mode);
        }
    }

    private sealed class PickerRow
    {
        public bool Empty { get; init; }
        public ModeTarget? Target { get; init; }
        public AppVisual Visual { get; init; } = default!;
        public bool Current { get; init; }
        public bool UsedByOther { get; init; }
        public bool MoveAllowed { get; init; }
        public bool Pinned { get; init; }
        public string OwnerLabel { get; init; } = "";
        public string Initial => Empty || string.IsNullOrEmpty(Target?.Label) ? "空" : Target!.Label.Substring(0, 1);
        public string Title => Empty ? Loc.T("设为空闲卡片（不启动应用）") : Target?.Label ?? "";
        public string Subtitle => Empty ? "" : UsedByOther
            ? (Pinned ? Loc.T("固定在原卡片，不能移入") : MoveAllowed ? Loc.F("从{0}移入", OwnerLabel) : Loc.T("已用于其他卡片"))
            : Loc.T(Visual.Category) + (Current ? Loc.T(" · 当前应用") : "");
        public string Marker => Empty ? "设为空闲卡片（不启动应用）" : "";
        public ImageSource? Icon => Empty || Target is null ? null : AppCatalog.GetAppIconSource(Target.Key);
    }

    private static Style BuildPickerItemStyle()
    {
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(ListBoxItem.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(ListBoxItem.FocusableProperty, false));
        style.Setters.Add(new Setter(ListBoxItem.TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }));
        return style;
    }

    private static DataTemplate BuildPickerItemTemplate()
    {
        var root = new FrameworkElementFactory(typeof(Border));
        root.SetValue(Border.MarginProperty, new Thickness(0, 0, 0, 8));
        root.SetValue(Border.PaddingProperty, new Thickness(10, 0, 10, 0));
        root.SetValue(Border.HeightProperty, 54.0);
        root.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        root.SetValue(Border.BackgroundProperty, UiTheme.Brush(17, 27, 36));
        root.SetValue(Border.BorderBrushProperty, UiTheme.Brush(36, 54, 69));
        root.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        var grid = new FrameworkElementFactory(typeof(StackPanel));
        grid.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        grid.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        grid.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var icon = new FrameworkElementFactory(typeof(Image));
        icon.SetBinding(Image.SourceProperty, new Binding("Icon"));
        icon.SetValue(FrameworkElement.WidthProperty, 24.0);
        icon.SetValue(FrameworkElement.HeightProperty, 24.0);
        icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 12, 0));
        icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        grid.AppendChild(icon);
        var textStack = new FrameworkElementFactory(typeof(StackPanel));
        textStack.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
        textStack.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new Binding("Title"));
        name.SetValue(TextBlock.FontSizeProperty, 13.0);
        name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        name.SetValue(TextBlock.ForegroundProperty, TextPrimary);
        name.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        textStack.AppendChild(name);
        var sub = new FrameworkElementFactory(typeof(TextBlock));
        sub.SetBinding(TextBlock.TextProperty, new Binding("Subtitle"));
        sub.SetValue(TextBlock.MarginProperty, new Thickness(0, 2, 0, 0));
        sub.SetValue(TextBlock.FontSizeProperty, 10.0);
        sub.SetValue(TextBlock.ForegroundProperty, TextSecondary);
        sub.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        textStack.AppendChild(sub);
        grid.AppendChild(textStack);
        root.AppendChild(grid);
        return new DataTemplate(typeof(PickerRow)) { VisualTree = root };
    }
    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
    private static T? FindDescendant<T>(DependencyObject current) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(current);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(current, i);
            if (child is T match) return match;
            var nested = FindDescendant<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }
    private static Button BuildPillButton(string text, bool accent)
    {
        return new Button
        {
            Content = text,
            Style = CreateButtonStyle(row: false),
            Background = accent ? Brush(255, 138, 61) : SurfaceAltBrush,
            Foreground = accent ? Brush(27, 18, 11) : TextPrimary,
            BorderBrush = accent ? Brush(255, 138, 61) : StrokeBrush,
            Height = 36,
            MinWidth = 76,
            Padding = new Thickness(16, 0, 16, 0),
            Cursor = Cursors.Hand,
        };
    }

    private static Style CreateButtonStyle(bool row)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, row ? HorizontalAlignment.Stretch : HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };

        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.TemplateProperty, template));
        style.Setters.Add(new Setter(Button.FontFamilyProperty, new FontFamily("Microsoft YaHei UI")));
        style.Setters.Add(new Setter(Button.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(Button.FontWeightProperty, FontWeights.SemiBold));
        style.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
        style.Triggers.Add(hover);
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.72));
        style.Triggers.Add(pressed);
        return style;
    }

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        return UiTheme.Brush(r, g, b);
    }
}
