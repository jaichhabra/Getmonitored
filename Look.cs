// Colours, control styles, icons and the monitor drawing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Drawing = System.Drawing;

namespace Getmonitored {

public static class Theme {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    static readonly Dictionary<string, string[]> Colours = new Dictionary<string, string[]> {
        //                light      dark
        { "Page",   new[] { "#F5F5F7", "#1C1C1E" } },
        { "Side",   new[] { "#EAEAEE", "#28282B" } },
        { "Field",  new[] { "#FFFFFF", "#2C2C2E" } },
        { "Soft",   new[] { "#E5E5EA", "#3A3A3D" } },
        { "Hover",  new[] { "#D9D9DF", "#48484C" } },
        { "Line",   new[] { "#E4E4E9", "#3C3C40" } },
        { "Rail",   new[] { "#D1D1D6", "#55555A" } },
        { "Ink",    new[] { "#1D1D1F", "#F5F5F7" } },
        { "Muted",  new[] { "#66666B", "#A6A6AC" } },
        { "Pick",   new[] { "#0066CC", "#409CFF" } },
        { "Fill",   new[] { "#0071E3", "#0071E3" } },
        { "OnFill", new[] { "#FFFFFF", "#FFFFFF" } },
        { "On",     new[] { "#30B454", "#30B454" } },
        { "Knob",   new[] { "#FFFFFF", "#FFFFFF" } },
        { "Sun",    new[] { "#FF9500", "#FF9F0A" } },
        { "Red",    new[] { "#FF3B30", "#FF453A" } },
        { "Green",  new[] { "#34C759", "#30D158" } },
        { "Blue",   new[] { "#0A7AFF", "#2E90FF" } },
        { "Danger", new[] { "#D70015", "#FF7A70" } },
    };

    static bool Reads(string value) {
        return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", value, 1) ?? 1) != 0;
    }
    public static bool TaskbarIsLight { get { return Reads("SystemUsesLightTheme"); } }
    static bool IsLight { get { return App.Settings.Appearance == "windows" ? Reads("AppsUseLightTheme") : App.Settings.Appearance == "light"; } }

    public static void Apply(Window window) {
        bool light = IsLight;
        var look = (ResourceDictionary)XamlReader.Parse(Styles.Replace("QUICK", SystemParameters.ClientAreaAnimation ? "0:0:0.18" : "0"));
        foreach (var colour in Colours) look[colour.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour.Value[light ? 0 : 1]));
        if (SystemParameters.HighContrast) {
            foreach (var key in new[] { "Page", "Side", "Field", "Knob" }) look[key] = SystemColors.WindowBrush;
            foreach (var key in new[] { "Line", "Rail", "Ink", "Muted", "Pick", "Sun", "Red", "Green", "Blue", "Danger" }) look[key] = SystemColors.WindowTextBrush;
            foreach (var key in new[] { "Soft", "Hover" }) look[key] = SystemColors.ControlBrush;
            foreach (var key in new[] { "Fill", "On" }) look[key] = SystemColors.HighlightBrush;
            look["OnFill"] = SystemColors.HighlightTextBrush;
        }
        window.Resources = look;
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Page");
        window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Ink");
        window.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        window.FontSize = 14;
        window.UseLayoutRounding = true;
        TextOptions.SetTextRenderingMode(window, TextRenderingMode.Grayscale);  // no colour fringes on small icons

        // Windows 11 only, older versions ignore these: title bar in the page colour, rounded corners.
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var page = ((SolidColorBrush)look["Page"]).Color;
        Set(handle, 20, light ? 0 : 1);
        Set(handle, 33, 2);
        Set(handle, 35, page.R | page.G << 8 | page.B << 16);
    }
    static void Set(IntPtr window, int attribute, int value) { DwmSetWindowAttribute(window, attribute, ref value, 4); }

    const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <FontFamily x:Key='Icons'>Segoe Fluent Icons, Segoe MDL2 Assets</FontFamily>
  <CubicEase x:Key='Ease' EasingMode='EaseOut'/>

