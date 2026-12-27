using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// UI-thread only. No global hooks, key registration, input suppression or input sink.
// The rate describes movement packets received by Windows, not USB transactions.
public sealed class RawDiagnostics : NativeWindow, IDisposable
{
    const uint RIDEV_REMOVE = 1, RIDEV_DEVNOTIFY = 0x2000;
    const int WM_INPUT = 0xff, WM_INPUT_DEVICE_CHANGE = 0xfe, WM_ACTIVATE = 6, WM_NCDESTROY = 0x82;
    const uint RID_INPUT = 0x10000003, RIDI_DEVICENAME = 0x20000007;

    [StructLayout(LayoutKind.Sequential)]
    struct Registration
    {
        public ushort page, usage;
        public uint flags;
        public IntPtr target;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Device { public IntPtr handle; public uint type; }

    [StructLayout(LayoutKind.Sequential)]
    struct MousePacket
    {
        public uint type, size;
        public IntPtr device, parameter;
        public ushort flags, padding, buttons;
        public short data;
        public uint rawButtons;
        public int dx, dy;
        public uint extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(ref Registration devices, uint count, uint size);
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint GetRegisteredRawInputDevices([Out] Registration[] items, ref uint count, uint size);
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint GetRawInputDeviceList([Out] Device[] devices, ref uint count, uint size);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetRawInputDeviceInfoW(IntPtr device, uint command, StringBuilder data, ref uint size);
    [DllImport("user32.dll", SetLastError = true)]
    static extern uint GetRawInputData(IntPtr handle, uint command, out MousePacket packet, ref uint size, uint headerSize);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetMessageTime();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);

    static readonly uint RegistrationSize = (uint)Marshal.SizeOf(typeof(Registration));
    static readonly uint MouseSize = (uint)Marshal.SizeOf(typeof(MousePacket));
    static readonly uint HeaderSize = (uint)(8 + 2 * IntPtr.Size);
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly Dictionary<IntPtr, string> r5 = new Dictionary<IntPtr, string>();
    Counters data = new Counters();
    bool active;
    IntPtr? selected;
    string error = "";
    int generation;

    bool Foreground()
    {
        return active && Handle != IntPtr.Zero && GetForegroundWindow() == Handle && !IsIconic(Handle);
    }

    static bool RegisteredMouse(out IntPtr owner)
    {
        owner = IntPtr.Zero;
        uint count = 32;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var list = new Registration[count];
            uint n = GetRegisteredRawInputDevices(list, ref count, RegistrationSize);
            if (n == uint.MaxValue)
            {
                if (Marshal.GetLastWin32Error() == 122 && count > list.Length) continue;
                throw new Win32Exception();
            }
            for (int i = 0; i < n; i++)
                if (list[i].page == 1 && list[i].usage == 2) { owner = list[i].target; return true; }
            return false;
        }
        throw new InvalidOperationException("Список устройств изменился. Повторите тест.");
    }

    static string R5Name(IntPtr handle)
    {
        var buffer = new StringBuilder(1024);
        uint len = (uint)buffer.Capacity;
        if (GetRawInputDeviceInfoW(handle, RIDI_DEVICENAME, buffer, ref len) == uint.MaxValue) return null;
        string path = buffer.ToString().ToUpperInvariant();
        if (path.Contains("VID_373E&PID_0046")) return "R5 Ultra · USB";
        if (path.Contains("VID_373E&PID_0047")) return "R5 Ultra · 2,4 ГГц";
        return null;
    }

