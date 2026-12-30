using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Data;

namespace CardDesk;

public sealed class AppCatalogWindow : Window
{
    // Logical rows scrolled per standard wheel notch (e.Delta = 120). With
    // CanContentScroll=true the catalog offsets are measured in rows
    // (viewport=7, extent=25). The catalog used to handle PreviewMouseWheel and
    // MouseWheel without marking the event handled, so one notch added +10
    // rows twice plus the default ScrollViewer step, effectively jumping to
    // the end in a single notch. A single handled handler now moves one row.
    private const double WheelStepPerNotch = 1.0;
    private bool _closing;
    private ScrollViewer? _stage;
    private int _wheelEvents;
    private static readonly Color[] Palette =
    {
        Color.FromRgb(255, 138, 61),
        Color.FromRgb(88, 166, 255),
        Color.FromRgb(74, 201, 151),
        Color.FromRgb(177, 140, 255),
        Color.FromRgb(76, 194, 224),
        Color.FromRgb(240, 190, 70),
        Color.FromRgb(242, 110, 126),
    };

    public AppCatalogWindow(IReadOnlyList<InstalledAppInfo> apps, Action<InstalledAppInfo> openApp)
    {
        Title = "应用目录";
        var area = DeskGeometry.MiddleAreaRect(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        Width = Math.Max(760, area.Width + 4);
        Height = Math.Max(660, area.Height + 4);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = area.Left - 2;
        Top = area.Top - 2;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var panel = new Border
        {
            Background = Brush(11, 19, 28),
            BorderBrush = Brush(48, 68, 86),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(DeskGeometry.CardRadius),
            Padding = new Thickness(24),
            Margin = new Thickness(0),
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { Margin = new Thickness(2, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "应用目录", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brush(242, 246, 250) });
        titles.Children.Add(new TextBlock
        {
            Text = $"本机应用 · 共 {apps.Count} 个 · 来自 Windows 开始菜单",
            FontSize = 10.5,
            Foreground = Brush(147, 168, 186),
            Margin = new Thickness(0, 4, 0, 0),
        });
        header.Children.Add(titles);
        var close = new Button
        {
            Content = BuildCloseIcon(),
            Width = 22,
            Height = 22,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = "关闭",
        };
        close.Template = BuildCardCloseButtonTemplate();
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        root.Children.Add(header);

        var catalogList = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 720,
        };
        for (var i = 0; i < apps.Count; i += 5)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Width = 720,
                Height = 114,
            };
            for (var j = 0; j < 5 && i + j < apps.Count; j++)
            {
                row.Children.Add(BuildAppButton(apps[i + j], openApp));
            }
            catalogList.Children.Add(row);
        }
        var stage = new ScrollViewer
        {
            Content = catalogList,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 14, 0),
            Padding = new Thickness(0, 0, 0, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Top,
            CanContentScroll = true,
        };
        _stage = stage;
        stage.SetValue(ScrollViewer.PanningModeProperty, PanningMode.VerticalOnly);
        stage.PreviewMouseWheel += (_, e) =>
        {
            _wheelEvents++;
            if (ScrollSlowly(stage, -e.Delta * WheelStepPerNotch / 120.0))
            {
                e.Handled = true;
            }
        };
        var themedTrack = new Border
        {
            Width = 5,
            Background = new SolidColorBrush(Color.FromRgb(242, 245, 248)),
            CornerRadius = new CornerRadius(3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 2, 0, 2),
        };
        var themedThumb = new Border
        {
            Width = 5,
            CornerRadius = new CornerRadius(3),
            Background = new SolidColorBrush(Color.FromRgb(140, 151, 163)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        themedTrack.Child = themedThumb;
        stage.ScrollChanged += (_, _) =>
        {
            var extent = Math.Max(1, stage.ExtentHeight);
            var viewport = Math.Min(extent, Math.Max(0, stage.ViewportHeight));
            themedThumb.Height = Math.Clamp(themedTrack.ActualHeight * (viewport / extent), 32, Math.Max(32, themedTrack.ActualHeight));
            var travel = Math.Max(0, themedTrack.ActualHeight - themedThumb.Height);
            var max = Math.Max(0, extent - viewport);
            var offset = max > 0 ? Math.Clamp(stage.VerticalOffset / max, 0, 1) : 0;
            themedThumb.Margin = new Thickness(0, offset * travel, 0, 0);
        };
        Grid.SetRow(stage, 1);
        root.Children.Add(stage);
        Grid.SetRow(themedTrack, 1);
        root.Children.Add(themedTrack);
        themedTrack.SizeChanged += (_, _) =>
        {
            var extent = Math.Max(1, stage.ExtentHeight);
            var viewport = Math.Min(extent, Math.Max(0, stage.ViewportHeight));
            themedThumb.Height = Math.Clamp(themedTrack.ActualHeight * (viewport / extent), 32, Math.Max(32, themedTrack.ActualHeight));
        };
        themedTrack.MouseLeftButtonDown += (_, e) =>
        {
            var max = Math.Max(0, stage.ExtentHeight - stage.ViewportHeight);
            if (max <= 0)
            {
                return;
            }
            var local = e.GetPosition(themedTrack).Y;
            var travel = Math.Max(1, themedTrack.ActualHeight - themedThumb.ActualHeight);
            stage.ScrollToVerticalOffset(Math.Clamp(((local - themedThumb.Margin.Top) / travel) * max, 0, max));
            e.Handled = true;
        };
        stage.Loaded += (_, _) =>
        {
            var extent = Math.Max(1, stage.ExtentHeight);
            var viewport = Math.Min(extent, Math.Max(0, stage.ViewportHeight));
            themedThumb.Height = Math.Clamp(themedTrack.ActualHeight * (viewport / extent), 32, Math.Max(32, themedTrack.ActualHeight));
        };
        panel.Child = root;
        Content = panel;
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) =>
        {
            if (_closing || !IsVisible) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing && IsVisible) Close();
            }));
        };
    }

    /// <summary>Diagnostic snapshot used by the catalogscrollinfo test command.</summary>
    public string ScrollDiagnostics
    {
        get
        {
            if (_stage is null) return "(no stage)";
            var max = Math.Max(0, _stage.ExtentHeight - _stage.ViewportHeight);
            return $"offset={_stage.VerticalOffset:0.##} viewport={_stage.ViewportHeight:0.##} extent={_stage.ExtentHeight:0.##} max={max:0.##} wheelEvents={_wheelEvents} stepPerNotch={WheelStepPerNotch}";
        }
    }

    public void ScrollByNotchesForVerification(int notches)
    {
        if (_stage is null) return;
        ScrollSlowly(_stage, notches * WheelStepPerNotch);
    }

    private static bool ScrollSlowly(ScrollViewer viewer, double delta)
    {
        var max = Math.Max(0, viewer.ExtentHeight - viewer.ViewportHeight);
        if (max <= 0)
        {
            return false;
        }
        viewer.ScrollToVerticalOffset(Math.Clamp(viewer.VerticalOffset + delta, 0, max));
        viewer.UpdateLayout();
        return true;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer viewer)
            {
                return viewer;
            }
            var found = FindScrollViewer(child);
            if (found is not null)
            {
                return found;
            }
        }
        return null;
    }

    private static void UpdateThemedThumb(FrameworkElement track, Border thumb, ScrollBar bar)
    {
        var trackHeight = Math.Max(0, track.ActualHeight);
        var extent = Math.Max(1, bar.Maximum + bar.ViewportSize);
        var thumbHeight = Math.Max(32, trackHeight * (bar.ViewportSize / extent));
        thumbHeight = Math.Min(trackHeight, thumbHeight);
        thumb.Height = thumbHeight;
        var travel = Math.Max(0, trackHeight - thumbHeight);
        var offset = bar.Maximum > 0 ? Math.Clamp(bar.Value / bar.Maximum, 0, 1) : 0;
        thumb.Margin = new Thickness(0, offset * travel, 0, 0);
    }

    private static FrameworkElementFactory BuildWrapPanel()
    {
        var panel = new FrameworkElementFactory(typeof(WrapPanel));
        panel.SetValue(WrapPanel.ItemWidthProperty, 144.0);
        panel.SetValue(WrapPanel.ItemHeightProperty, 114.0);
        panel.SetValue(WrapPanel.OrientationProperty, Orientation.Horizontal);
        panel.SetValue(FrameworkElement.WidthProperty, 720.0);
        return panel;
    }

    private static ControlTemplate BuildThemedScrollViewerTemplate()
    {
        var template = new ControlTemplate(typeof(ScrollViewer));
        var grid = new FrameworkElementFactory(typeof(Grid));
        grid.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ScrollContentPresenter));
        presenter.SetValue(ScrollViewer.CanContentScrollProperty, true);
        presenter.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        presenter.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        presenter.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 0));
        grid.AppendChild(presenter);
        template.VisualTree = grid;
        return template;
    }

    private static ControlTemplate BuildThemedScrollBarTemplate()
    {
        var template = new ControlTemplate(typeof(ScrollBar));
        var track = new FrameworkElementFactory(typeof(Border));
        track.Name = "ThemedTrack";
        track.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(242, 245, 248)));
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        var thumb = new FrameworkElementFactory(typeof(Border));
        thumb.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(140, 151, 163)));
        thumb.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        thumb.SetValue(FrameworkElement.WidthProperty, 5.0);
        thumb.SetBinding(FrameworkElement.HeightProperty, new Binding("ActualHeight") { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        thumb.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
        track.AppendChild(thumb);
        template.VisualTree = track;
        return template;
    }

    private static Style BuildContainerStyle()
    {
        var style = new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
        style.Setters.Add(new Setter(UIElement.FocusableProperty, false));
        style.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty, false));
        return style;
    }

    private static DataTemplate BuildAppTemplate(Action<InstalledAppInfo> openApp)
    {
        var template = new DataTemplate();
        var factory = new FrameworkElementFactory(typeof(Border));
        factory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        factory.SetValue(Border.PaddingProperty, new Thickness(6));
        factory.SetValue(Border.MarginProperty, new Thickness(3));
        factory.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        factory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        factory.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        factory.SetValue(FrameworkElement.WidthProperty, 136.0);
        factory.SetValue(FrameworkElement.HeightProperty, 108.0);
        factory.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
        factory.AddHandler(UIElement.MouseEnterEvent, new MouseEventHandler((s, _) =>
        {
            if (s is Border border)
            {
                border.Background = Brush(24, 41, 56);
                border.BorderBrush = Brush(58, 86, 108);
            }
        }));
        factory.AddHandler(UIElement.MouseLeaveEvent, new MouseEventHandler((s, _) =>
        {
            if (s is Border border)
            {
                border.Background = Brushes.Transparent;
                border.BorderBrush = Brushes.Transparent;
            }
        }));
        factory.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, _) =>
        {
            if (s is FrameworkElement element && element.DataContext is InstalledAppInfo app)
            {
                openApp(app);
                CloseWindow(element);
            }
        }));
        var stack = new FrameworkElementFactory(typeof(DockPanel));
        stack.SetValue(DockPanel.LastChildFillProperty, true);
        stack.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        stack.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
        factory.AppendChild(stack);

        var tile = new FrameworkElementFactory(typeof(Grid));
        tile.SetValue(Grid.BackgroundProperty, Brush(21, 34, 46));
        tile.SetValue(Grid.ClipToBoundsProperty, true);
        tile.SetValue(Grid.WidthProperty, 46.0);
        tile.SetValue(Grid.HeightProperty, 46.0);
        tile.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        tile.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 10, 0, 0));
        tile.SetValue(DockPanel.DockProperty, Dock.Top);
        stack.AppendChild(tile);

        var icon = new FrameworkElementFactory(typeof(Image));
        icon.SetBinding(Image.SourceProperty, new Binding("IconSource"));
        icon.SetBinding(UIElement.VisibilityProperty, new Binding("IconSource") { Converter = new VisibilityConverter(true) });
        icon.SetValue(FrameworkElement.WidthProperty, 46.0);
        icon.SetValue(FrameworkElement.HeightProperty, 46.0);
        icon.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        icon.SetValue(Image.StretchProperty, Stretch.Uniform);
        tile.AppendChild(icon);

        var placeholder = new FrameworkElementFactory(typeof(TextBlock));
        placeholder.SetBinding(TextBlock.TextProperty, new Binding("Name") { Converter = new FirstCharacterConverter() });
        placeholder.SetBinding(UIElement.VisibilityProperty, new Binding("IconSource") { Converter = new VisibilityConverter(false) });
        placeholder.SetValue(TextBlock.FontSizeProperty, 19.0);
        placeholder.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        placeholder.SetValue(TextBlock.ForegroundProperty, Brush(255, 138, 61));
        placeholder.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
        placeholder.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        placeholder.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        placeholder.SetValue(FrameworkElement.WidthProperty, 46.0);
        placeholder.SetValue(FrameworkElement.HeightProperty, 28.0);
        tile.AppendChild(placeholder);

        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        label.SetValue(TextBlock.FontSizeProperty, 11.0);
        label.SetValue(TextBlock.ForegroundProperty, Brush(230, 238, 246));
        label.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        label.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
        label.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        label.SetValue(TextBlock.TextWrappingProperty, TextWrapping.NoWrap);
        label.SetValue(FrameworkElement.MaxWidthProperty, 112.0);
        label.SetValue(FrameworkElement.WidthProperty, 112.0);
        label.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 6, 0, 0));
        stack.AppendChild(label);

        template.VisualTree = factory;
        return template;
    }

    private sealed class FirstCharacterConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            var text = value as string;
            return string.IsNullOrWhiteSpace(text) ? "?" : text.Substring(0, 1);
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class VisibilityConverter : IValueConverter
    {
        private readonly bool _showWhenSourcePresent;

        public VisibilityConverter(bool showWhenSourcePresent)
        {
            _showWhenSourcePresent = showWhenSourcePresent;
        }

        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            var hasSource = value is not null;
            return hasSource == _showWhenSourcePresent ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    private static void CloseWindow(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is Window window)
            {
                window.Close();
                return;
            }
            current = VisualTreeHelper.GetParent(current);
        }
    }

    private Button BuildAppButton(InstalledAppInfo app, Action<InstalledAppInfo> openApp)
    {
        var accent = Palette[Math.Abs(StableHash(app.Name)) % Palette.Length];
        var initial = string.IsNullOrWhiteSpace(app.Name) ? "?" : app.Name.Substring(0, 1);
        var label = new TextBlock
        {
            Text = app.Name,
            FontSize = 11,
            Foreground = Brush(242, 246, 250),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            MaxWidth = 112,
            Width = 112,
            Margin = new Thickness(0, 6, 0, 0),
        };
        var content = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new Grid
                {
                    Width = 46,
                    Height = 46,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new Image
                        {
                            Source = app.IconSource,
                            Width = 46,
                            Height = 46,
                            Stretch = Stretch.Uniform,
                            Visibility = app.IconSource is null ? Visibility.Collapsed : Visibility.Visible,
                        },
                        new TextBlock
                        {
                            Text = initial,
                            FontSize = 19,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = new SolidColorBrush(accent),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Visibility = app.IconSource is null ? Visibility.Visible : Visibility.Collapsed,
                        },
                    },
                },
                label,
            },
        };
        var button = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Margin = new Thickness(3),
            Width = 136,
            Height = 108,
            Cursor = Cursors.Hand,
            Foreground = Brush(242, 246, 250),
            ToolTip = app.Name,
            Content = content,
        };
        button.Template = BuildAppButtonTemplate();
        button.Click += (_, _) =>
        {
            openApp(app);
            Close();
        };
        return button;
    }

    private static int StableHash(string text)
    {
        var hash = 17;
        foreach (var character in text)
        {
            hash = unchecked(hash * 31 + character);
        }
        return hash;
    }

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static ControlTemplate BuildCardCloseButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var root = new FrameworkElementFactory(typeof(Grid));
        root.SetValue(FrameworkElement.WidthProperty, 22.0);
        root.SetValue(FrameworkElement.HeightProperty, 22.0);
        root.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var circle = new FrameworkElementFactory(typeof(Ellipse));
        circle.SetValue(FrameworkElement.WidthProperty, 22.0);
        circle.SetValue(FrameworkElement.HeightProperty, 22.0);
        circle.SetBinding(Shape.FillProperty, new Binding("IsMouseOver")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1),
            Converter = new HoverBrushConverter(true),
        });
        root.AppendChild(circle);
        var path = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        path.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M7,7 L15,15 M15,7 L7,15"));
        path.SetBinding(Shape.StrokeProperty, new Binding("IsMouseOver")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1),
            Converter = new HoverBrushConverter(false),
        });
        path.SetValue(Shape.StrokeThicknessProperty, 1.8);
        path.SetValue(Shape.StrokeStartLineCapProperty, PenLineCap.Round);
        path.SetValue(Shape.StrokeEndLineCapProperty, PenLineCap.Round);
        root.AppendChild(path);
        template.VisualTree = root;
        return template;
    }

    private static ControlTemplate BuildAppButtonTemplate()
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Brush(24, 41, 56)));
        template.Triggers.Add(hover);
        return template;
    }

    private sealed class HoverBrushConverter : IValueConverter
    {
        private readonly bool _background;

        public HoverBrushConverter(bool background)
        {
            _background = background;
        }

        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (_background)
            {
                return value is true
                    ? new SolidColorBrush(Color.FromArgb(60, 248, 113, 113))
                    : Brushes.Transparent;
            }
            return value is true
                ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
                : new SolidColorBrush(Color.FromRgb(147, 168, 186));
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    private static System.Windows.Media.DrawingImage BuildCloseIcon()
    {
        var color = Brush(147, 168, 186);
        var pen = new Pen(color, 1.8);
        pen.Freeze();
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(null, pen, Geometry.Parse("M4,4 L10,10 M10,4 L4,10")));
        group.Freeze();
        return new DrawingImage(group);
    }
}