  <Style x:Key='Ring'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border Margin='-2' CornerRadius='10' BorderThickness='2' BorderBrush='{DynamicResource Pick}'/>
  </ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='SkyRing'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Border Margin='-4' CornerRadius='23' BorderThickness='2' BorderBrush='White'/>
  </ControlTemplate></Setter.Value></Setter></Style>

  <Style TargetType='Slider'>
    <Setter Property='Height' Value='28'/>
    <Setter Property='IsMoveToPointEnabled' Value='True'/>
    <Setter Property='IsSnapToTickEnabled' Value='True'/>
    <Setter Property='Foreground' Value='{DynamicResource Fill}'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
      <Track x:Name='PART_Track'>
        <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate>
          <Border Background='Transparent'><Border Height='4' CornerRadius='2' Margin='0,0,-8,0' Background='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}'/></Border>
        </ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
        <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate>
          <Border Background='Transparent'><Border Height='4' CornerRadius='2' Margin='-8,0,0,0' Background='{DynamicResource Rail}'/></Border>
        </ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
        <Track.Thumb><Thumb Focusable='False' Panel.ZIndex='1'><Thumb.Template><ControlTemplate TargetType='Thumb'>
          <Grid Width='22' Height='24' Background='Transparent'>
            <Ellipse Width='22' Height='22' Fill='#12000000' Margin='0,2,0,0'/>
            <Ellipse Width='20' Height='20' Fill='#20000000' Margin='0,1.5,0,0'/>
            <Ellipse Width='20' Height='20' Fill='{DynamicResource Knob}' Stroke='#24000000' StrokeThickness='0.75'/>
          </Grid>
        </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      </Track>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Fat' TargetType='Slider' BasedOn='{StaticResource {x:Type Slider}}'>
    <Setter Property='Height' Value='38'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource SkyRing}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
      <Grid>
        <Border CornerRadius='19' Background='#47FFFFFF'/>
        <Track x:Name='PART_Track'>
          <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate>
            <Border Background='Transparent'><Border CornerRadius='19' Margin='0,0,-38,0' Background='White'/></Border>
          </ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate>
            <Border Background='Transparent'/>
          </ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb Focusable='False' Panel.ZIndex='1'><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Grid Width='38' Height='38' Background='Transparent'><Ellipse Fill='White' Stroke='#2E000000' StrokeThickness='1'/></Grid>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
        <TextBlock Text='&#xE706;' FontFamily='{StaticResource Icons}' FontSize='17' Foreground='#6E6E73' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='10.5,0,0,0' IsHitTestVisible='False'/>
      </Grid>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='Background' Value='{DynamicResource Soft}'/>
    <Setter Property='Padding' Value='14,6,14,7'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='Box' CornerRadius='8' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.7'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Main' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Foreground' Value='{DynamicResource OnFill}'/>
    <Setter Property='Background' Value='{DynamicResource Fill}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='Box' CornerRadius='8' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.9'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Opacity' Value='0.75'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Row' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Foreground' Value='{DynamicResource Pick}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='HorizontalContentAlignment' Value='Left'/>
    <Setter Property='Margin' Value='4,2,4,2'/>
    <Setter Property='Padding' Value='10,8,10,9'/>
  </Style>
  <Style x:Key='Icon' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='FontFamily' Value='{StaticResource Icons}'/>
    <Setter Property='FontSize' Value='15'/>
    <Setter Property='Foreground' Value='{DynamicResource Muted}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Padding' Value='0'/>
    <Setter Property='Width' Value='32'/>
    <Setter Property='Height' Value='32'/>
  </Style>
  <Style x:Key='OnSky' TargetType='Button'>
    <Setter Property='Foreground' Value='White'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource SkyRing}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='Box' CornerRadius='17' MinWidth='34' Height='34' Background='#47000000' BorderBrush='#3DFFFFFF' BorderThickness='1' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='#73000000'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='#99000000'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key='Tab' TargetType='RadioButton'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
    <Setter Property='Margin' Value='0,0,0,2'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
      <Border x:Name='Box' CornerRadius='9' Padding='8,6,8,6' Background='Transparent'><ContentPresenter VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Fill}'/><Setter Property='Foreground' Value='{DynamicResource OnFill}'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <DockPanel Background='Transparent'>
        <Grid DockPanel.Dock='Right' Width='42' Height='26' VerticalAlignment='Center' Margin='16,0,0,0'>
          <Border CornerRadius='13' Background='{DynamicResource Rail}'/>
          <Border x:Name='Lit' CornerRadius='13' Background='{DynamicResource On}' Opacity='0'/>
          <Ellipse Width='22' Height='22' HorizontalAlignment='Left' Margin='2,0,0,0' Fill='{DynamicResource Knob}' Stroke='#1F000000' StrokeThickness='0.75'>
            <Ellipse.RenderTransform><TranslateTransform x:Name='Place'/></Ellipse.RenderTransform>
          </Ellipse>
        </Grid>
        <ContentPresenter VerticalAlignment='Center'/>
      </DockPanel>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='Place' Storyboard.TargetProperty='X' To='16' Duration='QUICK' EasingFunction='{StaticResource Ease}'/>
            <DoubleAnimation Storyboard.TargetName='Lit' Storyboard.TargetProperty='Opacity' To='1' Duration='QUICK'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='Place' Storyboard.TargetProperty='X' To='0' Duration='QUICK' EasingFunction='{StaticResource Ease}'/>
            <DoubleAnimation Storyboard.TargetName='Lit' Storyboard.TargetProperty='Opacity' To='0' Duration='QUICK'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='CaretBrush' Value='{DynamicResource Pick}'/>
    <Setter Property='SelectionBrush' Value='{DynamicResource Fill}'/>
    <Setter Property='Height' Value='32'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='Box' CornerRadius='8' BorderThickness='2' Background='{DynamicResource Soft}' BorderBrush='Transparent' Padding='8,0'>
        <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='{DynamicResource Pick}'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='Height' Value='32'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
      <Grid>
        <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
          <Border x:Name='Box' CornerRadius='8' Background='Transparent'>
            <StackPanel HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,9,0'>
              <TextBlock Text='&#xE70E;' FontFamily='{StaticResource Icons}' FontSize='8' Foreground='{DynamicResource Muted}'/>
              <TextBlock Text='&#xE70D;' FontFamily='{StaticResource Icons}' FontSize='8' Foreground='{DynamicResource Muted}' Margin='0,1,0,0'/>
            </StackPanel>
          </Border>
          <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Soft}'/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate></ToggleButton.Template></ToggleButton>
        <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' HorizontalAlignment='Right' Margin='10,0,24,1' VerticalAlignment='Center' IsHitTestVisible='False'/>
        <Popup x:Name='PART_Popup' Placement='Bottom' HorizontalOffset='-14' VerticalOffset='-4' AllowsTransparency='True' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}'>
          <Border Margin='14,8,14,18' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='320' CornerRadius='10' BorderThickness='1' Background='{DynamicResource Field}' BorderBrush='{DynamicResource Line}' Padding='5'>
            <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='5' Direction='270' Opacity='0.28'/></Border.Effect>
            <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
          </Border>
        </Popup>
      </Grid>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
      <Border x:Name='Box' CornerRadius='6' Padding='7,5,12,6' Background='Transparent'><DockPanel>
        <TextBlock x:Name='Tick' Text='&#xE73E;' FontFamily='{StaticResource Icons}' FontSize='11' Width='19' VerticalAlignment='Center' Visibility='Hidden'/>
        <ContentPresenter/>
      </DockPanel></Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='Tick' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource Fill}'/><Setter Property='Foreground' Value='{DynamicResource OnFill}'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='12'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'>
        <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
        <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate><Border Background='Transparent'><Border Width='6' CornerRadius='3' Background='{DynamicResource Rail}'/></Border></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      </Track>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='Foreground' Value='{DynamicResource Ink}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
      <Border CornerRadius='7' BorderThickness='1' Background='{DynamicResource Field}' BorderBrush='{DynamicResource Line}' Padding='10,5,10,6'><ContentPresenter/></Border>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
}

