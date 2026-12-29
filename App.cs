// Start-up, tray icon, saved settings, keyboard shortcuts and automatic brightness.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Getmonitored {

public class TimePoint { public int Minute, Level; }

public class Shortcut {
    public int HeldCode, KeyCode;  // plain numbers, because the serializer cannot read these two types back
    [ScriptIgnore] public ModifierKeys Modifiers { get { return (ModifierKeys)HeldCode; } set { HeldCode = (int)value; } }
    [ScriptIgnore] public Key Key { get { return (Key)KeyCode; } set { KeyCode = (int)value; } }
    public string Action = "up";      // up, down or set
    public int Amount = 10;
    public string Display = "";       // a display's Id, or empty for all of them
    public string KeyText {
        get {
            if (Key == Key.None) return "";
            var parts = new[] { ModifierKeys.Windows, ModifierKeys.Control, ModifierKeys.Alt, ModifierKeys.Shift }
                .Where(m => (Modifiers & m) != 0).Select(m => m == ModifierKeys.Control ? "Ctrl" : m == ModifierKeys.Windows ? "Win" : m.ToString());
            string key = Key == Key.Next ? "Page Down" : Key == Key.Prior ? "Page Up" : Key >= Key.D0 && Key <= Key.D9 ? Key.ToString().Substring(1) : Key.ToString();
            return string.Join(" + ", parts.Concat(new[] { key }));
        }
    }
}

public class Settings {
    public bool Linked, ScheduleOn, IdleOn, ToldAboutTray;
    public int IdleMinutes = 10, IdleLevel = 10;
    public string Appearance = "windows";  // or light, or dark
    public List<TimePoint> Schedule = new List<TimePoint> { new TimePoint { Minute = 8 * 60, Level = 80 }, new TimePoint { Minute = 20 * 60, Level = 30 } };
    public List<Shortcut> Shortcuts = new List<Shortcut> {
        new Shortcut { Modifiers = ModifierKeys.Control | ModifierKeys.Alt, Key = Key.PageUp, Action = "up" },
        new Shortcut { Modifiers = ModifierKeys.Control | ModifierKeys.Alt, Key = Key.PageDown, Action = "down" } };
    public Dictionary<string, Range> Ranges = new Dictionary<string, Range>();
    public Dictionary<string, string> Monitors = new Dictionary<string, string>();  // what each one supports
    public List<string> ComesBack = new List<string>();  // monitors that have turned on again when told to

    static string path;
    public static Settings Load(string folder) {
        Directory.CreateDirectory(folder);
        path = Path.Combine(folder, "settings.json");
        if (!File.Exists(path)) return new Settings();
        try {
            var saved = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings();
            return saved.Clean();
        } catch (Exception e) {
            if (!(e is ArgumentException || e is InvalidOperationException || e is FormatException)) throw;
            File.Copy(path, path + ".broken", true);  // keep what could not be read
            return new Settings();
        }
    }
    public void Save() {
        string text;
        lock (Monitors) text = new JavaScriptSerializer().Serialize(this);
        File.WriteAllText(path + ".new", text);
        if (File.Exists(path)) File.Replace(path + ".new", path, null); else File.Move(path + ".new", path);
    }

    static int Limit(int value, int low, int high) { return Math.Max(low, Math.Min(high, value)); }
    public Settings Clean() {
        Schedule = Schedule ?? new List<TimePoint>(); Shortcuts = Shortcuts ?? new List<Shortcut>(); Ranges = Ranges ?? new Dictionary<string, Range>(); Monitors = Monitors ?? new Dictionary<string, string>(); ComesBack = ComesBack ?? new List<string>();
        IdleMinutes = Limit(IdleMinutes, 1, 60); IdleLevel = Limit(IdleLevel, 0, 100);
        foreach (var point in Schedule) { point.Minute = Limit(point.Minute, 0, 24 * 60 - 1); point.Level = Limit(point.Level, 0, 100); }
        foreach (var shortcut in Shortcuts) shortcut.Amount = Limit(shortcut.Amount, 0, 100);
        foreach (var range in Ranges.Values) { range.Low = Limit(range.Low, 0, 90); range.High = Limit(range.High, range.Low + 10, 100); }
        return this;
    }
}

// Brightness by time of day, and dimming while the user is away.
public static class Automatic {
    static string applied;
    static Dictionary<string, uint> beforeIdle;
    static bool restedSinceOff;

    public static TimePoint Due(List<TimePoint> points, int minute) {
        return points.Where(p => p.Minute <= minute).OrderBy(p => p.Minute).LastOrDefault() ?? points.OrderBy(p => p.Minute).LastOrDefault();
    }

