// Talking to displays: external monitors over DDC/CI, laptop panels over WMI.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Getmonitored {

public static class Native {
    public static readonly IntPtr NoMonitor = new IntPtr(-1);  // not zero: Windows gives that to the first real monitor
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PhysicalMonitor {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo {
        public int Size; public Box Bounds, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    delegate bool ScreenFound(IntPtr screen, IntPtr dc, ref Box bounds, IntPtr data);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, ScreenFound found, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr screen, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice found, uint flags);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr screen, out uint count);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr screen, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitor(IntPtr monitor);
    [DllImport("dxva2.dll")] static extern bool GetCapabilitiesStringLength(IntPtr monitor, out uint length);
    [DllImport("dxva2.dll", CharSet = CharSet.Ansi)] static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr monitor, StringBuilder text, uint length);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, out uint type, out uint current, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);

    public static List<Display> FindDisplays() {
        var screens = new List<IntPtr>();
        ScreenFound add = delegate(IntPtr screen, IntPtr dc, ref Box bounds, IntPtr data) { screens.Add(screen); return true; };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, add, IntPtr.Zero);

        var displays = new List<Display>();
        foreach (var screen in screens) {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(screen, ref info)) continue;
            uint count;
            var physical = new PhysicalMonitor[0];
            if (GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out count)) {
                physical = new PhysicalMonitor[count];
                if (!GetPhysicalMonitorsFromHMONITOR(screen, count, physical)) physical = new PhysicalMonitor[0];
            }
            // Mirrored displays share one screen, so there can be several here, listed in the same order.
            int position = 0;
            for (uint i = 0; ; i++) {
                var device = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
                if (!EnumDisplayDevices(info.Device, i, ref device, 1)) break;
                const int active = 1;
                if ((device.Flags & active) == 0) continue;
                displays.Add(new Display { Id = device.Id, Name = device.Name, Bounds = new Int32Rect(info.Bounds.Left, info.Bounds.Top, info.Bounds.Right - info.Bounds.Left, info.Bounds.Bottom - info.Bounds.Top),
                    Handle = position < physical.Length ? physical[position].Handle : NoMonitor });
                position++;
            }
        }
        return displays;
    }

    // Monitors drop the odd DDC/CI message, so everything retries.
    public static string Capabilities(IntPtr monitor) {
        for (int i = 0; i < 3; i++) {
            uint length;
            if (GetCapabilitiesStringLength(monitor, out length)) {
                var text = new StringBuilder((int)length + 1);
                if (CapabilitiesRequestAndCapabilitiesReply(monitor, text, length)) return text.ToString();
            }
            Thread.Sleep(100);
        }
        return null;
    }

    public static uint[] Read(IntPtr monitor, byte code, int tries) {
        for (int i = 0; i < tries; i++) {
            uint type, current, max;
            if (GetVCPFeatureAndVCPFeatureReply(monitor, code, out type, out current, out max)) return new[] { current, max };
            Thread.Sleep(80);
        }
        return null;
    }

    public static bool Write(IntPtr monitor, byte code, uint value) {
        for (int i = 0; i < 3; i++) {
            if (SetVCPFeature(monitor, code, value)) { Thread.Sleep(50); return true; }
            Thread.Sleep(80);
        }
        return false;
    }
}

public static class Panel {
    // "\\?\DISPLAY#AUO60ED#4&2&0&UID1#{guid}" and "DISPLAY\AUO60ED\4&2&0&UID1_0" name the same device.
    public static bool SameDevice(string instance, string id) {
        var parts = id.Split('#');
        return parts.Length > 2 && instance.StartsWith("DISPLAY\\" + parts[1] + "\\" + parts[2] + "_", StringComparison.OrdinalIgnoreCase);
    }

    static T Query<T>(string table, string id, Func<ManagementObject, T> use) {
        try {
            using (var search = new ManagementObjectSearcher("root\\wmi", "SELECT * FROM " + table))
                foreach (ManagementObject row in search.Get())
                    if (SameDevice((string)row["InstanceName"], id)) return use(row);
        } catch (ManagementException) { }  // no such display type on this PC
        return default(T);
    }

    public static uint? Read(string id) {
        return Query(  "WmiMonitorBrightness", id, row => (uint?)(byte)row["CurrentBrightness"]);
    }
    public static bool Write(string id, uint level) {
        return Query("WmiMonitorBrightnessMethods", id, row => { row.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)level }); return true; });
    }
    public static string ModelName(string id) {
        return Query("WmiMonitorID", id, row => {
            var letters = row["UserFriendlyName"] as ushort[];
            return letters == null ? null : new string(letters.Where(c => c != 0).Select(c => (char)c).ToArray()).Trim();
        });
    }
}