// A monitor's settings as a landscape: the sun rises with brightness, sets when the monitor is off, and the light takes on the colour settings.
// The top stays dark enough for white text at every level.
public class Scene : FrameworkElement {
    readonly Display display;
    public Scene(Display display) { this.display = display; }

    static readonly Color[] Top = Parse("#04060E", "#0B102C", "#231F55", "#4A3580", "#3D569C", "#2568BA", "#1D6FCB");
    static readonly Color[] Middle = Parse("#070A18", "#171B45", "#4A3068", "#A45377", "#8C7DB0", "#4B93D8", "#4093DC");
    static readonly Color[] Low = Parse("#0C1126", "#2A2D61", "#84486F", "#F58D5C", "#FFC48C", "#B4DAF5", "#C6E8FF");
    static readonly Color[] Far = Parse("#0A0D1D", "#1F2350", "#583561", "#B0606E", "#B58A97", "#86AFCB", "#93C1DA");
    static readonly Color[] Mid = Parse("#070917", "#161A3D", "#3B2850", "#774460", "#6E7487", "#4F92A0", "#57A2A4");
    static readonly Color[] Near = Parse("#04060F", "#0D112A", "#231A3A", "#46294C", "#33525F", "#25685F", "#2A7867");
    static readonly Color[] SunAt = Parse("#D9693F", "#EE7B4B", "#FF9058", "#FFC27A", "#FFE6AE", "#FFF1C4", "#FFF6D8");
    static Color[] Parse(params string[] colours) { return colours.Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray(); }