    public static void Tick(Settings settings, DateTime now, double idleSeconds, bool videoPlaying) {
        // With every screen off there is no button to see, so touching the mouse or keyboard turns them on. The click that turned them off does not count.
        if (Hub.Displays.Count == 0 || Hub.Displays.Any(d => !d.IsOff)) restedSinceOff = false;
        else if (idleSeconds >= 2) restedSinceOff = true;
        else if (restedSinceOff) foreach (var d in Hub.Displays) Hub.TurnOn(d);

        var lit = Hub.Displays.Where(d => d.Brightness != null).ToList();
        if (lit.Count == 0) return;

        bool away = settings.IdleOn && idleSeconds >= settings.IdleMinutes * 60;
        if (beforeIdle != null && !away) Restore();
        if (beforeIdle == null && away && !videoPlaying) {
            beforeIdle = lit.ToDictionary(d => d.Id, d => d.Brightness.Value);
            foreach (var d in lit) Hub.Set(d.Brightness, Math.Min(d.Brightness.Value, (uint)settings.IdleLevel));
        }

        int minute = now.Hour * 60 + now.Minute;
        var due = settings.ScheduleOn ? Due(settings.Schedule, minute) : null;
        if (due == null) { applied = null; return; }
        // The date makes the same time count again tomorrow. In between, the user's own changes are left alone.
        string key = (due.Minute <= minute ? now.Date : now.Date.AddDays(-1)).ToString("yyyyMMdd") + " " + due.Minute + " " + due.Level;
        if (key == applied) return;
        applied = key;
        foreach (var d in lit) {
            if (beforeIdle != null) beforeIdle[d.Id] = (uint)due.Level; else Hub.Set(d.Brightness, (uint)due.Level);
        }
    }

    public static void Restore() {
        if (beforeIdle == null) return;
        foreach (var d in Hub.Displays) if (d.Brightness != null && beforeIdle.ContainsKey(d.Id)) Hub.Set(d.Brightness, beforeIdle[d.Id]);
        beforeIdle = null;
    }
}