    void Scan()
    {
        uint count = 32;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var list = new Device[count];
            uint n = GetRawInputDeviceList(list, ref count, (uint)Marshal.SizeOf(typeof(Device)));
            if (n == uint.MaxValue)
            {
                if (Marshal.GetLastWin32Error() == 122 && count > list.Length) continue;
                throw new Win32Exception();
            }
            bool hadR5 = r5.Count > 0;
            bool stillPresent = !selected.HasValue || selected.Value == IntPtr.Zero;
            r5.Clear();
            for (int i = 0; i < n; i++)
            {
                if (list[i].type != 0) continue;
                IntPtr handle = list[i].handle;
                if (handle == selected) stillPresent = true;
                string label = R5Name(handle);
                if (label != null) r5[handle] = label;
            }
            // Separate successive tests rather than mix counters across physical devices.
            if (hadR5 != (r5.Count > 0) || !stillPresent ||
                (r5.Count != 0 && selected.HasValue && !r5.ContainsKey(selected.Value))) Reset();
            return;
        }
        throw new InvalidOperationException("Не удалось определить мышь. Повторите тест.");
    }

    public void Start(IntPtr hwnd)
    {
        Stop();
        Reset();
        error = "";
        try
        {
            IntPtr root = GetAncestor(hwnd, 2), owner;
            if (root == IntPtr.Zero) throw new InvalidOperationException("Окно теста недоступно.");
            // Avoid displacing another component's registration in this same process.
            if (RegisteredMouse(out owner)) throw new InvalidOperationException("Raw Input уже используется в приложении.");
            AssignHandle(root);
            var request = new Registration { page = 1, usage = 2, flags = RIDEV_DEVNOTIFY, target = root };
            if (!RegisterRawInputDevices(ref request, 1, RegistrationSize)) throw new Win32Exception();
            active = true;
            Scan();
            data.Focus(Foreground(), Stopwatch.GetTimestamp());
        }
        catch (Exception ex) { Stop(); error = ex.Message; }
    }

    void Unregister()
    {
        if (!active) return;
        active = false;
        data.Focus(false, Stopwatch.GetTimestamp());
        try
        {
            IntPtr owner;
            if (!RegisteredMouse(out owner) || owner != Handle) return;
            var remove = new Registration { page = 1, usage = 2, flags = RIDEV_REMOVE };
            if (!RegisterRawInputDevices(ref remove, 1, RegistrationSize)) throw new Win32Exception();
        }
        catch (Exception ex) { error = ex.Message; }
    }

    public void Stop()
    {
        Unregister();
        if (Handle != IntPtr.Zero) ReleaseHandle();
    }
    public void Dispose() { Stop(); }

    public void Reset()
    {
        data = new Counters();
        selected = null;
        generation++;
        if (!active) r5.Clear();
        data.Focus(Foreground(), Stopwatch.GetTimestamp());
    }

    void Receive(IntPtr handle)
    {
        long now = Stopwatch.GetTimestamp();
        data.Focus(Foreground(), now);
        if (!data.focus) return;
        uint size = MouseSize;
        MousePacket p;
        uint got = GetRawInputData(handle, RID_INPUT, out p, ref size, HeaderSize);
        if (got == uint.MaxValue) { error = new Win32Exception().Message; return; }
        if (got < MouseSize || p.type != 0 || p.size < MouseSize) return;
        if (r5.Count > 0 && !r5.ContainsKey(p.device)) return;
        if (selected.HasValue && selected.Value != p.device) return;
        bool movement = p.dx != 0 || p.dy != 0;
        if (!movement && (p.buttons & 0x555) == 0 && !selected.HasValue) return;
        if (!selected.HasValue) selected = p.device;
        data.Add(now, p.buttons == 0 ? 0u : GetMessageTime(), movement, p.buttons, p.data, p.dx, p.dy, (p.flags & 1) != 0);
    }

    protected override void WndProc(ref Message m)
    {
        if (active)
        {
            try
            {
                if (m.Msg == WM_INPUT && m.WParam == IntPtr.Zero) Receive(m.LParam);
                else if (m.Msg == WM_INPUT_DEVICE_CHANGE) Scan();
                else if (m.Msg == WM_ACTIVATE) data.Focus((m.WParam.ToInt64() & 65535) != 0 && Foreground(), Stopwatch.GetTimestamp());
                else if (m.Msg == WM_NCDESTROY) Unregister();
            }
            catch (Exception ex) { error = ex.Message; }
        }
        // The original procedure must still run for WM_INPUT cleanup and normal UI input.
        base.WndProc(ref m);
    }

    string Source()
    {
        string name;
        if (selected.HasValue && r5.TryGetValue(selected.Value, out name)) return name;
        if (r5.Count == 1) foreach (string s in r5.Values) return s;
        if (r5.Count > 0) return "R5 Ultra · USB / 2,4 ГГц";
        if (selected.HasValue) return "Указатель Windows · R5 не определена";
        return active ? "Мышь Windows · R5 не определена" : "Нет данных";
    }

    public string Snapshot()
    {
        long now = Stopwatch.GetTimestamp();
        data.Focus(Foreground(), now);
        int? hz = data.Rate(now);
        return json.Serialize(new {
            active, foreground = data.focus, r5 = r5.Count > 0, source = Source(), generation,
            selectedR5 = selected.HasValue && r5.ContainsKey(selected.Value), r5Count = r5.Count,
            rawWired = Source()=="R5 Ultra · USB", sessions = data.sessions,
            dx = data.dx, dy = data.dy, travelX = data.travelX, travelY = data.travelY,
            absolute = data.absolute, intervals = data.times.Summary(),
            hz, peak = data.peak, moves = data.moves, clicks = data.clicks, releases = data.releases, held = data.held,
            rapid = data.rapid, bounce = data.bounce, wheelUp = data.wheelUp, wheelDown = data.wheelDown,
            elapsed = Math.Round(data.Seconds(now), 2), error
        });
    }

    // Intervals are times of arrival in this foreground window. Windows scheduling,
    // message coalescing and the user's motion all affect them. Never infer USB losses.
    internal sealed class IntervalStats
    {
        const int LimitUs=20000;
        readonly int[] hist=new int[LimitUs+1];
        // At the seven supported polling rates the doubled period is an exact
        // number of microseconds. Count gaps before rounding to a histogram bin.
        static readonly int[] rates={125,250,500,1000,2000,4000,8000};
        internal readonly int[] gaps=new int[rates.Length];
        long? before;
        long ticks;
        internal int count, pauses, maxUs;

        internal void Separate(){ before=null; }
        internal void Add(long now)
        {
            long? prev=before;
            before=now;
            if(!prev.HasValue)return;
            long delta=now-prev.Value;
            if(delta<0 || delta>Stopwatch.Frequency/50){ pauses++; return; }
            int micros=(int)((delta*1000000+Stopwatch.Frequency/2)/Stopwatch.Frequency);
            hist[micros]++;
            maxUs=Math.Max(maxUs,micros);
            count++;
            ticks+=delta;
            for(int i=0;i<rates.Length;i++)
                if(delta*rates[i]>2*Stopwatch.Frequency)gaps[i]++;
        }
        internal int? Percentile(int percent)
        {
            if(count==0)return null;
            long target=((long)count*percent+99)/100;
            for(int us=0;us<=maxUs;us++)if((target-=hist[us])<=0)return us;
            return null;
        }
        internal object Summary(){
            return new {count, pauses, gaps, rates, spanMs=Math.Round(ticks*1000.0/Stopwatch.Frequency,3),
                        p10=Percentile(10),p50=Percentile(50),p90=Percentile(90),p99=Percentile(99),
                        max=count==0?(int?)null:maxUs};
        }
    }

    internal sealed class Counters
    {
        internal readonly int[] clicks = new int[5], releases = new int[5], rapid = new int[5], bounce = new int[5];
        internal readonly bool[] held = new bool[5];
        readonly uint?[] last = new uint?[5];
        readonly Queue<long> motion = new Queue<long>(4096);
        internal int moves, wheelUp, wheelDown, sessions;
        internal long dx,dy,travelX,travelY;
        internal bool absolute;
        internal readonly IntervalStats times=new IntervalStats();
        internal int? peak;
        internal bool focus;
        int partial;
        long since, elapsed;
        static readonly long Half = Stopwatch.Frequency / 2;

        internal double Seconds(long now) { return (elapsed + (focus ? now - since : 0)) / (double)Stopwatch.Frequency; }
        internal void Focus(bool enable, long now)
        {
            if (focus == enable) return;
            if (focus) elapsed += now - since;
            focus = enable;
            if(enable)sessions++;
            times.Separate();
            since = now;
            Array.Clear(held, 0, 5);
            Array.Clear(last, 0, 5);
            motion.Clear();
            partial = 0;
        }
        internal int? Rate(long now)
        {
            if (!focus) return null;
            while (motion.Count != 0 && motion.Peek() <= now - Half) motion.Dequeue();
            if (now - since < Half || moves == 0) return null;
            int hz = motion.Count * 2;
            if (!peak.HasValue || hz > peak.Value) peak = hz;
            return hz;
        }
        internal void Add(long now, uint timeMs, bool movement, ushort flags, short delta, int x=0, int y=0, bool absolutePacket=false)
        {
            if (!focus) return;
            if (movement)
            {
                times.Add(now);
                // Displacement is signed. Total travel is tracked independently to
                // detect a reversal during a ruler pass. Absolute devices are invalid.
                if(absolutePacket)absolute=true;
                else { dx+=x; dy+=y; travelX+=Math.Abs((long)x); travelY+=Math.Abs((long)y); }
                moves++;
                motion.Enqueue(now);
                Rate(now);
            }
            if (flags == 0) return;
            for (int i = 0; i < 5; i++)
            {
                int down = 1 << (i * 2);
                if ((flags & down) != 0 && !held[i])
                {
                    if (last[i].HasValue)
                    {
                        // Message timestamps avoid false bounces from a delayed UI message pump.
                        uint interval = unchecked(timeMs - last[i].Value);
                        if (interval <= 250) rapid[i]++;
                        if (interval <= 40) bounce[i]++;
                    }
                    clicks[i]++;
                    held[i] = true;
                    last[i] = timeMs;
                }
                if ((flags & (down << 1)) != 0 && held[i])
                {
                    releases[i]++;
                    held[i] = false;
                }
            }
            if ((flags & 0x400) != 0)
            {
                partial += delta;
                if (partial > 0) wheelUp += partial / 120;
                else wheelDown -= partial / 120;
                partial %= 120;
            }
        }
    }
}
