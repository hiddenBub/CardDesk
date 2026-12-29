using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace CardDesk;

public static class UiTheme
{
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
        app.Resources[typeof(CheckBox)] = BuildStyle(typeof(CheckBox), CheckBoxTemplateXaml);
        app.Resources[typeof(RadioButton)] = BuildStyle(typeof(RadioButton), RadioButtonTemplateXaml);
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