public class Kind {
    public byte Code; public string Group, Name; public Dictionary<uint, string> Options;

    // Codes and values from the VESA MCCS standard.
    public static readonly Kind[] All = {
        new Kind { Code = 0x10, Group = "Picture", Name = "Brightness" },
        new Kind { Code = 0x12, Group = "Picture", Name = "Contrast" },
        new Kind { Code = 0x87, Group = "Picture", Name = "Sharpness" },
        new Kind { Code = 0xDC, Group = "Picture", Name = "Picture mode", Options = new Dictionary<uint, string> {
            { 0, "Standard" }, { 1, "Productivity" }, { 2, "Mixed" }, { 3, "Movie" }, { 4, "User" }, { 5, "Games" }, { 6, "Sports" },
            { 7, "Professional" }, { 8, "Standard, medium power" }, { 9, "Standard, low power" }, { 10, "Demo" }, { 0xF0, "Dynamic contrast" } } },
        new Kind { Code = 0x14, Group = "Colour", Name = "Colour preset", Options = new Dictionary<uint, string> {
            { 1, "sRGB" }, { 2, "Monitor default" }, { 3, "Very warm (4000K)" }, { 4, "Warm (5000K)" }, { 5, "Normal (6500K)" }, { 6, "Cool (7500K)" },
            { 7, "Cool (8200K)" }, { 8, "Very cool (9300K)" }, { 9, "Very cool (10000K)" }, { 10, "Very cool (11500K)" }, { 11, "User 1" }, { 12, "User 2" }, { 13, "User 3" } } },
        new Kind { Code = 0x16, Group = "Colour", Name = "Red" },
        new Kind { Code = 0x18, Group = "Colour", Name = "Green" },
        new Kind { Code = 0x1A, Group = "Colour", Name = "Blue" },
        new Kind { Code = 0x8A, Group = "Colour", Name = "Saturation" },
        new Kind { Code = 0x90, Group = "Colour", Name = "Hue" },
        new Kind { Code = 0x6C, Group = "Colour", Name = "Red in dark areas" },
        new Kind { Code = 0x6E, Group = "Colour", Name = "Green in dark areas" },
        new Kind { Code = 0x70, Group = "Colour", Name = "Blue in dark areas" },
        new Kind { Code = 0x62, Group = "Sound", Name = "Speaker volume" },
        new Kind { Code = 0x8D, Group = "Sound", Name = "Speakers", Options = new Dictionary<uint, string> { { 1, "Muted" }, { 2, "On" } } },
        new Kind { Code = 0x60, Group = "Monitor", Name = "Input", Options = new Dictionary<uint, string> {
            { 1, "VGA 1" }, { 2, "VGA 2" }, { 3, "DVI 1" }, { 4, "DVI 2" }, { 5, "Composite 1" }, { 6, "Composite 2" }, { 7, "S-Video 1" }, { 8, "S-Video 2" },
            { 9, "Tuner 1" }, { 10, "Tuner 2" }, { 11, "Tuner 3" }, { 12, "Component 1" }, { 13, "Component 2" }, { 14, "Component 3" },
            { 15, "DisplayPort 1" }, { 16, "DisplayPort 2" }, { 17, "HDMI 1" }, { 18, "HDMI 2" }, { 27, "USB-C" } } },
        new Kind { Code = 0xCC, Group = "Monitor", Name = "Menu language", Options = new[] {
            "", "Chinese (Traditional)", "English", "French", "German", "Italian", "Japanese", "Korean", "Portuguese (Portugal)", "Russian", "Spanish",
            "Swedish", "Turkish", "Chinese (Simplified)", "Portuguese (Brazil)", "Arabic", "Bulgarian", "Croatian", "Czech", "Danish", "Dutch", "Estonian",
            "Finnish", "Greek", "Hebrew", "Hindi", "Hungarian", "Latvian", "Lithuanian", "Norwegian", "Polish", "Romanian", "Serbian", "Slovak",
            "Slovenian", "Thai", "Ukrainian", "Vietnamese" }.Select((name, i) => new { name, i }).Skip(1).ToDictionary(x => (uint)x.i, x => x.name) },
        // 5 also turns it off, but then many need their own button to come back.
        new Kind { Code = 0xD6, Group = "Power", Name = "Power", Options = new Dictionary<uint, string> { { 1, "On" }, { 4, "Off" } } },
    };

