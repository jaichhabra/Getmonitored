// The tray panel, the main window and its question box.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Getmonitored {

// Connects controls to features while they are on screen.
public class Links {
    readonly List<KeyValuePair<Feature, Action>> all = new List<KeyValuePair<Feature, Action>>();
    public void Add(Feature feature, Action show) { feature.Changed += show; all.Add(new KeyValuePair<Feature, Action>(feature, show)); }
    public void Clear() { foreach (var link in all) link.Key.Changed -= link.Value; all.Clear(); }
}

public static class Ui {
    public static TextBlock Text(string text, string brush = "Ink", double size = 14) {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }
    public static TextBlock Heading(string text) {
        var block = Text(text);
        block.FontWeight = FontWeights.SemiBold;
        return block;
    }
    public static T Gap<T>(T element, double left, double top, double right, double bottom) where T : FrameworkElement {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }
    public static StackPanel Stack(params UIElement[] children) {
        var panel = new StackPanel();
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
    public static StackPanel Line(params UIElement[] children) {
        var panel = Stack(children);
        panel.Orientation = Orientation.Horizontal;
        return panel;
    }
    // A titled panel with a line between its rows, and perhaps a note underneath.
    public static FrameworkElement Group(string title, string note, params UIElement[] rows) {
        var list = new StackPanel();
        foreach (var row in rows) {
            if (list.Children.Count > 0) {
                var line = new Border { Height = 1, Margin = new Thickness(14, 0, 0, 0) };
                line.SetResourceReference(Border.BackgroundProperty, "Line");
                list.Children.Add(line);
            }
            list.Children.Add(row);
        }
        var panel = new Border { CornerRadius = new CornerRadius(12), Child = list };
        panel.SetResourceReference(Border.BackgroundProperty, "Field");
        var group = title == null ? Stack(panel) : Stack(Gap(Heading(title), 14, 0, 14, 7), panel);
        if (note != null) group.Children.Add(Gap(Text(note, "Muted", 12.5), 14, 7, 14, 0));
        return Gap(group, 0, 0, 0, 20);
    }

    public static Button Button(string text, Action click, string style = null) {
        var button = new Button { Content = text };
        if (style != null) button.SetResourceReference(FrameworkElement.StyleProperty, style);
        button.Click += (s, e) => click();
        return button;
    }
    public static Button IconButton(string glyph, string name, Action click) {
        var button = Button(glyph, click, "Icon");
        button.ToolTip = name;
        AutomationProperties.SetName(button, name);
        return button;
    }
    public static Button RowButton(string text, Action click, string brush = "Pick") {
        var button = Button(text, click, "Row");
        button.SetResourceReference(Control.ForegroundProperty, brush);
        return button;
    }
    public static CheckBox Toggle(string label, bool on, Action<bool> set) {
        var toggle = new CheckBox { Content = Text(label), IsChecked = on };
        AutomationProperties.SetName(toggle, label);
        toggle.Checked += (s, e) => set(true);
        toggle.Unchecked += (s, e) => set(false);
        return toggle;
    }

    // "show" puts a value on the slider without counting as a change by the user.
    public static Slider Bar(string name, string brush, double max, double step, uint start, Action<uint> set, out Action<uint> show, double min = 0) {
        var slider = new Slider { Minimum = min / step, Maximum = max / step, LargeChange = Math.Ceiling(10 / step), SmallChange = 1 };
        if (brush != null) slider.SetResourceReference(Control.ForegroundProperty, brush);
        AutomationProperties.SetName(slider, name);
        bool showing = false;
        slider.ValueChanged += (s, e) => { if (!showing) set((uint)Math.Round(slider.Value * step)); };
        // Pressing anywhere on the line moves the handle there, and this lets the same press go on to drag it.
        slider.Loaded += (s, e) => {
            var track = slider.Template.FindName("PART_Track", slider) as Track;
            if (track == null || track.Tag != null) return;
            track.Tag = "ready";
            track.Thumb.MouseEnter += (thumb, m) => {
                if (m.LeftButton != MouseButtonState.Pressed || Mouse.Captured != null) return;
                track.Thumb.RaiseEvent(new MouseButtonEventArgs(m.MouseDevice, m.Timestamp, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            };
        };
        show = value => { showing = true; slider.Value = value / step; showing = false; };
        show(start);
        return slider;
    }
    // The same with its label and value above it, as a row.
    public static FrameworkElement Slider(string label, string brush, double max, double step, uint start, Func<uint, string> format, Action<uint> set, out Action<uint> show, double min = 0) {
        var number = Text(format(start), "Muted");
        number.HorizontalAlignment = HorizontalAlignment.Right;
        Action<uint> move;
        var slider = Bar(label, brush, max, step, start, v => { number.Text = format(v); set(v); }, out move, min);
        show = v => { number.Text = format(v); move(v); };
        var line = new Grid();
        line.Children.Add(Text(label));
        line.Children.Add(number);
        return Gap(Stack(line, slider), 14, 9, 14, 5);
    }
    public static FrameworkElement Slider(Feature feature, string brush, Links links, Action<uint> set) {
        Action<uint> show;
        var slider = Slider(feature.Name, brush, feature.Max, feature.Step, feature.Value, v => v.ToString(), set, out show);
        links.Add(feature, () => show(feature.Value));
        return slider;
    }

    static TextBlock OnSky(string text, double size) {
        return new TextBlock { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    }
    // The monitor as a landscape, with its name, brightness and power button.
    public static FrameworkElement Sky(Display display, Links links, bool small, Action<uint> set) {
        var scene = new Scene(display);
        var picture = new Grid { Height = small ? 112 : 236 };
        picture.Children.Add(scene);
        var name = OnSky(display.Name, small ? 14 : 15);
        var level = OnSky("", small ? 14 : 54);
        if (!small) level.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");

        var head = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Margin = small ? new Thickness(14, 9, 9, 0) : new Thickness(20, 14, 14, 0), MinHeight = 34 };
        var glyph = new TextBlock { Text = "\uE7E8", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        var words = new TextBlock { Margin = new Thickness(8, 0, 0, 1) };
        var power = Button("", () => { if (display.IsOff) Hub.TurnOn(display); else App.TurnOff(display); }, "OnSky");
        power.Content = small ? (UIElement)glyph : Line(glyph, words);
        if (!small) power.Padding = new Thickness(13, 0, 15, 0);
        if (display.CanTurnOff || Hub.Displays.Count == 1) { DockPanel.SetDock(power, Dock.Right); head.Children.Add(power); }
        if (small) { DockPanel.SetDock(level, Dock.Right); level.Margin = new Thickness(10, 0, 10, 0); head.Children.Add(level); }
        head.Children.Add(name);
        picture.Children.Add(head);
        if (!small) picture.Children.Add(Gap(level, 18, 44, 0, 0));
        level.VerticalAlignment = small ? VerticalAlignment.Center : VerticalAlignment.Top;

        Slider bar = null;
        Action<uint> move = null;
        if (display.Brightness != null) {
            bar = Bar(small ? display.Name : "Brightness", null, 100, 1, display.Brightness.Value, set, out move);
            bar.SetResourceReference(FrameworkElement.StyleProperty, "Fat");
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            picture.Children.Add(small ? Gap(bar, 12, 0, 12, 12) : Gap(bar, 16, 0, 16, 16));
            if (small) picture.MouseWheel += (s, e) => { bar.Value += Math.Sign(e.Delta) * 5; e.Handled = true; };
        } else if (small) picture.Children.Add(new TextBlock { Text = "Can't be adjusted from here", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 14, 14) });

        Action show = () => {
            level.Text = display.IsOff ? "Off" : display.Brightness == null ? "" : display.Brightness.Value + "%";
            words.Text = display.IsOff ? "Turn on" : "Turn off";
            power.ToolTip = display.IsOff ? "Turn on" : Hub.Displays.Count(d => !d.IsOff) == 1 ? "Turn off until you move the mouse or press a key" : "Turn off";
            AutomationProperties.SetName(power, words.Text + (small ? " " + display.Name : ""));
            if (bar != null) { move(display.Brightness.Value); bar.IsEnabled = !display.IsOff; bar.Opacity = display.IsOff ? 0.35 : 1; }
        };
        show();
        foreach (var feature in display.Features) links.Add(feature, () => { show(); scene.Show(); });
        scene.Show(0);
        if (!small) scene.Loaded += (s, e) => scene.Rise();
        return picture;
    }

    public static ComboBox List(string name, IEnumerable<string> choices, int selected, Action<int> set) {
        var list = new ComboBox { ItemsSource = choices.ToList(), SelectedIndex = selected };
        AutomationProperties.SetName(list, name);
        list.SelectionChanged += (s, e) => { if (list.Tag == null && list.SelectedIndex >= 0) set(list.SelectedIndex); };
        // A closed list changes when the mouse wheel passes over it. Scroll the page instead.
        list.PreviewMouseWheel += (s, e) => {
            if (list.IsDropDownOpen) return;
            e.Handled = true;
            ((UIElement)list.Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        };
        return list;
    }
    public static void Select(ComboBox list, int index) { list.Tag = "showing"; list.SelectedIndex = index; list.Tag = null; }
    public static FrameworkElement Field(string label, FrameworkElement control) {
        var row = new DockPanel { Margin = new Thickness(14, 5, 6, 5), MinHeight = 34 };
        var name = Text(label);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.TextWrapping = TextWrapping.NoWrap;
        DockPanel.SetDock(name, Dock.Left);
        row.Children.Add(name);
        control.HorizontalAlignment = HorizontalAlignment.Right;
        row.Children.Add(control);
        return row;
    }
}

public class Flyout : Window {
    readonly Links links = new Links();
    readonly DispatcherTimer brief = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
    int hiddenAt = Environment.TickCount - 10000;

    public Flyout() {
        Title = "Getmonitored brightness";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        Width = 340; SizeToContent = SizeToContent.Height;
        Deactivated += (s, e) => Hide();
        SizeChanged += (s, e) => Place();
        PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };
        Closing += (s, e) => { e.Cancel = true; Hide(); };
        IsVisibleChanged += (s, e) => { if (IsVisible) return; hiddenAt = Environment.TickCount; links.Clear(); Content = null; App.RestSoon(); };
        brief.Tick += (s, e) => { if (IsActive) brief.Stop(); else if (!IsMouseOver) { brief.Stop(); Hide(); } };
        Hub.DisplaysChanged += () => { if (IsVisible) Build(); };
    }

    // Clicking the tray icon takes focus away and so already hides an open panel. That click must not open it again.
    public void Toggle() {
        if (IsVisible) Hide();
        else if (Environment.TickCount - hiddenAt > 300) Open(true);
    }
    public void ShowBriefly() {
        if (IsActive) return;
        brief.Stop(); brief.Start();
        if (!IsVisible) Open(false);
    }

    void Open(bool focus) {
        Theme.Apply(this);
        Build();
        ShowActivated = focus;
        Show();
        Place();
        if (!focus) return;
        brief.Stop();
        Activate();
        Hub.Refresh(Hub.Displays.SelectMany(d => d.Features).Where(f => f.Code == Feature.Brightness || f.Code == Feature.Power));
    }
    void Place() {
        var area = SystemParameters.WorkArea;
        // A taskbar that hides itself takes no room from the work area, but is there when its icon is clicked.
        double bottom = Math.Min(area.Bottom, SystemParameters.PrimaryScreenHeight - App.BottomTaskbarHeight(this));
        Left = area.Right - ActualWidth - 12;
        Top = area.Top > 0 ? area.Top + 12 : bottom - ActualHeight - 12;
    }

    void Build() {
        links.Clear();
        var page = new StackPanel { Margin = new Thickness(12, 12, 12, 8) };
        foreach (var each in Hub.Displays) {
            var display = each;
            page.Children.Add(Ui.Gap(Ui.Sky(display, links, true, v => {
                foreach (var d in Hub.Displays) if (d.Brightness != null && (d == display || App.Settings.Linked)) Hub.Set(d.Brightness, v);
            }), 0, 0, 0, 8));
        }
        if (Hub.Displays.Count == 0) page.Children.Add(Ui.Gap(Ui.Text(Hub.Searching ? "Looking for your monitors…" : "No monitors found.", "Muted"), 8, 6, 8, 10));

        var actions = new DockPanel { LastChildFill = false };
        var open = Ui.IconButton("\uE713", "All settings", App.OpenWindow);
        DockPanel.SetDock(open, Dock.Right);
        actions.Children.Add(open);
        if (Hub.Displays.Count > 1) {
            var off = Ui.IconButton("\uE7E8", "Turn all screens off until you move the mouse or press a key", App.TurnScreensOff);
            DockPanel.SetDock(off, Dock.Right);
            actions.Children.Add(off);
        }
        if (Hub.Displays.Count(d => d.Brightness != null) > 1) {
            var link = Ui.Toggle("Move together", App.Settings.Linked, on => { App.Settings.Linked = on; App.Settings.Save(); });
            actions.Children.Add(Ui.Gap(link, 8, 0, 0, 0));
        }
        page.Children.Add(actions);
        Content = page;
    }
}

public class MainWindow : Window {
    readonly Links links = new Links();
    readonly StackPanel tabs = new StackPanel { Margin = new Thickness(8) };
    readonly Border body = new Border { Padding = new Thickness(20, 8, 20, 4) };
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly DockPanel problem = new DockPanel { Margin = new Thickness(34, 8, 20, 6), Visibility = Visibility.Collapsed };
    string current;

    public MainWindow() {
        Title = "Getmonitored";
        Icon = Art.WindowIcon();
        Width = 940; Height = 760; MinWidth = 860; MinHeight = 380;
        MaxHeight = Math.Max(380, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Theme.Apply(this);

        var again = Ui.Button("Look again", LookAgain);
        DockPanel.SetDock(again, Dock.Right);
        problem.Children.Add(again);
        problem.Children.Add(new TextBlock());

        var side = new Border { Width = 226, CornerRadius = new CornerRadius(14), Margin = new Thickness(12, 8, 0, 12), Child = tabs };
        side.SetResourceReference(Border.BackgroundProperty, "Side");
        var layout = new DockPanel();
        DockPanel.SetDock(side, Dock.Left);
        DockPanel.SetDock(problem, Dock.Top);
        layout.Children.Add(side);
        layout.Children.Add(problem);
        scroll.Content = body;
        layout.Children.Add(scroll);
        Content = layout;

        Action rebuild = BuildTabs;
        Action<Display> complain = d => Say(d.IsOff ? d.Name + " didn't turn on. Press its power button, or unplug it and plug it back in." : d.Name + " didn't respond. Check that it's switched on, then look again.");
        Hub.DisplaysChanged += rebuild;
        Hub.NotResponding += complain;
        Closed += (s, e) => { Hub.DisplaysChanged -= rebuild; Hub.NotResponding -= complain; links.Clear(); App.RegisterShortcuts(); };
        BuildTabs();
        Hub.Refresh(Hub.Displays.SelectMany(d => d.Features));
    }

    void Say(string text) {
        problem.Children.RemoveAt(1);
        var message = Ui.Text(text, "Danger");
        message.VerticalAlignment = VerticalAlignment.Center;
        problem.Children.Add(message);
        problem.Visibility = Visibility.Visible;
    }
    void LookAgain() { problem.Visibility = Visibility.Collapsed; Hub.Searching = true; Hub.Search(true); if (Hub.Displays.Count == 0) BuildTabs(); }

    void BuildTabs() {
        tabs.Children.Clear();
        var pages = new List<Tuple<string, string, string, Action>>();  // name, icon, colour of the icon's tile, what it shows
        foreach (var each in Hub.Displays) { var display = each; pages.Add(Tuple.Create(display.Name, display.IsPanel ? "\uE7F8" : "\uE7F4", "#0A7AFF", new Action(() => ShowDisplay(display)))); }
        if (pages.Count == 0) pages.Add(Tuple.Create("Monitors", "\uE7F4", "#0A7AFF", new Action(ShowNothing)));
        pages.Add(Tuple.Create("Automatic", "\uE823", "#5856D6", new Action(ShowAutomatic)));
        pages.Add(Tuple.Create("Shortcuts", "\uE765", "#E8710A", new Action(ShowShortcuts)));
        pages.Add(Tuple.Create("App", "\uE713", "#7C7C82", new Action(ShowApp)));
        if (pages.All(p => p.Item1 != current)) current = pages[0].Item1;
        foreach (var each in pages) {
            var page = each;
            var icon = new TextBlock { Text = page.Item2, FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
            var tile = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(page.Item3)), Child = icon };
            var row = new DockPanel();
            row.Children.Add(tile);
            row.Children.Add(new TextBlock { Text = page.Item1, Margin = new Thickness(9, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var tab = new RadioButton { Content = row, GroupName = "tabs" };
            AutomationProperties.SetName(tab, page.Item1);
            tab.SetResourceReference(StyleProperty, "Tab");
            tab.Checked += (s, e) => { current = page.Item1; links.Clear(); page.Item4(); scroll.ScrollToTop(); };
            tabs.Children.Add(tab);
            if (page.Item1 == current) tab.IsChecked = true;
        }
    }

    static Grid Columns(UIElement left, UIElement right) {
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(16), new GridLength(1, GridUnitType.Star) }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    void ShowNothing() {
        body.Child = Hub.Searching ? (UIElement)Ui.Gap(Ui.Text("Looking for your monitors…", "Muted"), 14, 8, 14, 0) :
            Ui.Group("No monitors found", "Check that your monitor is on and plugged in, then look again.", Ui.RowButton("Look again", LookAgain));
    }

    void ShowDisplay(Display display) {
        var sky = Ui.Gap(Ui.Sky(display, links, false, v => Hub.Set(display.Brightness, v)), 0, 0, 0, 18);
        if (display.Features.Count == 0) {
            body.Child = Ui.Stack(sky, Ui.Group("This monitor isn't taking commands",
                "Open the monitor's own menu and turn on DDC/CI, which is often under Setup or System. Then look again.\n\nSome docks, adapters and TVs don't pass commands through. If yours is connected through one, try a direct cable.",
                Ui.RowButton("Look again", LookAgain)));
            return;
        }

        var left = Ui.Stack();
        var right = Ui.Stack();
        foreach (var group in display.Features.Where(f => f.Code != Feature.Brightness && f.Code != Feature.Power).GroupBy(f => f.Group)) {
            var rows = group.Select(feature => feature.Options != null ? OptionList(feature) : Ui.Slider(feature,
                feature.Name.StartsWith("Red") ? "Red" : feature.Name.StartsWith("Green") ? "Green" : feature.Name.StartsWith("Blue") ? "Blue" : "Fill", links, v => Hub.Set(feature, v)));
            (group.Key == "Picture" || group.Key == "Sound" ? left : right).Children.Add(Ui.Group(group.Key, null, rows.ToArray()));
        }
        if (Hub.Displays.Count(d => d.Brightness != null) > 1 && display.Brightness != null) left.Children.Add(RangeSection(display));

        var resets = new List<UIElement>();
        Action<byte, string, string, string> reset = (code, name, question, brush) => {
            if (display.Codes.Contains(code)) resets.Add(Ui.RowButton(name, () => { if (new Question(this, name + "?", question, "Reset").Ask()) Hub.Send(display, code, 1); }, brush));
        };
        reset(0x05, "Reset picture", "Brightness and contrast go back to how the monitor came.", "Pick");
        reset(0x08, "Reset colour", "Colour settings go back to how the monitor came.", "Pick");
        reset(0x04, "Reset everything", "Every setting in the monitor goes back to how it came, including ones not shown here. This can't be undone.", "Danger");
        if (resets.Count > 0) left.Children.Add(Ui.Group("Reset", null, resets.ToArray()));
        if (display.IsPanel) right.Children.Add(Ui.Gap(Ui.Text("Brightness is the only setting Windows lets apps change on a laptop's own screen.", "Muted"), 14, 0, 14, 0));
        body.Child = Ui.Stack(sky, Columns(left, right));
    }

    FrameworkElement OptionList(Feature feature) {
        Func<int> index = () => feature.Options.FindIndex(o => o.Key == feature.Value);
        ComboBox list = null;
        list = Ui.List(feature.Name, feature.Options.Select(o => o.Value), index(), i => {
            if (feature.Code != Feature.Input) { Hub.Set(feature, feature.Options[i].Key); return; }
            Dispatcher.BeginInvoke(new Action(() => { SwitchInput(feature, feature.Options[i]); Ui.Select(list, index()); }));  // once the list has closed
        });
        links.Add(feature, () => Ui.Select(list, index()));
        return Ui.Field(feature.Name, list);
    }

    // Someone without working monitor buttons could be stuck on an empty input, so by default it comes back by itself.
    void SwitchInput(Feature input, KeyValuePair<uint, string> wanted) {
        if (wanted.Key == input.Value) return;
        var ask = new Question(this, "Switch to " + wanted.Value + "?",
            "This PC's picture will leave the monitor. If nothing is plugged in there, the screen will be blank.", "Switch", "Try to come back after 15 seconds unless I choose to stay");
        if (!ask.Ask()) return;
        uint before = input.Value;
        string id = input.Display.Id;
        Hub.Set(input, wanted.Key);
        if (!ask.Ticked) return;
        if (new Question(this, "Stay on " + wanted.Value + "?", "Going back to this PC in {0} seconds.", "Stay", null, 15, "Go back now").Ask()) return;
        // Windows may have noticed the monitor leave and come back meanwhile, so find it again.
        var display = Hub.Displays.FirstOrDefault(d => d.Id == id);
        Hub.Set(display != null && display.Get(Feature.Input) != null ? display.Get(Feature.Input) : input, before);
    }

    UIElement RangeSection(Display display) {
        Range range;
        if (!App.Settings.Ranges.TryGetValue(display.Id, out range)) range = display.Range;
        Action save = () => { display.Range = range; App.Settings.Ranges[display.Id] = range; App.Settings.Clean().Save(); };
        Action<uint> showLow = null, showHigh = null;
        var low = Ui.Slider("Real brightness at 0", "Sun", 90, 1, (uint)range.Low, v => v + "%", v => { range.Low = (int)v; save(); showHigh((uint)range.High); Hub.Set(display.Brightness, 0); }, out showLow);
        var high = Ui.Slider("Real brightness at 100", "Sun", 100, 1, (uint)range.High, v => v + "%", v => { range.High = (int)v; save(); showHigh((uint)range.High); Hub.Set(display.Brightness, 100); }, out showHigh, 10);
        return Ui.Group("Match your other screens", "Adjust until this screen looks as bright as the others at the same level.", low, high);
    }

    void ShowAutomatic() {
        var settings = App.Settings;
        var byTime = new Border();
        var day = new Scene.Day(settings.Schedule) { Height = 120, Opacity = settings.ScheduleOn ? 1 : 0.45 };
        Action list = null;
        list = () => {
            var rows = new List<UIElement> { Ui.Gap(Ui.Toggle("Change brightness through the day", settings.ScheduleOn, on => { settings.ScheduleOn = on; day.Opacity = on ? 1 : 0.45; settings.Save(); }), 14, 9, 14, 9) };
            foreach (var each in settings.Schedule.OrderBy(p => p.Minute)) {
                var point = each;
                var time = new TextBox { Text = Clock(point.Minute), Width = 62, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(time, "Time");
                Action read = () => {
                    DateTime typed;
                    if (DateTime.TryParse(time.Text, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out typed) && (int)typed.TimeOfDay.TotalMinutes != point.Minute) {
                        point.Minute = (int)typed.TimeOfDay.TotalMinutes;
                        settings.Save();
                        list();
                    } else time.Text = Clock(point.Minute);
                };
                time.LostKeyboardFocus += (s, e) => read();
                time.KeyDown += (s, e) => { if (e.Key == Key.Enter) read(); };
                var number = Ui.Text(point.Level + "%", "Muted");
                number.Width = 42; number.TextAlignment = TextAlignment.Right; number.VerticalAlignment = VerticalAlignment.Center;
                Action<uint> show;
                var level = Ui.Gap(Ui.Bar("Brightness from " + Clock(point.Minute), "Sun", 100, 1, (uint)point.Level, v => { point.Level = (int)v; number.Text = v + "%"; settings.Save(); day.InvalidateVisual(); }, out show), 12, 0, 0, 0);
                var remove = Ui.IconButton("\uE711", "Remove " + Clock(point.Minute), () => { settings.Schedule.Remove(point); settings.Save(); list(); });
                remove.FontSize = 11;
                var row = new DockPanel { Margin = new Thickness(14, 6, 6, 6) };
                DockPanel.SetDock(time, Dock.Left);
                DockPanel.SetDock(remove, Dock.Right);
                DockPanel.SetDock(number, Dock.Right);
                row.Children.Add(time); row.Children.Add(remove); row.Children.Add(number); row.Children.Add(level);
                rows.Add(row);
            }
            rows.Add(Ui.RowButton("Add a time", () => {
                int minute = Enumerable.Range(0, 24).Select(h => (12 + h) % 24 * 60).FirstOrDefault(m => settings.Schedule.All(p => p.Minute != m));
                settings.Schedule.Add(new TimePoint { Minute = minute, Level = 60 });
                settings.Save();
                list();
            }));
            byTime.Child = Ui.Group("By time of day", null, rows.ToArray());
            day.InvalidateVisual();
        };
        list();
        var hours = new Grid { Margin = new Thickness(2, 5, 2, 18) };
        for (int i = 0; i < 5; i++) {
            hours.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 4 ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            var hour = Ui.Text(i == 4 ? "24:00" : Clock(i * 360), "Muted", 12);
            Grid.SetColumn(hour, i);
            hours.Children.Add(hour);
        }

        Action<uint> unused;
        var away = Ui.Group("When you're away", "Your brightness comes back when you touch the mouse or keyboard. Videos and calls keep the screen bright.",
            Ui.Gap(Ui.Toggle("Dim when the PC isn't being used", settings.IdleOn, on => { settings.IdleOn = on; settings.Save(); }), 14, 9, 14, 9),
            Ui.Slider("Wait", "Fill", 60, 1, (uint)settings.IdleMinutes, v => v == 1 ? "1 minute" : v + " minutes", v => { settings.IdleMinutes = (int)v; settings.Save(); }, out unused, 1),
            Ui.Slider("Dim to", "Sun", 100, 1, (uint)settings.IdleLevel, v => v + "%", v => { settings.IdleLevel = (int)v; settings.Save(); }, out unused));
        body.Child = Ui.Stack(day, hours, Columns(byTime, away));
    }
    static string Clock(int minute) { return (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00"); }

    void ShowShortcuts() {
        var settings = App.Settings;
        var host = new Border();
        Action list = null;
        Action changed = () => { settings.Save(); App.RegisterShortcuts(); list(); };
        list = () => {
            var rows = new List<UIElement>();
            foreach (var each in settings.Shortcuts.ToList()) {
                var shortcut = each;
                var keys = new TextBox { Text = shortcut.KeyText == "" ? "Press keys" : shortcut.KeyText, Width = 176, IsReadOnly = true, IsReadOnlyCaretVisible = false };
                AutomationProperties.SetName(keys, "Keys");
                keys.GotKeyboardFocus += (s, e) => { App.UnregisterShortcuts(); keys.Text = "Press keys"; };
                keys.LostKeyboardFocus += (s, e) => { keys.Text = shortcut.KeyText == "" ? "Press keys" : shortcut.KeyText; App.RegisterShortcuts(); };
                keys.PreviewKeyDown += (s, e) => {
                    var key = e.Key == Key.System ? e.SystemKey : e.Key;
                    var held = Keyboard.Modifiers;
                    if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) held |= ModifierKeys.Windows;  // WPF leaves this one out
                    if (key == Key.Tab && (held == ModifierKeys.None || held == ModifierKeys.Shift)) return;  // still moves between controls
                    e.Handled = true;
                    if (new[] { Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift, Key.LWin, Key.RWin }.Contains(key)) return;
                    bool functionKey = key >= Key.F1 && key <= Key.F24;
                    if (!functionKey && (held & ~ModifierKeys.Shift) == 0) { keys.Text = "Add Ctrl, Alt or Win"; return; }  // or ordinary typing would trigger it
                    shortcut.Modifiers = held;
                    shortcut.Key = key;
                    changed();
                };
                var row = Ui.Line(keys);
                var actions = new[] { "up", "down", "set" };
                Action<ComboBox, double> place = (box, width) => { box.Width = width; row.Children.Add(Ui.Gap(box, 4, 0, 0, 0)); };
                place(Ui.List("What it does", new[] { "Brighter by", "Dimmer by", "Set to" }, Array.IndexOf(actions, shortcut.Action), i => { shortcut.Action = actions[i]; changed(); }), 122);
                var amounts = (shortcut.Action == "set" ? Enumerable.Range(0, 11).Select(n => n * 10) : new[] { 1, 5, 10, 20, 25, 50 }).Union(new[] { shortcut.Amount }).OrderBy(n => n).ToList();
                place(Ui.List("Amount", amounts.Select(n => n + "%"), amounts.IndexOf(shortcut.Amount), i => { shortcut.Amount = amounts[i]; changed(); }), 78);
                var lit = Hub.Displays.Where(d => d.Brightness != null).ToList();
                if (lit.Count > 1 || shortcut.Display != "") {
                    var ids = new[] { "" }.Concat(lit.Select(d => d.Id)).Union(new[] { shortcut.Display }).ToList();
                    place(Ui.List("Which screen", ids.Select(id => id == "" ? "All screens" : lit.Where(d => d.Id == id).Select(d => d.Name).FirstOrDefault() ?? "Not connected"), ids.IndexOf(shortcut.Display), i => { shortcut.Display = ids[i]; changed(); }), 154);
                }
                var remove = Ui.IconButton("\uE711", "Remove shortcut", () => { settings.Shortcuts.Remove(shortcut); changed(); });
                remove.FontSize = 11;
                row.Children.Add(Ui.Gap(remove, 4, 0, 0, 0));
                var whole = Ui.Gap(Ui.Stack(row), 14, 7, 6, 7);
                if (App.TakenShortcuts.Contains(shortcut)) whole.Children.Add(Ui.Gap(Ui.Text("Windows or another app is already using " + shortcut.KeyText + ". Choose different keys.", "Danger", 13), 0, 5, 0, 2));
                rows.Add(whole);
            }
            rows.Add(Ui.RowButton("Add a shortcut", () => { settings.Shortcuts.Add(new Shortcut()); changed(); }));
            host.Child = Ui.Group("Change brightness from any app", settings.Shortcuts.Count == 0 ? "Add a shortcut, then press the keys you want to use." :
                "Click the keys, then press new ones. If nothing happens, Windows keeps those keys for itself.", rows.ToArray());
        };
        list();
        body.Child = host;
    }

    void ShowApp() {
        var looks = new[] { "windows", "light", "dark" };
        var look = Ui.List("Appearance", new[] { "Match Windows", "Light", "Dark" }, Math.Max(0, Array.IndexOf(looks, App.Settings.Appearance)), i => { App.Settings.Appearance = looks[i]; App.Settings.Save(); Theme.Apply(this); });
        body.Child = Columns(
            Ui.Group("General", null,
                Ui.Gap(Ui.Toggle("Start with Windows", App.StartsWithWindows, on => App.StartsWithWindows = on), 14, 9, 14, 9),
                Ui.Field("Appearance", look)),
            Ui.Stack(Ui.Group("Something missing?", "Look again if you've just plugged in a monitor, or changed something with its own buttons.", Ui.RowButton("Look again", LookAgain)),
                Ui.Group(null, null, Ui.RowButton("Quit Getmonitored", () => Application.Current.Shutdown(), "Danger"))));
    }
}

public class Question : Window {
    readonly CheckBox tick;
    bool answer;
    public bool Ticked { get { return tick != null && tick.IsChecked == true; } }

    public Question(Window owner, string title, string text, string yes, string option = null, int seconds = 0, string no = "Cancel") {
        Owner = owner; Icon = owner.Icon; Title = title; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Width = 340; SizeToContent = SizeToContent.Height;
        Theme.Apply(this);
        MouseLeftButtonDown += (s, e) => DragMove();

        var heading = Ui.Gap(Ui.Heading(title), 0, 12, 0, 6);
        heading.FontSize = 15;
        var words = Ui.Gap(Ui.Text(string.Format(text, seconds), "Muted", 13), 0, 0, 0, 18);
        heading.TextAlignment = words.TextAlignment = TextAlignment.Center;
        var page = Ui.Gap(Ui.Stack(new Image { Source = Icon, Width = 60, Height = 60 }, heading, words), 22, 20, 22, 20);
        if (option != null) {
            var label = Ui.Text(option, "Ink", 13);
            tick = Ui.Gap(Ui.Toggle(option, true, on => { }), 0, 0, 0, 20);
            tick.Content = label;
            page.Children.Add(tick);
        }
        var cancel = Ui.Button(no, Close);
        cancel.IsCancel = true; cancel.IsDefault = true;
        var buttons = new UniformGrid { Rows = 1 };
        buttons.Children.Add(Ui.Gap(cancel, 0, 0, 5, 0));
        buttons.Children.Add(Ui.Gap(Ui.Button(yes, () => { answer = true; Close(); }, "Main"), 5, 0, 0, 0));
        page.Children.Add(buttons);
        Content = page;
        Loaded += (s, e) => cancel.Focus();

        if (seconds == 0) return;
        var countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        countdown.Tick += (s, e) => { words.Text = string.Format(text, --seconds); if (seconds <= 0) Close(); };
        Closed += (s, e) => countdown.Stop();
        countdown.Start();
    }
    public bool Ask() { ShowDialog(); return answer; }
}

}
