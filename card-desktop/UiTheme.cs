using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CardDesk;

public static class UiTheme
{
    public static bool IsLight { get; private set; }
    public static string Mode { get; private set; } = "dark";
    public static event Action? OnChanged;
    private static readonly List<Action> RefreshActions = new();

    public static string NormalizeMode(string? mode)
    {
        return string.Equals((mode ?? "").Trim(), "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
    }

    public static void Initialize(string? mode)
    {
        Mode = NormalizeMode(mode);
        IsLight = Mode == "light";
        ApplyRefreshes();
        OnChanged?.Invoke();
    }

    /// <summary>进程内切换主题并立即通知所有主题刷子与窗口；不重启、不关闭任何应用。</summary>
    public static void ChangeMode(string? mode)
    {
        var next = NormalizeMode(mode);
        if (Mode == next) return;
        Mode = next;
        IsLight = Mode == "light";
        ApplyRefreshes();
        OnChanged?.Invoke();
    }

    /// <summary>
    /// Maps the legacy dark-theme colours to a readable light palette. Neutral
    /// surfaces are inverted by luminance; saturated accents are kept but
    /// darkened for contrast; translucent dark shadows/tints stay dark so they
    /// still read on a light surface.
    /// </summary>
    public static Color MapColor(Color color)
    {
        if (!IsLight || color.A == 0) return color;
        double r = color.R, g = color.G, b = color.B;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var chroma = max - min;
        var luminance = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
        if (color.A < 255)
        {
            if (chroma < 40)
            {
                if (luminance <= 0.6)
                {
                    if (color.A >= 200)
                    {
                        var surface = Byte((1.0 - luminance) * 255.0);
                        return Color.FromArgb(color.A, surface, surface, surface);
                    }
                    return color;
                }
                var alpha = (byte)Math.Max(1, Math.Round(color.A * 0.55));
                return Color.FromArgb(alpha, 12, 20, 28);
            }
            var tintScale = luminance > 0.65 ? 0.75 : 0.9;
            return Color.FromArgb(color.A, Byte(r * tintScale), Byte(g * tintScale), Byte(b * tintScale));
        }
        if (chroma < 42)
        {
            var value = Byte((1.0 - luminance) * 255.0);
            return Color.FromRgb(value, value, value);
        }
        var scale = luminance > 0.68 ? 0.70 : luminance > 0.5 ? 0.82 : luminance < 0.28 ? 1.04 : 0.94;
        return Color.FromRgb(Byte(r * scale), Byte(g * scale), Byte(b * scale));
    }

    public static SolidColorBrush Brush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(MapColor(Color.FromArgb(a, r, g, b)));
        RefreshActions.Add(() =>
        {
            if (brush.IsFrozen) return;
            brush.Color = MapColor(Color.FromArgb(a, r, g, b));
        });
        return brush;
    }

    public static SolidColorBrush RawBrush(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public static Color RawColor(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);

    private static void ApplyRefreshes()
    {
        foreach (var refresh in RefreshActions.ToArray())
        {
            try { refresh(); } catch { }
        }
    }

    private static byte Byte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);