    // What a model gets wrong about itself, found by testing on the real monitor.
    public static uint StepFor(string model, byte code) {
        return model.Contains("VX3219-PC-MHD") && code == 0x87 ? 25u : 1u;  // rounds sharpness down to 0, 25, 50, 75 or 100
    }
    public static bool IsRealInput(string model, uint input) {
        return !model.Contains("VX3219-PC-MHD") || input == 15 || input == 17 || input == 18;  // also lists VGA and DVI, which it does not have
    }
}

public class Feature {
    public const byte Brightness = 0x10, Preset = 0x14, Red = 0x16, Green = 0x18, Blue = 0x1A, Input = 0x60, Power = 0xD6;

    public Display Display; public byte Code; public string Group, Name;
    public uint Value, Max, Step = 1;
    public uint RawMax;  // brightness only: Value is 0-100 within the display's range, RawMax is the monitor's own top value
    public List<KeyValuePair<uint, string>> Options;
    public int Version;  // counts the user's changes, so a slow read-back never overwrites a newer one
    public event Action Changed;

    public void Show(uint value) { Value = value; if (Changed != null) Changed(); }

    public uint ToRaw(uint value) {
        return Code == Brightness ? ToRaw(value, Display.Range.Low, Display.Range.High, RawMax) : value;
    }
    public static uint ToRaw(uint level, int low, int high, uint max) {
        return (uint)Math.Round((low + level * (high - low) / 100.0) * max / 100.0);
    }
    public uint FromRaw(uint raw) {
        if (Options != null) return raw & 0xFF;  // some monitors put junk in the high byte
        return Code == Brightness ? ToLevel(raw, Display.Range.Low, Display.Range.High, RawMax) : raw;
    }
    public static uint ToLevel(uint raw, int low, int high, uint max) {
        return (uint)Math.Round(Math.Max(0, Math.Min(100, (raw * 100.0 / max - low) * 100 / (high - low))));
    }
}

public class Range { public int Low = 0, High = 100; }

public class Display {
    public string Id, Name; public IntPtr Handle = Native.NoMonitor; public bool IsPanel; public Int32Rect Bounds;
    public Range Range = new Range();
    public List<Feature> Features = new List<Feature>();
    public HashSet<byte> Codes = new HashSet<byte>();
    public Feature Get(byte code) { return Features.FirstOrDefault(f => f.Code == code); }
    public Feature Brightness { get { return Get(Feature.Brightness); } }
    public bool IsOff { get { var power = Get(Feature.Power); return power != null && power.Value != 1; } }
    public bool CanTurnOff { get { var power = Get(Feature.Power); return power != null && power.Options.Any(o => o.Key == 4); } }

    // "...vcp(02 10 14(05 08 0B) 60(0F 11))..." gives { 02: [], 10: [], 14: [05, 08, 0B], 60: [0F, 11] }.
    public static Dictionary<byte, List<uint>> ParseCapabilities(string text) {
        var codes = new Dictionary<byte, List<uint>>();
        int start = text == null ? -1 : text.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return codes;
        int depth = 1;
        List<uint> values = null;
        for (int i = start + 4; i < text.Length && depth > 0; i++) {
            if (text[i] == '(') { depth++; continue; }
            if (text[i] == ')') { depth--; continue; }
            if (i + 1 >= text.Length || !Uri.IsHexDigit(text[i]) || !Uri.IsHexDigit(text[i + 1])) continue;
            uint number = Convert.ToUInt32(text.Substring(i, 2), 16);
            i++;
            if (depth == 1) codes[(byte)number] = values = new List<uint>();
            else if (depth == 2 && values != null) values.Add(number);
        }
        return codes;
    }
}

// Owns every conversation with the displays, on one background thread: they are slow, and must not be interrupted by each other.
public static class Hub {
    static readonly object Gate = new object();
    static readonly Dictionary<Feature, uint> Writes = new Dictionary<Feature, uint>();
    static readonly Queue<Action> Jobs = new Queue<Action>();
    static bool busy;

    public static List<Display> Displays = new List<Display>();
    public static bool Searching = true;
    public static Dispatcher UI;
    public static Func<string, Range> RangeFor = id => new Range();
    // What each monitor said it supports, by Id. Asking takes over a second, so the app keeps the answers.
    public static Dictionary<string, string> Known = new Dictionary<string, string>();
    public static event Action LearnedNew;
    public static event Action DisplaysChanged;
    public static event Action<Display> NotResponding;
    public static event Action<Display> CameBackOn;