    static Color At(Color[] steps, double level) {
        double place = Math.Max(0, Math.Min(1, level)) * (steps.Length - 1);
        int i = Math.Min((int)place, steps.Length - 2);
        float part = (float)(place - i);
        Color a = steps[i], b = steps[i + 1];
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));
    }

    // Where the sun is: 0 to 1 while on, and below the ground when off.
    const double Off = -0.4;
    static readonly DependencyProperty HeightOfSunProperty = DependencyProperty.Register("HeightOfSun", typeof(double), typeof(Scene), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double HeightOfSun { get { return (double)GetValue(HeightOfSunProperty); } set { SetValue(HeightOfSunProperty, value); } }

    // Follows a drag directly, and moves smoothly through bigger jumps.
    public void Show(int milliseconds = 350) {
        double to = display.IsOff ? Off : display.Brightness == null ? 0.6 : display.Brightness.Value / 100.0, from = HeightOfSun;
        BeginAnimation(HeightOfSunProperty, null);
        HeightOfSun = to;
        InvalidateVisual();  // the colour settings may have changed instead
        if (Math.Abs(to - from) < 0.08 || milliseconds == 0 || !SystemParameters.ClientAreaAnimation) return;
        BeginAnimation(HeightOfSunProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
    }

    public void Rise() { if (HeightOfSun <= 0 || !SystemParameters.ClientAreaAnimation) return; HeightOfSun = 0; Show(1100); }

    double[] Light() {
        var preset = display.Get(Feature.Preset);
        uint code = preset == null ? 5 : preset.Value;
        var light = code == 3 ? new[] { 1, .84, .66 } : code == 4 ? new[] { 1, .92, .80 } : code == 6 ? new[] { .91, .95, 1 } :
            code == 7 ? new[] { .87, .93, 1 } : code >= 8 && code <= 10 ? new[] { .82, .90, 1 } : new[] { 1.0, 1, 1 };
        var levels = new[] { Feature.Red, Feature.Green, Feature.Blue }.Select(c => display.Get(c)).ToArray();
        if (levels.Any(f => f == null)) return light;
        double top = Math.Max(1, levels.Max(f => (double)f.Value));
        return light.Select((x, i) => x * levels[i].Value / top).ToArray();
    }

    protected override void OnRender(DrawingContext dc) {
        double level = HeightOfSun, w = ActualWidth, h = ActualHeight, left = Math.Min(1, 1 + level / -Off);  // 0 when off
        var light = Light();
        Func<Color, Color> tint = c => Color.FromRgb((byte)(c.R * light[0] * left), (byte)(c.G * light[1] * left), (byte)(c.B * light[2] * left));
        Func<Color, Brush> lit = c => new SolidColorBrush(tint(c));

        var area = new Rect(0, 0, w, h);
        dc.PushClip(new RectangleGeometry(area, 16, 16));
        if (SystemParameters.HighContrast) { dc.DrawRectangle(Brushes.Black, null, area); dc.Pop(); return; }
        dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection {
            new GradientStop(tint(At(Top, level)), 0.12), new GradientStop(tint(At(Middle, level)), 0.50), new GradientStop(tint(At(Low, level)), 0.78) }, 90), null, area);

        double night = Math.Max(0, 1 - level / 0.35) * left;
        if (level < 0.35 && night > 0) {
            var star = new SolidColorBrush(Color.FromArgb((byte)(200 * night), 255, 255, 255));
            foreach (var p in new[] { new Point(.36, .16), new Point(.43, .40), new Point(.50, .10), new Point(.57, .28), new Point(.66, .17), new Point(.73, .44), new Point(.83, .33), new Point(.93, .42), new Point(.24, .50) })
                dc.DrawEllipse(star, null, new Point(p.X * w, p.Y * h), 1.1, 1.1);
        }

        double size = Math.Max(13, h * 0.095);
        var sun = new Point(w * (.40 + .24 * level), h * (.86 - .56 * level));
        var glow = At(SunAt, level);
        Func<double, Color> fade = part => Color.FromArgb((byte)(255 * part * left), glow.R, glow.G, glow.B);
        dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new GradientStop(fade(.55), 0), new GradientStop(fade(.18), .45), new GradientStop(fade(0), 1) }), null, sun, size * 5, size * 5);
        dc.DrawEllipse(lit(glow), null, sun, size, size);

        dc.DrawGeometry(lit(At(Far, level)), null, Hills(area, .66, .56, .66, .54, .64));
        dc.DrawGeometry(lit(At(Mid, level)), null, Hills(area, .70, .80, .73, .76, .62));
        dc.DrawGeometry(lit(At(Near, level)), null, Hills(area, .84, .76, .83, .86, .79));
        dc.Pop();
    }

    static Geometry Hills(Rect area, double start, double rise, double dip, double second, double end) {
        var shape = new StreamGeometry();
        using (var draw = shape.Open()) {
            Func<double, double, Point> at = (x, y) => new Point(x * area.Width, y * area.Height);
            draw.BeginFigure(at(0, start), true, true);
            draw.BezierTo(at(.14, rise), at(.30, rise), at(.46, dip), true, true);
            draw.BezierTo(at(.62, dip * 2 - rise), at(.78, second), at(1, end), true, true);
            draw.LineTo(at(1, 1.02), true, false);
            draw.LineTo(at(0, 1.02), true, false);
        }
        return shape;
    }

    // A whole day of sky from left to right, as bright as the screen will be, with a sun at each time that changes it.
    public class Day : FrameworkElement {
        readonly List<TimePoint> points;
        public Day(List<TimePoint> points) { this.points = points; }

        protected override void OnRender(DrawingContext dc) {
            double w = ActualWidth, h = ActualHeight;
            var area = new Rect(0, 0, w, h);
            var edges = points.Select(p => p.Minute).Concat(new[] { 0, 1440 }).Distinct().OrderBy(m => m).ToList();
            Func<Color[], Brush> across = colours => {
                var stops = new GradientStopCollection();
                for (int i = 0; i + 1 < edges.Count; i++) {
                    var due = Automatic.Due(points, edges[i]);
                    var colour = At(colours, due == null ? 0.6 : due.Level / 100.0);
                    double blend = Math.Min(35, (edges[i + 1] - edges[i]) / 2.0);
                    stops.Add(new GradientStop(colour, (edges[i] + (i == 0 ? 0 : blend)) / 1440));
                    stops.Add(new GradientStop(colour, (edges[i + 1] - (i + 2 == edges.Count ? 0 : blend)) / 1440));
                }
                return new LinearGradientBrush(stops, 0);
            };
            dc.PushClip(new RectangleGeometry(area, 12, 12));
            dc.DrawRectangle(across(Top), null, area);
            dc.PushOpacityMask(new LinearGradientBrush(Colors.Transparent, Colors.White, 90));
            dc.DrawRectangle(across(Low), null, area);
            dc.Pop();
            foreach (var p in points) dc.DrawEllipse(new SolidColorBrush(At(SunAt, p.Level / 100.0)), null, new Point(p.Minute * w / 1440, h * (.84 - .62 * p.Level / 100.0)), 9, 9);
            dc.DrawGeometry(across(Near), null, Hills(area, .88, .80, .92, .84, .90));
            dc.Pop();
        }
    }
}