    private const string CheckBoxTemplateXaml = """
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 TargetType="{x:Type CheckBox}">
  <Grid Background="Transparent" SnapsToDevicePixels="True">
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width="Auto"/>
      <ColumnDefinition Width="*"/>
    </Grid.ColumnDefinitions>
    <Border x:Name="Box" Grid.Column="0" Width="18" Height="18" CornerRadius="4"
            Background="#FF111B24" BorderBrush="#FF4A6072" BorderThickness="1.5"
            VerticalAlignment="Center" HorizontalAlignment="Left"/>
    <Path x:Name="Check" Grid.Column="0" Width="12" Height="10"
          HorizontalAlignment="Center" VerticalAlignment="Center"
          Data="M 1,5 L 4.5,8.5 L 11,1.5"
          Stroke="#FFFFFFFF" StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"
          Visibility="Collapsed" IsHitTestVisible="False"/>
    <Path x:Name="Indeterminate" Grid.Column="0" Width="10" Height="2"
          HorizontalAlignment="Center" VerticalAlignment="Center"
          Data="M 0,1 L 10,1" Stroke="#FFFFFFFF" StrokeThickness="2"
          Visibility="Collapsed" IsHitTestVisible="False"/>
    <ContentPresenter Grid.Column="1" Margin="8,0,0,0"
                      VerticalAlignment="Center" HorizontalAlignment="Left"
                      Content="{TemplateBinding Content}"
                      ContentTemplate="{TemplateBinding ContentTemplate}"
                      ContentStringFormat="{TemplateBinding ContentStringFormat}"
                      TextElement.Foreground="{TemplateBinding Foreground}"
                      TextElement.FontSize="{TemplateBinding FontSize}"
                      TextElement.FontFamily="{TemplateBinding FontFamily}"
                      RecognizesAccessKey="True"/>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property="IsChecked" Value="True">
      <Setter TargetName="Box" Property="Background" Value="#FFFF8A3D"/>
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
      <Setter TargetName="Check" Property="Visibility" Value="Visible"/>
    </Trigger>
    <Trigger Property="IsChecked" Value="{x:Null}">
      <Setter TargetName="Box" Property="Background" Value="#FFFF8A3D"/>
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
      <Setter TargetName="Indeterminate" Property="Visibility" Value="Visible"/>
    </Trigger>
    <Trigger Property="IsMouseOver" Value="True">
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
    </Trigger>
    <Trigger Property="IsKeyboardFocused" Value="True">
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
    </Trigger>
    <Trigger Property="IsEnabled" Value="False">
      <Setter Property="Opacity" Value="0.45"/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>
""";

    private const string RadioButtonTemplateXaml = """
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 TargetType="{x:Type RadioButton}">
  <Grid Background="Transparent" SnapsToDevicePixels="True">
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width="Auto"/>
      <ColumnDefinition Width="*"/>
    </Grid.ColumnDefinitions>
    <Border x:Name="Box" Grid.Column="0" Width="18" Height="18" CornerRadius="9"
            Background="#FF111B24" BorderBrush="#FF4A6072" BorderThickness="1.5"
            VerticalAlignment="Center" HorizontalAlignment="Left"/>
    <Ellipse x:Name="Dot" Grid.Column="0" Width="8" Height="8"
             HorizontalAlignment="Center" VerticalAlignment="Center"
             Fill="#FFFFFFFF" Visibility="Collapsed" IsHitTestVisible="False"/>
    <ContentPresenter Grid.Column="1" Margin="8,0,0,0"
                      VerticalAlignment="Center" HorizontalAlignment="Left"
                      Content="{TemplateBinding Content}"
                      ContentTemplate="{TemplateBinding ContentTemplate}"
                      ContentStringFormat="{TemplateBinding ContentStringFormat}"
                      TextElement.Foreground="{TemplateBinding Foreground}"
                      TextElement.FontSize="{TemplateBinding FontSize}"
                      TextElement.FontFamily="{TemplateBinding FontFamily}"
                      RecognizesAccessKey="True"/>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property="IsChecked" Value="True">
      <Setter TargetName="Box" Property="Background" Value="#FFFF8A3D"/>
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
      <Setter TargetName="Dot" Property="Visibility" Value="Visible"/>
    </Trigger>
    <Trigger Property="IsMouseOver" Value="True">
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
    </Trigger>
    <Trigger Property="IsKeyboardFocused" Value="True">
      <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF8A3D"/>
    </Trigger>
    <Trigger Property="IsEnabled" Value="False">
      <Setter Property="Opacity" Value="0.45"/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>
""";

    public static void Apply(Application app)
    {
        var checkBox = CheckBoxTemplateXaml
            .Replace("#FF111B24", IsLight ? "#FFF7F9FB" : "#FF111B24")
            .Replace("#FF4A6072", IsLight ? "#FF8FA3B5" : "#FF4A6072");
        var radioButton = RadioButtonTemplateXaml
            .Replace("#FF111B24", IsLight ? "#FFF7F9FB" : "#FF111B24")
            .Replace("#FF4A6072", IsLight ? "#FF8FA3B5" : "#FF4A6072");
        app.Resources[typeof(CheckBox)] = BuildStyle(typeof(CheckBox), checkBox);
        app.Resources[typeof(RadioButton)] = BuildStyle(typeof(RadioButton), radioButton);
    }

    private static Style BuildStyle(Type targetType, string templateXaml)
    {
        var style = new Style(targetType);
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
        style.Setters.Add(new Setter(Control.TemplateProperty, XamlReader.Parse(templateXaml)));
        style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        return style;
    }
}
