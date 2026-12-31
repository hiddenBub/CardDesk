using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CardDesk;

public sealed class SettingsWindow : Window
{
    private static readonly SolidColorBrush BackgroundBrush = UiTheme.Brush(11, 18, 25);
    private static readonly SolidColorBrush SurfaceBrush = UiTheme.Brush(17, 27, 36);
    private static readonly SolidColorBrush SurfaceAltBrush = UiTheme.Brush(21, 34, 46);
    private static readonly SolidColorBrush StrokeBrush = UiTheme.Brush(36, 54, 69);
    private static readonly SolidColorBrush TextPrimary = UiTheme.Brush(242, 246, 250);
    private static readonly SolidColorBrush TextSecondary = UiTheme.Brush(147, 168, 186);
    private static readonly SolidColorBrush Accent = UiTheme.Brush(255, 138, 61);
    private static readonly SolidColorBrush DarkInk = UiTheme.RawBrush(27, 18, 11);

    private readonly DeskSettings _draft;
    private readonly Dictionary<string, CheckBox> _checks = new();
    private readonly Dictionary<string, Button> _sideButtons = new();
    private readonly Dictionary<string, Button> _sideButtonSamples = new();
    private readonly Dictionary<string, Button> _layoutButtons = new();
    private readonly CheckBox _cycleModeCheck;
    private readonly CheckBox _runAsAdministratorCheck;
    private RadioButton _themeDarkButton = null!;
    private RadioButton _themeLightButton = null!;
    private RadioButton _languageChineseButton = null!;
    private RadioButton _languageEnglishButton = null!;
    private readonly TextBox _cycleIntervalBox;
    private TextBlock _wallpaperLabel = null!;
    private TextBlock _onlineStatus = null!;
    private Button _picsumButton = null!;
    private Button _wallhavenButton = null!;
    private bool _downloading;
    private Slider _volumeSlider = null!;
    private TextBlock _volumeLabel = null!;
    private Button _muteButton = null!;
    private TextBlock _networkStatus = null!;
    private ComboBox _wifiProfiles = null!;
    private Button _wifiConnectButton = null!;
    private TextBox _excludedProcessesBox = null!;
    private TextBox _mutedSourcesBox = null!;
    private TextBox _petAssetDirectoryBox = null!;
    private TextBox _petPeekDirectoryBox = null!;
    private TextBox _customModeNameBox = null!;
    private StackPanel _customModesPanel = null!;
    private TextBlock _customModeStatus = null!;
    private readonly Dictionary<string, TextBox> _hotkeyBoxes = new();
    private TextBlock _hotkeyStatus = null!;
    private string _capturingHotkeyId = "";
    private bool _syncingVolume;
    private bool _suppressDeactivatedClose;
    private bool _closing;
    private Grid? _animatedRoot;
    private ScaleTransform? _contentScale;
    private TranslateTransform? _contentTranslate;
    private bool _allowClose;
    private bool _closeAnimationStarted;
    private bool _openAnimationStarted;
    private bool _contentSwapped;

    public DeskSettings? Result { get; private set; }
    public bool RestartAsAdministrator { get; private set; }

    /// <summary>设置窗口保持打开时热刷新文字；不触碰用户正在编辑的草稿值。</summary>
    public void RefreshLanguage()
    {
        _muteButton.Content = CoreAudioService.IsMuted() ? Loc.T("取消静音") : Loc.T("静音");
        _networkStatus.Text = NetworkService.GetSummary();
        RefreshCustomModesPanel();
        Loc.Apply(this);
        RefreshTitleBarTheme();
    }