public static class Art {
    public static Drawing.Bitmap Sun(int size, Drawing.Color colour) {
        var picture = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(picture))
        using (var pen = new Drawing.Pen(colour, size / 11f) { StartCap = Drawing.Drawing2D.LineCap.Round, EndCap = Drawing.Drawing2D.LineCap.Round }) {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float middle = size / 2f, disc = size * .19f;
            g.DrawEllipse(pen, middle - disc, middle - disc, disc * 2, disc * 2);
            for (int i = 0; i < 8; i++) {
                double angle = i * Math.PI / 4;
                float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
                g.DrawLine(pen, middle + x * size * .36f, middle + y * size * .36f, middle + x * size * .43f, middle + y * size * .43f);
            }
        }
        return picture;
    }

    // The same monitor and landscape as in the window.
    public static Drawing.Bitmap Logo(int size) {
        var picture = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(picture)) {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 64f, size / 64f);
            using (var body = Fill("#2B3642")) {
                g.FillRectangle(body, 27, 46, 10, 9);
                g.FillPath(body, Rounded(18, 53, 28, 5, 2.5f));
                g.FillPath(body, Rounded(2, 7, 60, 41, 6));
            }
            g.SetClip(Rounded(6, 11, 52, 33, 3));
            using (var sky = Fill("#BFE1F6")) g.FillRectangle(sky, 6, 11, 52, 33);
            using (var sun = Fill("#FFC44D")) g.FillEllipse(sun, 30, 16, 16, 16);
            using (var hill = Fill("#5FA886")) g.FillEllipse(hill, -14, 31, 62, 34);
            using (var hill = Fill("#3E7F6A")) g.FillEllipse(hill, 22, 35, 62, 34);
        }
        return picture;
    }
    static Drawing.SolidBrush Fill(string colour) { return new Drawing.SolidBrush(Drawing.ColorTranslator.FromHtml(colour)); }
    static Drawing.Drawing2D.GraphicsPath Rounded(float x, float y, float w, float h, float r) {
        var path = new Drawing.Drawing2D.GraphicsPath();
        path.AddArc(x, y, r * 2, r * 2, 180, 90);
        path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
        path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        return path;
    }

    static byte[] Png(Drawing.Bitmap picture) {
        using (picture) using (var stream = new MemoryStream()) { picture.Save(stream, Drawing.Imaging.ImageFormat.Png); return stream.ToArray(); }
    }
    public static ImageSource WindowIcon() {
        return BitmapFrame.Create(new MemoryStream(Png(Logo(64))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }
    public static void SaveIcon(string path) {
        var sizes = new[] { 16, 24, 32, 48, 256 };
        var pictures = sizes.Select(s => Png(Logo(s))).ToArray();
        using (var file = new BinaryWriter(File.Create(path))) {
            file.Write((short)0); file.Write((short)1); file.Write((short)sizes.Length);
            int start = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) {
                file.Write((byte)sizes[i]); file.Write((byte)sizes[i]);  // 256 is stored as 0
                file.Write((short)0); file.Write((short)1); file.Write((short)32);
                file.Write(pictures[i].Length); file.Write(start);
                start += pictures[i].Length;
            }
            foreach (var picture in pictures) file.Write(picture);
        }
    }
}

}