public static class App {
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, out uint output, uint outputSize);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);
    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string type, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static Settings Settings;
    public static HashSet<Shortcut> TakenShortcuts = new HashSet<Shortcut>();
    static string startCommand;
    static Forms.NotifyIcon tray;
    static Flyout flyout;
    static MainWindow window;

    // --tray: start without opening the window. --data: where settings live. --start-command: what "Start with Windows" runs.
    [STAThread]
    public static void Main(string[] args) {
        Func<string, string> option = flag => { int i = Array.IndexOf(args, flag); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; };
        string folder = option("--data") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Getmonitored");
        startCommand = option("--start-command") ?? "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --tray";

        string name = "Getmonitored " + folder.ToLowerInvariant().Replace('\\', '/');
        bool first;
        using (var running = new Mutex(true, name, out first))
        using (var openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, name + " open")) {
            if (!first) { openRequest.Set(); return; }  // already running: have that one open its window

            SetCurrentProcessExplicitAppUserModelID("Getmonitored");
            Settings = Settings.Load(folder);
            Hub.RangeFor = id => { Range range; return Settings.Ranges.TryGetValue(id, out range) ? range : new Range(); };

            Hub.Known = Settings.Monitors;
            Hub.LearnedNew += Settings.Save;
            Hub.CameBackOn += d => { if (!Settings.ComesBack.Contains(d.Id)) { Settings.ComesBack.Add(d.Id); Settings.Save(); } };

            System.Windows.Media.RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;  // small windows: saves memory and leaves the graphics card alone
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => {
                File.AppendAllText(Path.Combine(folder, "errors.log"), DateTime.Now + "\r\n" + e.Exception + "\r\n\r\n");
                MessageBox.Show("Something went wrong: " + e.Exception.Message + "\n\nDetails are in " + Path.Combine(folder, "errors.log"), "Getmonitored");
                e.Handled = true;
            };

            Hub.Start();
            flyout = new Flyout();
            AddTrayIcon();
            Hub.DisplaysChanged += () => { UpdateTrayText(); foreach (var d in Hub.Displays) if (d.Brightness != null) d.Brightness.Changed += UpdateTrayText; };
            ComponentDispatcher.ThreadFilterMessage += OnShortcut;
            RegisterShortcuts();

            // Windows announces one change several times, so wait for it to settle before looking again.
            var search = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            search.Tick += (s, e) => { search.Stop(); Hub.Search(); };
            Action searchSoon = () => app.Dispatcher.BeginInvoke(new Action(() => { search.Stop(); search.Start(); }));
            SystemEvents.DisplaySettingsChanged += (s, e) => searchSoon();
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) searchSoon(); };
            SystemEvents.UserPreferenceChanged += (s, e) => app.Dispatcher.BeginInvoke(new Action(UpdateTrayIcon));

            var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            clock.Tick += (s, e) => Automatic.Tick(Settings, DateTime.Now, IdleSeconds(), VideoPlaying());
            clock.Start();

            ThreadPool.RegisterWaitForSingleObject(openRequest, (s, late) => app.Dispatcher.BeginInvoke(new Action(OpenWindow)), null, -1, false);
            rest.Tick += Rest;
            if (args.Contains("--tray")) RestSoon(); else OpenWindow();
            if (StartsWithWindows) StartsWithWindows = true;  // the app may have moved since this was turned on
            app.Run();

            tray.Visible = false;
            Automatic.Restore();
            Hub.Finish();
        }
    }

    static double IdleSeconds() {
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 1000.0 : 0;
    }
    // True while any app is asking Windows to keep the display on, as video players and calls do.
    static bool VideoPlaying() {
        const int systemExecutionState = 16; const uint displayRequired = 2;
        uint state;
        return CallNtPowerInformation(systemExecutionState, IntPtr.Zero, 0, out state, 4) == 0 && (state & displayRequired) != 0;
    }

    public static bool StartsWithWindows {
        get { using (var key = Registry.CurrentUser.OpenSubKey(StartupKey)) return key != null && key.GetValue("Getmonitored") != null; }
        set {
            using (var key = Registry.CurrentUser.CreateSubKey(StartupKey))
                if (value) key.SetValue("Getmonitored", startCommand); else key.DeleteValue("Getmonitored", false);
        }
    }

    // Gives memory back to Windows once nothing is on screen, as the app then mostly waits.
    static readonly DispatcherTimer rest = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    public static void RestSoon() { rest.Stop(); rest.Start(); }
    static void Rest(object sender, EventArgs e) {
        rest.Stop();
        if (window != null || flyout.IsVisible) return;
        GC.Collect();
        EmptyWorkingSet(Process.GetCurrentProcess().Handle);
    }

    public static void OpenWindow() {
        flyout.Hide();
        if (window == null) {
            window = new MainWindow();
            window.Closed += (s, e) => {
                window = null;
                RestSoon();
                if (Settings.ToldAboutTray) return;
                Settings.ToldAboutTray = true;
                Settings.Save();
                tray.ShowBalloonTip(5000, "Getmonitored is still running", "Click the sun icon near the clock to change brightness. Right-click it to quit.", Forms.ToolTipIcon.None);
            };
            window.Show();
        }
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    public static void TurnOff(Display display) {
        // Nobody could see the button to turn the last screen on again, so there any key does it.
        if (Hub.Displays.Count(d => !d.IsOff) <= 1) { TurnScreensOff(); return; }
        if (!Settings.ComesBack.Contains(display.Id)) {
            OpenWindow();
            if (!new Question(window, "Turn off " + display.Name + "?",
                "You can turn it on again here. A few monitors stop listening while they're off. If this one does, press its power button, or unplug it and plug it back in.", "Turn off").Ask()) return;
        }
        Hub.Set(display.Get(Feature.Power), 4);
        KeepInSight(display);
    }
    // The tray is on the main screen and the window could be on any, so make sure a "Turn on" button stays visible.
    static void KeepInSight(Display off) {
        Box box = new Box();
        bool here = window != null && GetWindowRect(new WindowInteropHelper(window).Handle, out box) &&
            box.Left < off.Bounds.X + off.Bounds.Width && box.Right > off.Bounds.X && box.Top < off.Bounds.Y + off.Bounds.Height && box.Bottom > off.Bounds.Y;
        bool isMain = off.Bounds.X == 0 && off.Bounds.Y == 0;
        if (!here && !(isMain && (window == null || window.WindowState == WindowState.Minimized))) return;
        OpenWindow();
        window.WindowState = WindowState.Normal;
        var handle = new WindowInteropHelper(window).Handle;
        GetWindowRect(handle, out box);
        var to = Hub.Displays.First(d => !d.IsOff).Bounds;
        const uint keepSize = 1, keepOrder = 4;
        SetWindowPos(handle, IntPtr.Zero, to.X + Math.Max(0, (to.Width - (box.Right - box.Left)) / 2), to.Y + Math.Max(0, (to.Height - (box.Bottom - box.Top)) / 2), 0, 0, keepSize | keepOrder);
    }

    // Any key or mouse movement undoes this. Windows' own screen-off works on every screen, but a ViewSonic VX3219-PC-MHD kept coming on again,
    // so monitors that are known to come back are told directly. The others could need their own power button.
    public static void TurnScreensOff() {
        flyout.Hide();
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };  // or letting go of the mouse wakes them again
        wait.Tick += (s, e) => {
            wait.Stop();
            var lit = Hub.Displays.Where(d => !d.IsOff).ToList();
            if (lit.Count > 0 && lit.All(d => d.CanTurnOff && Settings.ComesBack.Contains(d.Id))) foreach (var d in lit) Hub.Set(d.Get(Feature.Power), 4);
            else PostMessage(new WindowInteropHelper(flyout).EnsureHandle(), 0x0112, (IntPtr)0xF170, (IntPtr)2);
        };
        wait.Start();
    }

    public static double BottomTaskbarHeight(Window window) {
        Box bar;
        var source = PresentationSource.FromVisual(window);
        if (source == null || !GetWindowRect(FindWindow("Shell_TrayWnd", null), out bar)) return 0;
        double scale = source.CompositionTarget.TransformFromDevice.M22;
        bool atBottom = bar.Right - bar.Left > bar.Bottom - bar.Top && bar.Top * scale > SystemParameters.PrimaryScreenHeight / 2;
        return atBottom ? (bar.Bottom - bar.Top) * scale : 0;
    }

    static void AddTrayIcon() {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Getmonitored", null, (s, e) => OpenWindow());
        menu.Items.Add("Turn screens off", null, (s, e) => TurnScreensOff());
        menu.Items.Add("-");
        menu.Items.Add("Quit", null, (s, e) => Application.Current.Shutdown());
        tray = new Forms.NotifyIcon { ContextMenuStrip = menu, Text = "Getmonitored" };
        tray.MouseUp += (s, e) => { if (e.Button == Forms.MouseButtons.Left) flyout.Toggle(); };
        tray.BalloonTipClicked += (s, e) => flyout.Toggle();
        UpdateTrayIcon();
        tray.Visible = true;
    }
    static void UpdateTrayIcon() {
        using (var picture = Art.Sun(Forms.SystemInformation.SmallIconSize.Width, Theme.TaskbarIsLight ? Drawing.Color.Black : Drawing.Color.White)) {
            var handle = picture.GetHicon();
            tray.Icon = (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone();
            DestroyIcon(handle);
        }
    }
    static void UpdateTrayText() {
        string text = string.Join("\n", Hub.Displays.Where(d => d.Brightness != null).Select(d => d.Name + ": " + d.Brightness.Value + "%"));
        tray.Text = text == "" ? "Getmonitored" : text.Length > 63 ? text.Substring(0, 63) : text;
    }

    public static void RegisterShortcuts() {
        UnregisterShortcuts();
        TakenShortcuts.Clear();
        for (int i = 0; i < Settings.Shortcuts.Count; i++) {
            var shortcut = Settings.Shortcuts[i];
            if (shortcut.Key != Key.None && !RegisterHotKey(IntPtr.Zero, i + 1, (uint)shortcut.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(shortcut.Key))) TakenShortcuts.Add(shortcut);
        }
        registered = Settings.Shortcuts.Count;
    }
    static int registered;
    public static void UnregisterShortcuts() { for (int i = 1; i <= registered; i++) UnregisterHotKey(IntPtr.Zero, i); registered = 0; }

    static void OnShortcut(ref MSG message, ref bool handled) {
        const int hotkey = 0x0312;
        if (message.message != hotkey) return;
        handled = true;
        int index = (int)message.wParam - 1;
        if (index < 0 || index >= Settings.Shortcuts.Count) return;
        Automatic.Restore();  // the key press means the user is back, so change their level and not the dimmed one
        if (Apply(Settings.Shortcuts[index])) flyout.ShowBriefly();
    }
    public static bool Apply(Shortcut shortcut) {
        var targets = Hub.Displays.Where(d => d.Brightness != null && (shortcut.Display == "" || shortcut.Display == d.Id)).ToList();
        foreach (var d in targets) {
            int now = (int)d.Brightness.Value;
            int wanted = shortcut.Action == "set" ? shortcut.Amount : shortcut.Action == "up" ? now + shortcut.Amount : now - shortcut.Amount;
            Hub.Set(d.Brightness, (uint)Math.Max(0, Math.Min(100, wanted)));
        }
        return targets.Count > 0;
    }
}

}