    public static void Start() {
        UI = Dispatcher.CurrentDispatcher;
        new Thread(Loop) { IsBackground = true, Name = "Displays" }.Start();
        Search();
    }

    // Shows the value at once and sends it when the display is ready. While a slider moves, only the latest value is sent.
    public static void Set(Feature feature, uint value) {
        feature.Version++;
        feature.Show(value);
        lock (Gate) { Writes[feature] = value; Monitor.PulseAll(Gate); }
    }
    public static void Send(Display display, byte code, uint value) {
        Run(() => {
            if (!Native.Write(display.Handle, code, value)) Report(display);
            Thread.Sleep(1000);
            ReadBack(display.Features);
        });
    }
    // Coming on takes a few seconds, and some monitors stop listening while they are off, so this checks that it worked.
    public static void TurnOn(Display display) {
        var power = display.Get(Feature.Power);
        power.Version++;
        power.Show(1);
        Run(() => {
            for (int i = 0; i < 3; i++) {
                Native.Write(display.Handle, Feature.Power, 1);
                Thread.Sleep(2000);
                var reading = Native.Read(display.Handle, Feature.Power, 2);
                if (reading == null || power.FromRaw(reading[0]) != 1) continue;
                UI.BeginInvoke(new Action(() => { if (CameBackOn != null) CameBackOn(display); }));
                return;
            }
            UI.BeginInvoke(new Action(() => power.Show(4)));
            Report(display);
        });
    }
    public static void Search(bool askAgain = false) { Run(() => { if (askAgain) lock (Known) Known.Clear(); FindAll(); }); }
    public static void Refresh(IEnumerable<Feature> features) { var list = features.ToList(); Run(() => ReadBack(list)); }
    static void Run(Action job) { lock (Gate) { Jobs.Enqueue(job); Monitor.PulseAll(Gate); } }

    // Lets changes still on their way reach the display before the app closes.
    public static void Finish() {
        for (int i = 0; i < 40; i++) {
            lock (Gate) if (Writes.Count == 0 && !busy) return;
            Thread.Sleep(50);
        }
    }

    static void Loop() {
        var written = new HashSet<Feature>();
        while (true) {
            Action job = null;
            lock (Gate) {
                busy = false;
                if (Writes.Count == 0 && Jobs.Count == 0) {
                    if (written.Count == 0) Monitor.Wait(Gate);
                    else if (!Monitor.Wait(Gate, 300)) {
                        var settled = Affected(written).ToList();
                        written.Clear();
                        job = () => ReadBack(settled);
                    }
                }
                if (job == null && Writes.Count > 0) {
                    var next = Writes.First();
                    Writes.Remove(next.Key);
                    written.Add(next.Key);
                    job = () => {
                        if (Write(next.Key, next.Value)) return;
                        if (next.Key.Code == Feature.Power) UI.BeginInvoke(new Action(() => next.Key.Show(1)));  // it is still on
                        Report(next.Key.Display);
                    };
                }
                if (job == null && Jobs.Count > 0) job = Jobs.Dequeue();
                busy = job != null;
            }
            if (job != null) job();
        }
    }

    // A preset moves other settings, and changing a colour level moves the monitor to its User preset.
    static IEnumerable<Feature> Affected(IEnumerable<Feature> written) {
        return written.SelectMany(f =>
            f.Code == Feature.Power ? new Feature[0] :  // takes a while to change, and would first read as before
            f.Options != null ? f.Display.Features.Where(x => x.Code != Feature.Power) :
            f.Code == Feature.Red || f.Code == Feature.Green || f.Code == Feature.Blue ? f.Display.Features.Where(x => x == f || x.Code == Feature.Preset) :
            new[] { f }).Distinct();
    }

    static uint[] Read(Feature f, int tries) {
        if (!f.Display.IsPanel) return Native.Read(f.Display.Handle, f.Code, tries);
        var level = Panel.Read(f.Display.Id);
        return level == null ? null : new[] { level.Value, 100u };
    }
    static bool Write(Feature f, uint value) {
        return f.Display.IsPanel ? Panel.Write(f.Display.Id, f.ToRaw(value)) : Native.Write(f.Display.Handle, f.Code, f.ToRaw(value));
    }
    static void Report(Display display) {
        UI.BeginInvoke(new Action(() => { if (NotResponding != null) NotResponding(display); }));
    }

