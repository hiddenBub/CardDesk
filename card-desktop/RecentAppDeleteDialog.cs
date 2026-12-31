using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CardDesk;

/// <summary>Confirmation for deleting a recent application and closing all its instances.</summary>
public sealed class RecentAppDeleteDialog : Window
{
    private readonly Button _confirm;

    public RecentAppDeleteDialog(string appTitle, int instanceCount)
    {
        InstanceCount = Math.Max(1, instanceCount);
        Title = "从工作台删除";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        Foreground = Brush(238, 244, 249);
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var panel = new Border
        {
            Background = Brush(16, 26, 35),
            BorderBrush = Brush(46, 70, 88),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(24, 22, 24, 20),
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.Child = root;

        var heading = new TextBlock
        {
            Text = "从工作台删除",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(255, 247, 240),
        };
        root.Children.Add(heading);

        var body = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        body.Children.Add(new TextBlock
        {
            Text = Loc.F("关闭并移除“{0}”？", Loc.T(appTitle)),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(255, 196, 145),
            Margin = new Thickness(0, 0, 0, 7),
        });
        var instanceDetail = Loc.IsEnglish && InstanceCount == 1
            ? Loc.T("将关闭该应用的 1 个运行实例。全部退出后会同时从工作台移除，并移除卡片中的该应用绑定；空出的卡片会自动收起。")
            : Loc.F("将关闭该应用的 {0} 个运行实例。全部退出后会同时从工作台移除，并移除卡片中的该应用绑定；空出的卡片会自动收起。", Math.Max(1, instanceCount));
        body.Children.Add(new TextBlock
        {
            Text = instanceDetail,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush(198, 213, 225),
            LineHeight = 21,
        });
        body.Children.Add(new TextBlock
        {
            Text = "若应用弹出保存确认或保持窗口可见地拒绝退出，它会保留在工作台和卡片中；若应用只是隐藏/最小化到托盘，CardDesk 会在宽限后结束该应用进程。",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush(143, 162, 177),
            FontSize = 12,
            Margin = new Thickness(0, 7, 0, 0),
            LineHeight = 19,
        });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0),
        };
        var cancel = PillButton("取消", false);
        cancel.Click += (_, _) => { DialogResult = false; Close(); };
        cancel.IsCancel = true;
        _confirm = PillButton("关闭并移除", true);
        _confirm.Click += (_, _) => { DialogResult = true; Close(); };
        actions.Children.Add(cancel);
        actions.Children.Add(_confirm);
        Grid.SetRow(actions, 2);
        root.Children.Add(actions);
        Content = panel;
        Loc.Apply(this);
        Loaded += (_, _) => Loc.Apply(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
                e.Handled = true;
            }
        };
        Loaded += (_, _) => { _confirm.Focus(); };
    }

    public int InstanceCount { get; private set; }

    public void AcceptForVerification(bool confirmed)
    {
        DialogResult = confirmed;
        Close();
    }

    public void RefreshLanguage()
    {
        Loc.Apply(this);
    }

    private static SolidColorBrush Brush(byte r, byte g, byte b)
    {
        return UiTheme.Brush(r, g, b);
    }

    private static Button PillButton(string text, bool destructive)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = border }));
        style.Setters.Add(new Setter(Button.FontFamilyProperty, new FontFamily("Microsoft YaHei UI")));
        style.Setters.Add(new Setter(Button.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
        return new Button
        {
            Content = text,
            Style = style,
            Height = 36,
            MinWidth = 82,
            Margin = new Thickness(8, 0, 0, 0),
            Background = destructive ? Brush(236, 105, 101) : Brush(28, 43, 57),
            BorderBrush = destructive ? Brush(236, 105, 101) : Brush(56, 79, 96),
            Foreground = destructive ? Brush(255, 255, 255) : Brush(232, 240, 247),
        };
    }
}