    private void RefreshTitleBarTheme()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var mode = UiTheme.IsLight ? 0 : 1;
        if (!Native.TrySetDarkTitlebar(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, mode))
        {
            Native.TrySetDarkTitlebar(handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, mode);
        }
    }

    public SettingsWindow(DeskSettings current)
    {
        _cycleModeCheck = new CheckBox();
        _runAsAdministratorCheck = new CheckBox();
        _cycleIntervalBox = new TextBox();
        _excludedProcessesBox = new TextBox();
        _mutedSourcesBox = new TextBox();
        _petAssetDirectoryBox = new TextBox();
        _petPeekDirectoryBox = new TextBox();
        _customModeNameBox = new TextBox();
        _draft = current.Clone();
        _draft.Normalize();

        Title = "车机桌面设置";
        Width = 680;
        Height = 760;
        MinHeight = 600;
        MaxHeight = 920;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        Background = BackgroundBrush;
        Foreground = TextPrimary;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 13;

        var root = BuildContent();
        if (root is Grid grid)
        {
            _animatedRoot = grid;
            _animatedRoot.Opacity = 0.85;
            _animatedRoot.RenderTransformOrigin = new Point(0.5, 0.5);
            _contentScale = new ScaleTransform(0.92, 0.92);
            _contentTranslate = new TranslateTransform(0, 24);
            var group = new TransformGroup();
            group.Children.Add(_contentScale);
            group.Children.Add(_contentTranslate);
            _animatedRoot.RenderTransform = group;
        }
        // First show a cheap opaque placeholder so DWM never has to present an
        // unpainted content area while the large settings visual tree renders.
        // The real root is attached after the first frame and then animated in.
        Content = new Border { Background = BackgroundBrush };
        Loc.Apply(this);
        Loaded += (_, _) => Loc.Apply(this);
        ContentRendered += (_, _) =>
        {
            if (_animatedRoot is not null && !_contentSwapped)
            {
                _contentSwapped = true;
                Content = _animatedRoot;
                Loc.Apply(this);
                Dispatcher.BeginInvoke(new Action(PlayOpenAnimation), DispatcherPriority.Background);
                return;
            }
            PlayOpenAnimation();
        };
        Closing += OnClosingAnimated;
        Deactivated += (_, _) =>
        {
            if (_closing || _closeAnimationStarted || _suppressDeactivatedClose || OwnedWindows.Count > 0 || !IsVisible) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing && !_closeAnimationStarted && IsVisible) BeginCloseAnimation();
            }));
        };
        LoadSystemControls();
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

    private void PlayOpenAnimation()
    {
        if (_openAnimationStarted)
        {
            return;
        }
        _openAnimationStarted = true;
        if (_animatedRoot is null || _contentScale is null || _contentTranslate is null)
        {
            return;
        }
        AppLog.Write("Settings: open animation start");
        var duration = TimeSpan.FromMilliseconds(300);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0.85, 1, duration) { EasingFunction = ease };
        fade.Completed += (_, _) => AppLog.Write("Settings: open animation complete");
        _animatedRoot.BeginAnimation(UIElement.OpacityProperty, fade);
        _contentScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.92, 1, duration) { EasingFunction = ease });
        _contentScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.92, 1, duration) { EasingFunction = ease });
        _contentTranslate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(24, 0, duration) { EasingFunction = ease });
    }

    private void BeginCloseAnimation()
    {
        if (_closeAnimationStarted)
        {
            return;
        }
        _closeAnimationStarted = true;
        _suppressDeactivatedClose = true;
        if (_animatedRoot is null || !IsLoaded)
        {
            AppLog.Write("Settings: close animation skipped");
            _allowClose = true;
            Close();
            return;
        }
        AppLog.Write("Settings: close animation start");
        _animatedRoot.IsHitTestVisible = false;
        var duration = TimeSpan.FromMilliseconds(180);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(0, duration) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            AppLog.Write("Settings: close animation complete");
            _allowClose = true;
            if (IsVisible)
            {
                Close();
            }
        };
        _animatedRoot.BeginAnimation(UIElement.OpacityProperty, fade);
        _contentScale?.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.92, duration) { EasingFunction = ease });
        _contentScale?.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.92, duration) { EasingFunction = ease });
        _contentTranslate?.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(20, duration) { EasingFunction = ease });
    }

    private void OnClosingAnimated(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            _closing = true;
            return;
        }
        e.Cancel = true;
        BeginCloseAnimation();
    }

    private UIElement BuildContent()
    {
        var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel();
        header.Children.Add(new TextBlock
        {
            Text = "车机桌面设置",
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimary,
        });
        header.Children.Add(new TextBlock
        {
            Text = "顶部状态监控可自行选择显示内容，并决定放在左侧还是右侧。",
            FontSize = 12.5,
            Foreground = TextSecondary,
            Margin = new Thickness(0, 7, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });
        header.Children.Add(new TextBlock
        {
            Text = "CardDesk v" + Program.AppVersion + Loc.T(" · 配置自动备份已启用"),
            FontSize = 11,
            Foreground = TextSecondary,
            Margin = new Thickness(0, 5, 0, 0),
        });
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 18, 0, 14),
            Padding = new Thickness(0, 0, 6, 0),
        };
        var body = new StackPanel();
        body.Children.Add(SectionTitle("外观与语言"));
        body.Children.Add(new TextBlock
        {
            Text = "保存并应用后立即生效，无需重启",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        });
        var themeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        themeRow.Children.Add(new TextBlock { Text = "主题", Width = 64, VerticalAlignment = VerticalAlignment.Center, Foreground = TextPrimary });
        _themeDarkButton = new RadioButton { Content = "深色", GroupName = "CardDeskTheme", IsChecked = _draft.Theme != "light", Foreground = TextPrimary, Margin = new Thickness(0, 0, 20, 0) };
        _themeLightButton = new RadioButton { Content = "浅色", GroupName = "CardDeskTheme", IsChecked = _draft.Theme == "light", Foreground = TextPrimary };
        themeRow.Children.Add(_themeDarkButton);
        themeRow.Children.Add(_themeLightButton);
        body.Children.Add(themeRow);
        var languageRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        languageRow.Children.Add(new TextBlock { Text = "语言", Width = 64, VerticalAlignment = VerticalAlignment.Center, Foreground = TextPrimary });
        _languageChineseButton = new RadioButton { Content = "简体中文", GroupName = "CardDeskLanguage", IsChecked = _draft.Language != "en-US", Foreground = TextPrimary, Margin = new Thickness(0, 0, 20, 0) };
        _languageEnglishButton = new RadioButton { Content = "English", GroupName = "CardDeskLanguage", IsChecked = _draft.Language == "en-US", Foreground = TextPrimary };
        languageRow.Children.Add(_languageChineseButton);
        languageRow.Children.Add(_languageEnglishButton);
        body.Children.Add(languageRow);
        body.Children.Add(SectionTitle("系统控制"));
        body.Children.Add(new TextBlock
        {
            Text = "声音和网络由车机桌面直接接管；Wi-Fi 仅列出本机已保存的配置。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        });
        var volumeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        volumeRow.Children.Add(new TextBlock { Text = "音量", VerticalAlignment = VerticalAlignment.Center, Width = 44 });
        _volumeSlider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Width = 250,
            VerticalAlignment = VerticalAlignment.Center,
            IsSnapToTickEnabled = true,
            TickFrequency = 1,
            Margin = new Thickness(0, 0, 8, 0),
        };
        volumeRow.Children.Add(_volumeSlider);
        _volumeLabel = new TextBlock { Width = 42, VerticalAlignment = VerticalAlignment.Center, Foreground = TextSecondary };
        volumeRow.Children.Add(_volumeLabel);
        _muteButton = BuildButton("静音", ToggleMute, false);
        _muteButton.MinWidth = 76;
        volumeRow.Children.Add(_muteButton);
        _volumeSlider.ValueChanged += (_, _) => OnVolumeChanged();
        body.Children.Add(volumeRow);

        _networkStatus = new TextBlock
        {
            FontSize = 11.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
        };
        body.Children.Add(_networkStatus);
        var networkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        _wifiProfiles = new ComboBox
        {
            Width = 230,
            Height = 32,
            Margin = new Thickness(0, 0, 8, 0),
            Background = SurfaceAltBrush,
            Foreground = TextPrimary,
            BorderBrush = StrokeBrush,
        };
        var itemStyle = new Style(typeof(ComboBoxItem));
        itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceAltBrush));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, TextPrimary));
        _wifiProfiles.ItemContainerStyle = itemStyle;
        networkRow.Children.Add(_wifiProfiles);
        _wifiConnectButton = BuildButton("连接", ConnectWifi, false);
        _wifiConnectButton.Margin = new Thickness(0, 0, 8, 0);
        networkRow.Children.Add(_wifiConnectButton);
        networkRow.Children.Add(BuildButton("刷新", LoadNetwork, false));
        body.Children.Add(networkRow);

        body.Children.Add(SectionTitle("顶部状态监控"));
        foreach (var definition in StatusItemCatalog.All)
        {
            body.Children.Add(BuildStatusRow(definition));
        }

        body.Children.Add(SectionTitle("12 列网格与卡片"));
        body.Children.Add(new TextBlock
        {
            Text = "卡片宽度按网页 12 列网格计算，拖动分隔条时只会吸附到整数列，不会任意拉伸。默认三张卡片为 4 / 4 / 4 列。卡片标题栏提供切换应用、添加卡片、关闭；顶部只保留卡片选择和页面切换。",
            FontSize = 11.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });

        body.Children.Add(SectionTitle("分屏布局"));
        var layoutRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8),
        };
        foreach (var item in new[]
                 {
                     (Id: "three", Label: "三屏"),
                     (Id: "two", Label: "两屏"),
                     (Id: "one", Label: "单屏"),
                 })
        {
            var layoutButton = BuildButton(item.Label, () => SetDraftLayout(item.Id), false);
            layoutButton.Margin = new Thickness(0, 0, 10, 0);
            _layoutButtons[item.Id] = layoutButton;
            layoutRow.Children.Add(layoutButton);
        }
        body.Children.Add(layoutRow);
        body.Children.Add(new TextBlock
        {
            Text = "三屏 / 两屏 / 单屏改变当前屏显示的卡片数量；顶部不再显示布局按钮。单屏仍保留卡片外框，点击卡片进入详情后才全屏。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });

        body.Children.Add(SectionTitle("自定义情景模式"));
        body.Children.Add(new TextBlock
        {
            Text = "把当前桌面前三张卡片的应用保存为情景（最多 2 个，名称最多 6 个字）。保存设置后出现在底部情景栏，也参与长期循环轮换；切换情景会把每张卡片设为单个应用。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        });
        var customModeRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        customModeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customModeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _customModeNameBox.Background = SurfaceAltBrush;
        _customModeNameBox.Foreground = TextPrimary;
        _customModeNameBox.BorderBrush = StrokeBrush;
        _customModeNameBox.BorderThickness = new Thickness(1);
        _customModeNameBox.Padding = new Thickness(9, 6, 9, 6);
        _customModeNameBox.FontSize = 12;
        _customModeNameBox.ToolTip = "情景名称，例如：直播、剪辑、晚间";
        customModeRow.Children.Add(_customModeNameBox);
        var addCustomMode = BuildButton("添加当前桌面", AddCustomModeFromDraft, false);
        addCustomMode.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(addCustomMode, 1);
        customModeRow.Children.Add(addCustomMode);
        body.Children.Add(customModeRow);
        _customModesPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        body.Children.Add(_customModesPanel);
        _customModeStatus = new TextBlock
        {
            Text = "",
            FontSize = 10.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        body.Children.Add(_customModeStatus);

        body.Children.Add(SectionTitle("长期循环模式"));
        var cycleRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8),
        };
        _cycleModeCheck.Content = "启用自动循环（按情景栏顺序轮换）";
        _cycleModeCheck.Foreground = TextPrimary;
        _cycleModeCheck.VerticalAlignment = VerticalAlignment.Center;
        _cycleModeCheck.Margin = new Thickness(0, 0, 16, 0);
        cycleRow.Children.Add(_cycleModeCheck);
        cycleRow.Children.Add(new TextBlock
        {
            Text = "间隔（分钟）：",
            Foreground = TextSecondary,
            VerticalAlignment = VerticalAlignment.Center,
        });
        _cycleIntervalBox.Width = 70;
        _cycleIntervalBox.Background = SurfaceAltBrush;
        _cycleIntervalBox.Foreground = TextPrimary;
        _cycleIntervalBox.BorderBrush = StrokeBrush;
        _cycleIntervalBox.Padding = new Thickness(6, 3, 6, 3);
        cycleRow.Children.Add(_cycleIntervalBox);
        body.Children.Add(cycleRow);
        body.Children.Add(new TextBlock
        {
            Text = "开启后按间隔在常规、编程、文案及自定义情景之间轮换；在桌面/聚焦/详情状态都会先返回桌面再切换，间隔范围 1–240 分钟。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });

        body.Children.Add(SectionTitle("全局快捷键"));
        body.Children.Add(new TextBlock
        {
            Text = "点击右侧输入框后按下新的组合键（必须包含 Ctrl 或 Alt）；Esc、Delete 或 Backspace 可禁用该项。保存设置后立即生效，无需重启。被系统或其他程序占用的组合会注册失败并写入日志。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        });
        foreach (var action in HotkeyCatalog.All)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = action.Label,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimary,
            });
            info.Children.Add(new TextBlock
            {
                Text = action.Description,
                FontSize = 10.5,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
            });
            row.Children.Add(info);
            var box = new TextBox
            {
                IsReadOnly = true,
                Focusable = true,
                Cursor = Cursors.Hand,
                Background = SurfaceAltBrush,
                Foreground = TextPrimary,
                BorderBrush = StrokeBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 11.5,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "点击后按下新的组合键；Esc/Delete 禁用；需包含 Ctrl 或 Alt",
            };
            box.GotKeyboardFocus += (_, _) => BeginHotkeyCapture(box, action.Id);
            box.LostKeyboardFocus += (_, _) => EndHotkeyCapture(action.Id);
            box.PreviewKeyDown += (_, e) => HandleHotkeyCaptureKey(action.Id, e);
            _hotkeyBoxes[action.Id] = box;
            Grid.SetColumn(box, 1);
            row.Children.Add(box);
            body.Children.Add(row);
        }
        var resetHotkeys = BuildButton("恢复默认快捷键", ResetHotkeysToDefaults, false);
        resetHotkeys.HorizontalAlignment = HorizontalAlignment.Left;
        resetHotkeys.Margin = new Thickness(0, 2, 0, 6);
        body.Children.Add(resetHotkeys);
        _hotkeyStatus = new TextBlock
        {
            Text = "",
            FontSize = 10.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        };
        body.Children.Add(_hotkeyStatus);
        body.Children.Add(new TextBlock
        {
            Text = "补充：在 CardDesk 或被托管窗口处于前台时，Win+←/→ 仍为固定的上一页/下一页，Win+1…9 为跳到指定页，F11 在托管窗口内被屏蔽。",
            FontSize = 10.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });

        body.Children.Add(SectionTitle("启动方式"));
        var adminRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8),
        };
        _runAsAdministratorCheck.Content = "以管理员身份启动";
        _runAsAdministratorCheck.Foreground = TextPrimary;
        _runAsAdministratorCheck.VerticalAlignment = VerticalAlignment.Center;
        _runAsAdministratorCheck.Margin = new Thickness(0, 0, 16, 0);
        adminRow.Children.Add(_runAsAdministratorCheck);
        var restartAdmin = BuildButton("立即以管理员身份重启", RequestElevatedRestart, false);
        if (Native.IsCurrentProcessElevated())
        {
            restartAdmin.IsEnabled = false;
            restartAdmin.Content = "当前已以管理员身份运行";
        }
        adminRow.Children.Add(restartAdmin);
        body.Children.Add(adminRow);
        body.Children.Add(new TextBlock
        {
            Text = "保存后下次启动生效：开启会弹 UAC 请求管理员权限，可直接接管管理员任务管理器；关闭则普通启动。开机自启同样遵循。需要立即生效可点“立即以管理员身份重启”。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });

        body.Children.Add(SectionTitle("排除托管的进程"));
        _excludedProcessesBox.Background = SurfaceAltBrush;
        _excludedProcessesBox.Foreground = TextPrimary;
        _excludedProcessesBox.BorderBrush = StrokeBrush;
        _excludedProcessesBox.BorderThickness = new Thickness(1);
        _excludedProcessesBox.Padding = new Thickness(9, 6, 9, 6);
        _excludedProcessesBox.FontSize = 12;
        _excludedProcessesBox.Margin = new Thickness(0, 0, 0, 6);
        _excludedProcessesBox.ToolTip = "进程名，逗号或空格分隔；末尾 * 表示前缀匹配。例：notepad, task*";
        body.Children.Add(_excludedProcessesBox);
        body.Children.Add(new TextBlock
        {
            Text = "这些进程的窗口不会被 CardDesk 自动接管、停放或隐藏（例：notepad, msedge*）。显式绑定也需先从该列表移除；保存后立即生效。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });

        body.Children.Add(SectionTitle("消息与免打扰"));
        _mutedSourcesBox.Background = SurfaceAltBrush;
        _mutedSourcesBox.Foreground = TextPrimary;
        _mutedSourcesBox.BorderBrush = StrokeBrush;
        _mutedSourcesBox.BorderThickness = new Thickness(1);
        _mutedSourcesBox.Padding = new Thickness(9, 6, 9, 6);
        _mutedSourcesBox.FontSize = 12;
        _mutedSourcesBox.Margin = new Thickness(0, 0, 0, 6);
        _mutedSourcesBox.ToolTip = "消息来源名，逗号或空格分隔；末尾 * 表示前缀匹配。例：微信, qq";
        body.Children.Add(_mutedSourcesBox);
        body.Children.Add(new TextBlock
        {
            Text = "静音来源的消息仍会记录到消息中心，但不再弹出提示、不播放提醒、不增加未读数。也可在消息中心对单条消息点“静音”。保存后立即生效。",
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        });

        body.Children.Add(SectionTitle("桌面宠物"));
        body.Children.Add(BuildDirectoryField(
            "桌宠素材目录",
            "包含 idle.png 及其他状态图（如 walk.png、think.png、sleep.png）的文件夹。留空时优先使用本机 whale-girl 素材，其次内置素材；目录无效会自动回退并在日志记录警告。",
            _petAssetDirectoryBox,
            ChoosePetAssetDirectory));
        body.Children.Add(BuildDirectoryField(
            "偷看图片目录",
            "包含 left.png / right.png / top.png / bottom.png 的文件夹。留空时使用内置透明图与 Downloads\\desktoppet；目录无效会自动回退。",
            _petPeekDirectoryBox,
            ChoosePetPeekDirectory));

        body.Children.Add(SectionTitle("桌面壁纸"));
        _wallpaperLabel = new TextBlock
        {
            FontSize = 11.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 8),
        };
        body.Children.Add(_wallpaperLabel);
        var wallpaperRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 12),
        };
        var chooseWallpaper = BuildButton("选择壁纸图片…", ChooseWallpaper, false);
        chooseWallpaper.Margin = new Thickness(0, 0, 10, 0);
        var clearWallpaper = BuildButton("清除壁纸", () =>
        {
            _draft.WallpaperPath = "";
            UpdateWallpaperLabel();
        }, false);
        wallpaperRow.Children.Add(chooseWallpaper);
        wallpaperRow.Children.Add(clearWallpaper);
        body.Children.Add(wallpaperRow);

        body.Children.Add(new TextBlock
        {
            Text = "在线壁纸（免费，无需 API Key）",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            Margin = new Thickness(0, 2, 0, 6),
        });
        var onlineRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 6),
        };
        _picsumButton = BuildButton("Picsum 随机", () => ChooseOnlineWallpaper("picsum"), false);
        _picsumButton.Margin = new Thickness(0, 0, 10, 0);
        _wallhavenButton = BuildButton("Unsplash 精选", () => ChooseOnlineWallpaper("unsplash"), false);
        onlineRow.Children.Add(_picsumButton);
        onlineRow.Children.Add(_wallhavenButton);
        body.Children.Add(onlineRow);
        _onlineStatus = new TextBlock
        {
            Text = "免费壁纸源：Lorem Picsum / Unsplash 精选；下载后点击“保存并应用”",
            FontSize = 10.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
        };
        body.Children.Add(_onlineStatus);

        body.Children.Add(new TextBlock
        {
            Text = Loc.T("设置保存在本机：") + SettingsStore.FilePath,
            FontSize = 10.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
        });
        scroll.Content = body;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = new Grid();
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var leftActions = new StackPanel { Orientation = Orientation.Horizontal };
        var defaults = BuildButton("恢复默认", RestoreDefaults, false);
        defaults.Margin = new Thickness(0, 0, 10, 0);
        leftActions.Children.Add(defaults);
        var selfCheck = BuildButton("生成自检报告", () =>
        {
            try
            {
                System.IO.Directory.CreateDirectory(AppPaths.DataDirectory);
                System.IO.File.WriteAllText(AppPaths.CommandFile, "selfcheck");
            }
            catch { }
        }, false);
        leftActions.Children.Add(selfCheck);
        Grid.SetColumn(leftActions, 0);
        leftActions.HorizontalAlignment = HorizontalAlignment.Left;
        footer.Children.Add(leftActions);

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = BuildButton("取消", () => { Result = null; Close(); }, false);
        cancel.Margin = new Thickness(0, 0, 10, 0);
        var save = BuildButton("保存并应用", Save, true);
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        Grid.SetColumn(actions, 1);
        footer.Children.Add(actions);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        SyncControls();
        return root;
    }

    private static TextBlock SectionTitle(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            Margin = new Thickness(0, 6, 0, 9),
        };
    }

    private UIElement BuildStatusRow(StatusItemDefinition definition)
    {
        var item = _draft.TopItems.First(candidate => candidate.Id == definition.Id);
        var border = new Border
        {
            Background = SurfaceBrush,
            BorderBrush = StrokeBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 8),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        copy.Children.Add(new TextBlock
        {
            Text = definition.Title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
        });
        copy.Children.Add(new TextBlock
        {
            Text = definition.Description,
            FontSize = 11,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0),
        });
        Grid.SetColumn(copy, 0);
        grid.Children.Add(copy);

        var check = new CheckBox
        {
            Content = "显示",
            IsChecked = item.Visible,
            Foreground = TextPrimary,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
            Cursor = Cursors.Hand,
        };
        Grid.SetColumn(check, 1);
        grid.Children.Add(check);
        _checks[definition.Id] = check;

        var sideButton = BuildButton(SideLabel(item.Side), () => ToggleSide(definition.Id), false);
        sideButton.Width = 72;
        sideButton.Height = 34;
        sideButton.Padding = new Thickness(0);
        Grid.SetColumn(sideButton, 2);
        grid.Children.Add(sideButton);
        _sideButtons[definition.Id] = sideButton;
        _sideButtonSamples[definition.Id] = sideButton;

        border.Child = grid;
        return border;
    }

    private void ToggleSide(string id)
    {
        var item = _draft.TopItems.First(candidate => candidate.Id == id);
        item.Side = item.Side == Side.Left ? Side.Right : Side.Left;
        if (_sideButtons.TryGetValue(id, out var button))
        {
            button.Content = SideLabel(item.Side);
            button.BorderBrush = item.Side == Side.Right ? Accent : StrokeBrush;
        }
    }

    private void SyncControls()
    {
        foreach (var item in _draft.TopItems)
        {
            if (_checks.TryGetValue(item.Id, out var check))
            {
                check.IsChecked = item.Visible;
            }
            if (_sideButtons.TryGetValue(item.Id, out var button))
            {
                button.Content = SideLabel(item.Side);
                button.BorderBrush = item.Side == Side.Right ? Accent : StrokeBrush;
            }
        }
        UpdateWallpaperLabel();
        UpdateLayoutButtons();
        _cycleModeCheck.IsChecked = _draft.CycleModeEnabled;
        _cycleIntervalBox.Text = _draft.CycleIntervalMinutes.ToString();
        _runAsAdministratorCheck.IsChecked = _draft.RunAsAdministrator;
        _themeDarkButton.IsChecked = _draft.Theme != "light";
        _themeLightButton.IsChecked = _draft.Theme == "light";
        _languageChineseButton.IsChecked = _draft.Language != "en-US";
        _languageEnglishButton.IsChecked = _draft.Language == "en-US";
        _excludedProcessesBox.Text = string.Join(", ", _draft.ExcludedProcesses ?? new List<string>());
        _mutedSourcesBox.Text = string.Join(", ", _draft.MutedMessageSources ?? new List<string>());
        _petAssetDirectoryBox.Text = _draft.PetAssetDirectory ?? "";
        _petPeekDirectoryBox.Text = _draft.PetPeekDirectory ?? "";
        _customModeNameBox.Text = "";
        RefreshCustomModesPanel();
        _capturingHotkeyId = "";
        foreach (var action in HotkeyCatalog.All)
        {
            RefreshHotkeyBox(action.Id);
        }
        _hotkeyStatus.Text = "";
        Loc.Apply(this);
    }

    private void RestoreDefaults()
    {
        var defaults = new DeskSettings();
        defaults.Normalize();
        _draft.TopItems = defaults.TopItems;
        _draft.WallpaperPath = "";
        _draft.Layout = "three";
        _draft.CycleModeEnabled = false;
        _draft.CycleIntervalMinutes = 10;
        _draft.RunAsAdministrator = false;
        _draft.ExcludedProcesses = new List<string>();
        _draft.MutedMessageSources = new List<string>();
        _draft.PetAssetDirectory = "";
        _draft.PetPeekDirectory = "";
        _draft.CustomModes = new List<CustomScenarioMode>();
        _draft.Hotkeys = HotkeyCatalog.CreateDefaults();
        _draft.Theme = "dark";
        _draft.Language = "zh-CN";
        _draft.CurrentPage = 0;
        SyncControls();
        _customModeStatus.Text = "";
        _hotkeyStatus.Text = "";
        UpdateWallpaperLabel();
    }

    private string DraftHotkey(string actionId)
    {
        if (_draft.Hotkeys is not null && _draft.Hotkeys.TryGetValue(actionId, out var value))
        {
            return (value ?? "").Trim();
        }
        return HotkeyCatalog.Find(actionId)?.DefaultGesture ?? "";
    }

    private void RefreshHotkeyBox(string actionId)
    {
        if (!_hotkeyBoxes.TryGetValue(actionId, out var box)) return;
        var capturing = string.Equals(_capturingHotkeyId, actionId, StringComparison.OrdinalIgnoreCase);
        var value = DraftHotkey(actionId);
        if (capturing)
        {
            box.Text = value.Length == 0 ? Loc.T("请按下组合键…") : value;
            box.Foreground = value.Length == 0 ? Accent : TextPrimary;
            box.BorderBrush = Accent;
            return;
        }
        box.Text = value.Length == 0 ? Loc.T("未设置（点击后按键）") : value;
        box.Foreground = value.Length == 0 ? TextSecondary : TextPrimary;
        box.BorderBrush = StrokeBrush;
    }

    private void BeginHotkeyCapture(TextBox box, string actionId)
    {
        _capturingHotkeyId = actionId;
        RefreshHotkeyBox(actionId);
        var label = HotkeyCatalog.Find(actionId)?.Label ?? actionId;
        _hotkeyStatus.Text = Loc.F("正在录制「{0}」：按下 Ctrl/Alt 组合键；Esc/Delete 禁用；不支持 Win 键。", label);
    }

    private void EndHotkeyCapture(string actionId)
    {
        if (!string.Equals(_capturingHotkeyId, actionId, StringComparison.OrdinalIgnoreCase)) return;
        _capturingHotkeyId = "";
        RefreshHotkeyBox(actionId);
    }

    private void HandleHotkeyCaptureKey(string actionId, KeyEventArgs e)
    {
        if (!string.Equals(_capturingHotkeyId, actionId, StringComparison.OrdinalIgnoreCase)) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var label = HotkeyCatalog.Find(actionId)?.Label ?? actionId;
        var modifiers = Keyboard.Modifiers;
        if (key == Key.Escape || ((key == Key.Delete || key == Key.Back) && modifiers == ModifierKeys.None))
        {
            _draft.Hotkeys[actionId] = "";
            RefreshHotkeyBox(actionId);
        _hotkeyStatus.Text = Loc.F("已禁用「{0}」，保存设置后生效", label);
            return;
        }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.System or Key.ImeProcessed or Key.None)
        {
            return;
        }
        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        var ctrl = (modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var alt = (modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        var shift = (modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        if (!HotkeyGesture.TryFormat(ctrl, alt, shift, virtualKey, out var gesture, out var error) || gesture is null)
        {
        _hotkeyStatus.Text = Loc.T(error);
            return;
        }
        var canonical = gesture.Canonical;
        foreach (var other in HotkeyCatalog.All)
        {
            if (string.Equals(other.Id, actionId, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(DraftHotkey(other.Id), canonical, StringComparison.OrdinalIgnoreCase))
            {
            _hotkeyStatus.Text = Loc.F("{0} 已被「{1}」使用，未修改本次录制", canonical, other.Label);
                return;
            }
        }
        _draft.Hotkeys[actionId] = canonical;
        RefreshHotkeyBox(actionId);
        _hotkeyStatus.Text = Loc.F("已将「{0}」设置为 {1}（保存设置后生效）", label, canonical);
    }

    private void ResetHotkeysToDefaults()
    {
        _draft.Hotkeys = HotkeyCatalog.CreateDefaults();
        _capturingHotkeyId = "";
        foreach (var action in HotkeyCatalog.All)
        {
            RefreshHotkeyBox(action.Id);
        }
        _hotkeyStatus.Text = Loc.T("已恢复默认快捷键，保存设置后生效");
    }

    private void RefreshCustomModesPanel()
    {
        _customModesPanel.Children.Clear();
        var modes = _draft.CustomModes ?? new List<CustomScenarioMode>();
        if (modes.Count == 0)
        {
            _customModesPanel.Children.Add(new TextBlock
            {
                Text = "暂无自定义情景。当前桌面三张卡片都绑定不同应用后即可添加。",
                FontSize = 11,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
            Loc.Apply(this);
            return;
        }
        foreach (var mode in modes)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var info = new StackPanel();
            info.Children.Add(new TextBlock
            {
                Text = mode.Label,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimary,
            });
            var apps = string.Join(" / ", (mode.AppKeys ?? new List<string>())
                .Select(key => AppCatalog.Get(key)?.Label ?? key));
            info.Children.Add(new TextBlock
            {
                Text = apps,
                FontSize = 10.5,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
            });
            row.Children.Add(info);
            var id = mode.Id;
            var remove = BuildButton("删除", () => RemoveCustomMode(id), false);
            remove.Padding = new Thickness(10, 4, 10, 4);
            remove.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            _customModesPanel.Children.Add(row);
        }
        Loc.Apply(this);
    }

    private void AddCustomModeFromDraft()
    {
        var name = (_customModeNameBox.Text ?? "").Trim();
        if (name.Length == 0)
        {
            _customModeStatus.Text = Loc.T("请先输入情景名称");
            return;
        }
        if (name.Length > CustomScenarioModes.MaxLabelLength) name = name[..CustomScenarioModes.MaxLabelLength];
        var modes = _draft.CustomModes ?? new List<CustomScenarioMode>();
        _draft.CustomModes = modes;
        if (modes.Count >= CustomScenarioModes.MaxCount)
        {
            _customModeStatus.Text = Loc.F("最多保存 {0} 个自定义情景，请先删除不用的情景", CustomScenarioModes.MaxCount);
            return;
        }
        if (modes.Any(mode => string.Equals(mode.Label, name, StringComparison.OrdinalIgnoreCase)))
        {
            _customModeStatus.Text = Loc.T("已有同名情景：") + name;
            return;
        }
        var keys = _draft.Cards.Take(3)
            .Select(card => (card.AppKey ?? "").Trim().ToLowerInvariant())
            .ToList();
        if (keys.Count < 3 || keys.Any(key => key.Length == 0)
            || keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
        {
            _customModeStatus.Text = Loc.T("当前桌面的三张卡片需要都已绑定不同应用");
            return;
        }
        modes.Add(new CustomScenarioMode
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Label = name,
            AppKeys = keys,
        });
        _customModeNameBox.Text = "";
        RefreshCustomModesPanel();
        _customModeStatus.Text = Loc.F("已添加「{0}」：保存设置后出现在底部情景栏", name);
    }

    private void RemoveCustomMode(string id)
    {
        if (_draft.CustomModes is null) return;
        var removed = _draft.CustomModes.RemoveAll(mode => string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return;
        RefreshCustomModesPanel();
        _customModeStatus.Text = Loc.T("已删除情景：保存设置后生效");
    }

    private void ChooseWallpaper()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("选择壁纸"),
            Filter = Loc.T("图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif|所有文件|*.*"),
            CheckFileExists = true,
            Multiselect = false,
        };
        _suppressDeactivatedClose = true;
        try
        {
            if (dialog.ShowDialog(this) == true)
            {
                _draft.WallpaperPath = dialog.FileName;
                UpdateWallpaperLabel();
            }
        }
        finally
        {
            _suppressDeactivatedClose = false;
        }
    }

    private UIElement BuildDirectoryField(string title, string hint, TextBox box, Action choose)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            Margin = new Thickness(0, 0, 0, 4),
        });
        box.Background = SurfaceAltBrush;
        box.Foreground = TextPrimary;
        box.BorderBrush = StrokeBrush;
        box.BorderThickness = new Thickness(1);
        box.Padding = new Thickness(9, 6, 9, 6);
        box.FontSize = 11.5;
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(box);
        var browse = BuildButton("选择…", choose, false);
        browse.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(browse, 1);
        row.Children.Add(browse);
        var clear = BuildButton("清除", () => box.Text = "", false);
        clear.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(clear, 2);
        row.Children.Add(clear);
        panel.Children.Add(row);
        panel.Children.Add(new TextBlock
        {
            Text = hint,
            FontSize = 10.5,
            Foreground = TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
        });
        return panel;
    }

    private void ChoosePetAssetDirectory()
    {
        ChoosePetDirectory(Loc.T("选择桌宠素材目录"), _petAssetDirectoryBox);
    }

    private void ChoosePetPeekDirectory()
    {
        ChoosePetDirectory(Loc.T("选择偷看图片目录"), _petPeekDirectoryBox);
    }

    private void ChoosePetDirectory(string title, TextBox target)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = title,
            Multiselect = false,
        };
        _suppressDeactivatedClose = true;
        try
        {
            if (dialog.ShowDialog(this) == true)
            {
                target.Text = dialog.FolderName;
            }
        }
        finally
        {
            _suppressDeactivatedClose = false;
        }
    }

    private void UpdateWallpaperLabel()
    {
        _wallpaperLabel.Text = string.IsNullOrWhiteSpace(_draft.WallpaperPath)
            ? Loc.T("未设置壁纸（使用默认深色渐变背景）")
            : _draft.WallpaperPath;
    }

    private void SetDraftLayout(string layout)
    {
        _draft.Layout = layout;
        UpdateLayoutButtons();
    }

    private void UpdateLayoutButtons()
    {
        foreach (var item in _layoutButtons)
        {
            var selected = item.Key == _draft.Layout;
            item.Value.Background = selected ? Accent : SurfaceAltBrush;
            item.Value.Foreground = selected ? DarkInk : TextPrimary;
            item.Value.BorderBrush = selected ? Accent : StrokeBrush;
        }
    }

    private async void ChooseOnlineWallpaper(string provider)
    {
        if (_downloading)
        {
            return;
        }
        _downloading = true;
        _picsumButton.IsEnabled = false;
        _wallhavenButton.IsEnabled = false;
        _onlineStatus.Text = provider == "picsum"
            ? Loc.T("正在从 Lorem Picsum 下载…")
            : provider == "unsplash"
                ? Loc.T("正在从 Unsplash 下载…")
                : Loc.T("正在从 Wallhaven 下载…");
        try
        {
            var path = await WallpaperProviderService.DownloadRandomAsync(provider);
            _draft.WallpaperPath = path;
            UpdateWallpaperLabel();
            _onlineStatus.Text = Loc.T("在线壁纸已下载并选用，点击“保存并应用”后生效。");
        }
        catch (Exception error)
        {
            _onlineStatus.Text = Loc.T("下载失败：") + error.Message;
        }
        finally
        {
            _downloading = false;
            _picsumButton.IsEnabled = true;
            _wallhavenButton.IsEnabled = true;
        }
    }

    private void LoadSystemControls()
    {
        try
        {
            _syncingVolume = true;
            _volumeSlider.Value = Math.Round(CoreAudioService.GetVolume() * 100);
            _syncingVolume = false;
            _volumeLabel.Text = ((int)Math.Round(_volumeSlider.Value)) + "%";
            _muteButton.Content = CoreAudioService.IsMuted() ? Loc.T("取消静音") : Loc.T("静音");
        }
        catch
        {
            _volumeLabel.Text = "—";
        }
        LoadNetwork();
    }

    private void OnVolumeChanged()
    {
        if (_syncingVolume)
        {
            return;
        }
        var value = (float)(_volumeSlider.Value / 100.0);
        CoreAudioService.SetVolume(value);
        _volumeLabel.Text = ((int)Math.Round(_volumeSlider.Value)) + "%";
    }

    private void ToggleMute()
    {
        CoreAudioService.ToggleMute();
        _muteButton.Content = CoreAudioService.IsMuted() ? Loc.T("取消静音") : Loc.T("静音");
    }

    private void LoadNetwork()
    {
        _networkStatus.Text = NetworkService.GetSummary();
        var profiles = NetworkService.GetSavedProfiles();
        _wifiProfiles.ItemsSource = profiles;
        if (profiles.Count > 0)
        {
            _wifiProfiles.SelectedIndex = 0;
        }
    }

    private async void ConnectWifi()
    {
        if (_wifiProfiles.SelectedItem is not string profile || string.IsNullOrWhiteSpace(profile))
        {
            _networkStatus.Text = Loc.T("未选择已保存的 Wi-Fi");
            return;
        }
        _wifiConnectButton.IsEnabled = false;
        _networkStatus.Text = Loc.T("正在连接：") + profile;
        NetworkService.Connect(profile);
        await System.Threading.Tasks.Task.Delay(2000);
        _networkStatus.Text = NetworkService.GetSummary();
        _wifiConnectButton.IsEnabled = true;
    }

    private void Save()
    {
        foreach (var item in _draft.TopItems)
        {
            if (_checks.TryGetValue(item.Id, out var check))
            {
                item.Visible = check.IsChecked == true;
            }
        }
        _draft.Normalize();
        _draft.CycleModeEnabled = _cycleModeCheck.IsChecked == true;
        _draft.RunAsAdministrator = _runAsAdministratorCheck.IsChecked == true;
        _draft.Theme = _themeLightButton.IsChecked == true ? "light" : "dark";
        _draft.Language = _languageEnglishButton.IsChecked == true ? "en-US" : "zh-CN";
        _draft.ExcludedProcesses = (_excludedProcessesBox.Text ?? "")
            .Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Trim().ToLowerInvariant())
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _draft.MutedMessageSources = MessageStore.NormalizeSources((_mutedSourcesBox.Text ?? "")
            .Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        _draft.PetAssetDirectory = (_petAssetDirectoryBox.Text ?? "").Trim();
        _draft.PetPeekDirectory = (_petPeekDirectoryBox.Text ?? "").Trim();
        if (int.TryParse(_cycleIntervalBox.Text, out var cycleMinutes))
        {
            _draft.CycleIntervalMinutes = Math.Clamp(cycleMinutes, 1, 240);
        }
        Result = _draft.Clone();
        Result.Normalize();
        Close();
    }

    private void RequestElevatedRestart()
    {
        _runAsAdministratorCheck.IsChecked = true;
        RestartAsAdministrator = true;
        Save();
    }

    private static string SideLabel(Side side)
    {
        return side == Side.Left ? Loc.T("左侧") : Loc.T("右侧");
    }

    private static Button BuildButton(string text, Action onClick, bool accent)
    {
        var button = new Button
        {
            Content = text,
            Style = CreateButtonStyle(),
            Background = accent ? Accent : SurfaceAltBrush,
            Foreground = accent ? DarkInk : TextPrimary,
            BorderBrush = accent ? Accent : StrokeBrush,
        };
        button.Click += (_, _) => onClick();
        return button;
    }

    private static Style CreateButtonStyle()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };

        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Button.TemplateProperty, template));
        style.Setters.Add(new Setter(Button.FontFamilyProperty, new FontFamily("Microsoft YaHei UI")));
        style.Setters.Add(new Setter(Button.FontSizeProperty, 13.0));
        style.Setters.Add(new Setter(Button.FontWeightProperty, FontWeights.SemiBold));
        style.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(16, 0, 16, 0)));
        style.Setters.Add(new Setter(Button.HeightProperty, 38.0));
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