    static void ReadBack(IEnumerable<Feature> features) {
        foreach (var each in features.ToList()) {
            var f = each;
            int version = f.Version;
            var reading = Read(f, 5);
            if (reading == null) continue;
            UI.BeginInvoke(new Action(() => {
                if (f.Version == version && reading[0] != f.ToRaw(f.Value)) f.Show(f.FromRaw(reading[0]));
            }));
        }
    }

    static void FindAll() {
        var found = Native.FindDisplays();
        foreach (var display in found) {
            display.Range = RangeFor(display.Id);
            var level = Panel.Read(display.Id);
            if (level != null) {
                display.IsPanel = true;
                display.Name = "Laptop screen";
                AddFeature(display, Kind.All[0], new[] { level.Value, 100u }, null);
                continue;
            }
            if (display.Name.StartsWith("Generic")) display.Name = Panel.ModelName(display.Id) ?? "";
            if (display.Name == "") display.Name = "Monitor";
            AddMonitorFeatures(display);
        }
        foreach (var twins in found.GroupBy(d => d.Name).Where(g => g.Count() > 1)) {
            int number = 1;
            foreach (var display in twins.ToList()) display.Name += " (" + number++ + ")";
        }

        UI.Invoke(new Action(() => {
            var old = Displays;
            lock (Gate) {
                foreach (var waiting in Writes.ToList()) {
                    var display = found.FirstOrDefault(d => d.Id == waiting.Key.Display.Id);
                    var feature = display == null ? null : display.Get(waiting.Key.Code);
                    Writes.Remove(waiting.Key);
                    if (feature != null) { Writes[feature] = waiting.Value; feature.Value = waiting.Value; }
                }
            }
            Displays = found;
            Searching = false;
            if (DisplaysChanged != null) DisplaysChanged();
            Run(() => { foreach (var display in old) if (display.Handle != Native.NoMonitor) Native.DestroyPhysicalMonitor(display.Handle); });
        }));
    }

    static void AddMonitorFeatures(Display display) {
        string supports;
        lock (Known) Known.TryGetValue(display.Id, out supports);
        if (supports == null) {
            supports = Native.Capabilities(display.Handle);
            if (Display.ParseCapabilities(supports).Count > 0) {
                lock (Known) Known[display.Id] = supports;
                UI.BeginInvoke(new Action(() => { if (LearnedNew != null) LearnedNew(); }));
            }
        }
        var codes = Display.ParseCapabilities(supports);
        display.Codes = new HashSet<byte>(codes.Keys);
        foreach (var kind in Kind.All) {
            bool listed = codes.ContainsKey(kind.Code);
            // Some monitors have a volume control they do not list, and some give no list at all: ask those directly.
            bool worthAsking = kind.Options == null && (codes.Count == 0 || kind.Code == 0x62);
            if (!listed && !worthAsking) continue;
            var reading = kind.Code == Feature.Power ? LastPower(display) : Native.Read(display.Handle, kind.Code, listed ? 5 : 2);
            if (reading != null && (kind.Options != null || reading[1] > 0)) AddFeature(display, kind, reading, listed ? codes[kind.Code] : null);
        }
    }

    // Asks a monitor it has not met. Later searches happen while Windows wakes the screens, when all would say "off", so those keep what was known.
    static uint[] LastPower(Display display) {
        var before = Displays.FirstOrDefault(d => d.Id == display.Id);
        return before == null ? Native.Read(display.Handle, Feature.Power, 5) : new[] { before.IsOff ? 4u : 1u, 5u };
    }

    static void AddFeature(Display display, Kind kind, uint[] reading, List<uint> offered) {
        var feature = new Feature { Display = display, Code = kind.Code, Group = kind.Group, Name = kind.Name, Max = reading[1], RawMax = reading[1], Step = Kind.StepFor(display.Name, kind.Code) };
        if (kind.Code == Feature.Brightness) feature.Max = 100;
        if (kind.Options != null) {
            feature.Options = new List<KeyValuePair<uint, string>>();
            uint current = reading[0] & 0xFF;
            foreach (var value in (offered.Count > 0 ? offered : kind.Options.Keys.ToList()).Union(new[] { current })) {
                if (value != current && kind.Code == Feature.Input && !Kind.IsRealInput(display.Name, value)) continue;
                string name;
                feature.Options.Add(new KeyValuePair<uint, string>(value, kind.Options.TryGetValue(value, out name) ? name : "Option " + value));
            }
        }
        feature.Value = feature.FromRaw(reading[0]);
        display.Features.Add(feature);
    }
}

}
