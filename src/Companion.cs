using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

/// <summary>UI-thread companion. All device state is supplied by the host.</summary>
public sealed class Companion : IDisposable
{
    private static readonly Color Ink = Color.FromArgb(16, 19, 20);
    private static readonly Color Lime = Color.FromArgb(196, 250, 70);
    private static readonly Color Muted = Color.FromArgb(160, 169, 172);
    private static readonly Color Hairline = Color.FromArgb(56, 63, 65);
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private readonly Form owner;
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem overlayButton;
    private readonly ContextMenuStrip menu;
    private readonly MenuRenderer menuRenderer = new MenuRenderer();
    private readonly BatteryLog log;
    private Overlay hud;
    private Icon currentIcon, softIcon;
    private readonly Timer blink = new Timer();
    private Reading current;
    private string iconKey;
    private bool disposed;

    // Each ramp spans 40 percentage points. Keeping the numerator nonnegative
    // and adding half the denominator matches half-up rounding on falling channels too.
    private static int Blend(int a, int b, int step)
    {
        return ((40 - step) * a + step * b + 20) / 40;
    }
    private static Color BatteryTint(int? percent)
    {
        if (!percent.HasValue || percent < 0 || percent > 100)
            return Color.FromArgb(150,164,177);
        int level = Math.Max(10, Math.Min(90, percent.Value));
        int step = level <= 50 ? level - 10 : level - 50;
        return level <= 50
            ? Color.FromArgb(Blend(255,68,step), Blend(78,162,step), Blend(91,255,step))
            : Color.FromArgb(Blend(68,110,step), Blend(162,246,step), Blend(255,139,step));
    }

    private static double Linear(byte channel)
    {
        double v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
    }
    private static double Luminance(Color color)
    {
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }
    // Keep the fill true to the LED. Choose the higher contrast for small numerals.
    internal static Color Numerals(Color fill)
    {
        return Luminance(fill) < .179 ? Color.White : Color.Black;
    }
    // Only the foreground accents on charcoal need a lighter version of the hue.
    internal static Color OnDark(Color color)
    {
        if (Luminance(color) >= .31) return color;
        return Color.FromArgb(150 + (105 * color.R + 127) / 255,
                              150 + (105 * color.G + 127) / 255,
                              150 + (105 * color.B + 127) / 255);
    }

    internal sealed class Reading
    {
        public bool connected { get; set; }
        public bool wired { get; set; }
        public int? profile { get; set; }
        public int? battery { get; set; }
        public bool? charging { get; set; }
        public int? hz { get; set; }
        public int? dpi { get; set; }
        public bool overlay { get; set; }
        public string corner { get; set; }
        public bool alerts { get; set; }
        public ChargePalette chargePalette { get; set; }
        public bool blueLamp { get; set; }
        public bool fadeHs { get; set; }
        public int? ledColor { get; set; }
        public bool lowBlink { get; set; } = true;
        public int lowBlinkAt { get; set; } = 5;
        public string motion { get; set; } = "full";

        internal void Validate()
        {
            if (!connected || profile < 1 || profile > 3) profile = null;
            if (!connected || battery < 0 || battery > 100) battery = null;
            if (!blueLamp || !battery.HasValue || ledColor <= 0 || ledColor > 0xffffff ||
                (ledColor.GetValueOrDefault() & 0x00ff00) != 0) ledColor = null;
            if (!connected || dpi < 1 || dpi > 42000) dpi = null;
            if (!connected || hz < 1 || hz > 8000) hz = null;
            if (!connected) charging = null;
            if (lowBlinkAt < 1 || lowBlinkAt > 15) lowBlinkAt = 5;
        }
        internal bool Low { get { return lowBlink && connected && battery >= 0 && battery <= lowBlinkAt; } }
        internal bool CanBlink { get { return Low && (motion == "full" || motion == "light"); } }
        internal int HalfCycle { get { return blueLamp && fadeHs && battery <= 5 ? 500 : 800; } }
        internal Color Frame(bool soft)
        {
            if (!soft || !Low) return Accent;
            if (blueLamp) return motion == "light" || IsCharging
                ? Color.FromArgb(255,132,132) : Color.FromArgb(128,0,0);
            return motion == "light" || IsCharging ? Color.FromArgb(255,131,137) : Color.FromArgb(255,166,166);
        }
        internal Color Accent {
            get {
                if (blueLamp)
                {
                    if (!connected || !battery.HasValue || battery < 0 || battery > 100) return BatteryTint(null);
                    // Hardware may hold the last confirmed color while smoothing a new reading.
                    // A low-charge warning always takes priority over an older color.
                    int rgb24 = Low || battery <= 5 ? 0xff0000 : ledColor ?? ChargePalette.BlueRed(battery.Value,fadeHs);
                    return Color.FromArgb(rgb24 >> 16, (rgb24 >> 8) & 255, rgb24 & 255);
                }
                if (Low) return Color.FromArgb(255,78,91);
                if(!connected || !battery.HasValue || chargePalette==null || !chargePalette.Valid())
                    return BatteryTint(connected ? battery : null);
                int[] rgb=chargePalette.Rgb(battery.Value);
                if(rgb[0]+rgb[1]+rgb[2]==0)return Muted;
                Func<int,int> screen=v=>Math.Min(255,(v*255+31)/63);
                return Color.FromArgb(screen(rgb[0]),screen(rgb[1]),screen(rgb[2]));
            }
        }
        internal bool IsCharging { get { return connected && charging == true; } }
        internal string BatteryLabel { get { return IsCharging ? "ЗАРЯДКА" : "ЗАРЯД"; } }
        internal string StatusLabel { get { return Low ? "НИЗКИЙ ЗАРЯД" : BatteryLabel; } }
        internal string Text
        {
            get
            {
                if (!connected) return "R5 ULTRA PRO · Нет связи";
                if (Low)
                {
                    string status = "R5 · " + (wired ? "USB" : "2,4 ГГц") + " · Низкий заряд " + battery + "%" + (IsCharging ? " ⚡" : "");
                    var details = new List<string>();
                    if (profile.HasValue) details.Add("П" + profile);
                    if (dpi.HasValue) details.Add(dpi + " DPI");
                    if (hz.HasValue) details.Add(hz + " Гц");
                    return status + (details.Count == 0 ? "" : "\n" + string.Join(" · ",details));
                }
                string text = "R5 ULTRA  ·  " + (wired ? "USB" : "2,4 ГГц");
                if (battery.HasValue) text += "   " + battery + "%";
                if (IsCharging) text += " ⚡";
                string detail = "";
                if (profile.HasValue) detail = "Профиль " + profile;
                if (dpi.HasValue) detail += "   " + dpi + " DPI";
                if (hz.HasValue) detail += "   " + hz + " Гц";
                if (detail.Length > 0) text += "\n" + detail.Trim();
                return text.Length <= 63 ? text : text.Substring(0, 63);
            }
        }
    }

    public Companion(Form owner, string dataDir, Action show, Action quit, Action toggleOverlay)
    {
        this.owner = owner;
        log = new BatteryLog(dataDir, Now());
        menu = new ContextMenuStrip {
            BackColor = Ink, ForeColor = Color.White, ShowImageMargin = true,
            Renderer = menuRenderer, Padding = new Padding(3)
        };
        menu.Items.Add(new ToolStripMenuItem("Открыть R5 Ultra Pro", null, (s,e) => show()));
        overlayButton = new ToolStripMenuItem("Игровой оверлей", null, (s,e) => toggleOverlay());
        menu.Items.Add(overlayButton);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Выход", null, (s,e) => quit()));
        foreach (ToolStripItem item in menu.Items) if (item is ToolStripMenuItem)
            item.Padding = new Padding(0,5,0,5);
        tray = new NotifyIcon { Text = "R5 ULTRA PRO", ContextMenuStrip = menu };
        tray.MouseClick += (s,e) => { if (!disposed && e.Button == MouseButtons.Left) show(); };
        tray.BalloonTipClicked += (s,e) => { if (!disposed) show(); };
        blink.Tick += (s,e) => UpdatePhase();
        SetIcon(new Reading(),false);
        tray.Visible = true;
    }

    public void Update(string json)
    {
        if (disposed) return;
        var state = Json.Deserialize<Reading>(json) ?? new Reading();
        state.Validate();
        current = state;
        menuRenderer.SetPalette(state);
        UpdatePhase();
        tray.Text = state.Text;
        int warning = log.Observe(state, Now());
        if (warning > 0)
        {
            tray.ShowBalloonTip(7000, "R5 Ultra · Заряд " + state.battery + "%",
                warning == 10 ? "Подключите мышь к зарядке в ближайшее время." :
                                "Заряд мыши на исходе. Подготовьте кабель USB-C.",
                warning == 10 ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
        overlayButton.Checked = state.overlay;
        if (state.overlay)
        {
            if (hud == null || hud.IsDisposed) hud = new Overlay(owner);
            hud.Display(state,softIcon != null && tray.Icon == softIcon);
        }
        else if (hud != null)
        {
            hud.Dispose();
            hud = null;
        }
    }

    private static long Now() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
    public string History() { return log.GetJson(Now()); }

    [DllImport("user32.dll", EntryPoint="SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
    internal static bool SoftPhase(long now, int halfCycle = 800) { return now % (2 * halfCycle) >= halfCycle; }
    // Both surfaces share a UTC-aligned clock. A tick only swaps cached artwork,
    // so it never polls the mouse, records history or generates notifications.
    private void UpdatePhase()
    {
        if (disposed || current == null) return;
        blink.Stop();
        int enabled;
        bool animate = current.CanBlink && !SystemInformation.HighContrast &&
            SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */,0,out enabled,0) && enabled != 0;
        long now = Now();
        int halfCycle = current.HalfCycle;
        bool soft = animate && SoftPhase(now, halfCycle);
        if (animate)
        {
            blink.Interval = Math.Max(16, halfCycle - (int)(now % halfCycle));
            blink.Start();
        }
        SetIcon(current,soft);
        if (hud != null && !hud.IsDisposed) hud.SetPhase(soft);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        blink.Dispose();
        if (hud != null) hud.Dispose();
        tray.Visible = false;
        tray.Dispose();
        if (currentIcon != null) currentIcon.Dispose();
        if (softIcon != null) softIcon.Dispose();
        menu.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    private void SetIcon(Reading s, bool soft)
    {
        string key = s.Accent.ToArgb() + "/" + s.battery + "/" + s.IsCharging + "/" + s.Low + "/" + s.motion + "/" + s.blueLamp + "/" + s.fadeHs;
        if (key != iconKey)
        {
            var next = MakeIcon(s);
            var alternate = s.CanBlink ? DrawIcon(s,s.Frame(true)) : null;
            tray.Icon = soft ? alternate : next;
            if (currentIcon != null) currentIcon.Dispose();
            if (softIcon != null) softIcon.Dispose();
            currentIcon = next;
            softIcon = alternate;
            iconKey = key;
        }
        var frame = soft ? softIcon : currentIcon;
        if (tray.Icon != frame) tray.Icon = frame;
    }

    private static GraphicsPath Rounded(RectangleF r, float d)
    {
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Icon MakeIcon(Reading s) { return DrawIcon(s,s.Accent); }
    private static Icon DrawIcon(Reading s, Color tint)
    {
        using (var bmp = new Bitmap(32,32))
        using (var g = Graphics.FromImage(bmp))
        using (var surface = Rounded(new RectangleF(0,1,32,30),9))
        using (var accent = new SolidBrush(tint))
        using (var ink = new SolidBrush(s.blueLamp ? Numerals(tint) : Ink))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.FillPath(accent, surface);
            if (s.battery.HasValue)
            {
                using (var font = new Font("Segoe UI", s.battery == 100 ? 16f : s.IsCharging ? 20f : 23f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fmt = new StringFormat(StringFormat.GenericTypographic)
                    { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                    g.DrawString(s.battery.Value.ToString(), font, ink, new PointF(16,s.IsCharging ? 11.9f : 15.2f), fmt);
                if (s.IsCharging)
                    g.FillPolygon(ink,new[]{new Point(15,21),new Point(21,21),new Point(17,24),
                        new Point(21,24),new Point(12,30),new Point(15,26),new Point(11,26)});
            }
            else
            {
                using (var fin = new GraphicsPath())
                {
                    fin.AddBezier(3,24,10,20,13,9,24,6);
                    fin.AddBezier(24,6,20,15,21,21,29,24);
                    fin.CloseFigure();
                    g.FillPath(ink, fin);
                }
            }
            IntPtr h = bmp.GetHicon();
            try { using (var temp = Icon.FromHandle(h)) return (Icon)temp.Clone(); }
            finally { DestroyIcon(h); }
        }
    }

    private sealed class MenuRenderer : ToolStripSystemRenderer
    {
        private Color selected = Lime;
        private Color highlight = Color.FromArgb(42,49,42);
        internal void SetPalette(Reading state)
        {
            selected = state.blueLamp ? OnDark(state.Accent) : Lime;
            highlight = state.blueLamp ? Color.FromArgb(37,39,48) : Color.FromArgb(42,49,42);
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        { e.Graphics.Clear(Ink); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        { using (var p = new Pen(Hairline)) e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected) using (var b = new SolidBrush(highlight))
                e.Graphics.FillRectangle(b,0,0,e.Item.Width,e.Item.Height);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        { e.TextColor = e.Item.Selected ? selected : Color.White; base.OnRenderItemText(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle a = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(selected)) e.Graphics.FillEllipse(b,a.X+a.Width/2-4,a.Y+a.Height/2-4,8,8);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        { using (var p = new Pen(Hairline)) e.Graphics.DrawLine(p,6,3,e.Item.Width-6,3); }
    }

    // Nothing is injected into games. Windows composites a separate, non-activating layered form.
    private sealed class Overlay : Form
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
        private readonly Form main;
        private readonly Timer timer;
        private Reading data;
        private bool soft;
        private float scale;
        private const int BaseWidth = 344, BaseHeight = 58;
        internal Overlay(Form parent)
        {
            main = parent;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Ink;
            Opacity = 0.96;
            Text = "R5 Ultra Pro · Оверлей";
            timer = new Timer { Interval = 1250 };
            timer.Tick += (s,e) => AdjustPosition();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00080000 | 0x00000080 | 0x00000020;
                return cp;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
            if (m.Msg == 0x0021) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && timer != null) timer.Dispose();
            base.Dispose(disposing);
        }
        internal void SetPhase(bool next)
        {
            if (soft == next) return;
            soft = next;
            Invalidate();
        }
        internal void Display(Reading state, bool phase)
        {
            data = state;
            soft = phase;
            AdjustPosition();
            if (!Visible) { Show(); timer.Start(); }
            Invalidate();
        }
        private void AdjustPosition()
        {
            IntPtr active = GetForegroundWindow();
            if (active == IntPtr.Zero && main != null && !main.IsDisposed && main.IsHandleCreated)
                active = main.Handle;
            var area = Screen.FromHandle(active).WorkingArea;
            float factor = 1;
            try
            {
                var dpi = GetDpiForWindow(Handle);
                if (dpi > 0) factor = Math.Max(1f, dpi / 96f);
            }
            catch (EntryPointNotFoundException) { }
            factor = Math.Min(factor, area.Width / (BaseWidth + 32f));
            int margin = (int)Math.Round(factor * 16);
            int w = (int)Math.Round(BaseWidth * factor), h = (int)Math.Round(BaseHeight * factor);
            string corner = data.corner;
            int x = (corner == "tl" || corner == "bl") ? area.Left + margin : area.Right - margin - w;
            int y = (corner == "bl" || corner == "br") ? area.Bottom - margin - h : area.Top + margin;
            var bounds = new Rectangle(x,y,w,h);
            if (Bounds != bounds) Bounds = bounds;
            if (scale != factor)
            {
                scale = factor;
                using (var path = Rounded(new RectangleF(0,0,w,h),20*scale)) Region = new Region(path);
                Invalidate();
            }
        }
        private static string Number(int? value) { return value.HasValue ? value.ToString() : "—"; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (data == null || scale <= 0) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scale,scale);
            Color tint = data.Frame(soft);
            bool badge = data.blueLamp && data.connected && data.battery.HasValue;
            using (var edge = Rounded(new RectangleF(.5f,.5f,BaseWidth-1,BaseHeight-1),20))
            using (var border = new Pen(Hairline))
            using (var accent = new SolidBrush(data.blueLamp ? OnDark(tint) : tint))
            using (var fill = new SolidBrush(tint))
            using (var percentage = new SolidBrush(badge ? Numerals(tint) : accent.Color))
            using (var label = new SolidBrush(Muted))
            using (var title = new Font("Segoe UI",17,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var value = new Font("Segoe UI Semibold",17,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center })
            {
                g.DrawPath(border,edge);
                g.DrawString("R5",title,accent,29,8,format);
                g.DrawString("PRO",small,label,29,32,format);
                g.DrawLine(border,57,12,57,46);
                if (!data.connected)
                {
                    g.DrawString("Нет связи с мышью",value,label,199,16,format);
                    return;
                }
                float[] xs = data.Low ? new float[]{97,161,219,297} : new float[]{98,175,243,306};
                string[] labels = { "DPI", "ГЦ", "ПРОФИЛЬ", data.StatusLabel };
                string[] values = { Number(data.dpi), Number(data.hz), Number(data.profile),
                    Number(data.battery) + (data.battery.HasValue ? "%" : "") };
                for (int i=0; i<4; i++)
                {
                    bool warning = i == 3 && data.Low;
                    g.DrawString(labels[i],small,warning ? accent : label,xs[i],9,format);
                    bool bolt = warning && data.IsCharging;
                    if (i==3 && badge)
                    {
                        using (var pill = Rounded(new RectangleF(xs[i]-29,23,58,25),12))
                            g.FillPath(fill,pill);
                    }
                    g.DrawString(values[i],value,i==3 ? percentage : Brushes.White,xs[i] - (bolt ? 7 : 0),24,format);
                    if (bolt)
                        g.FillPolygon(percentage,new[]{new Point(313,28),new Point(319,28),new Point(315,34),
                            new Point(320,34),new Point(311,44),new Point(314,37),new Point(309,37)});
                }
            }
        }
    }

    // One point on change and a five-minute heartbeat. No interpolation across disconnects.
    internal sealed class BatteryLog
    {
        private const long Minute = 60000L, Lifetime = 30L*24*60*Minute;
        private readonly string path;
        private readonly List<Point> samples = new List<Point>();
        private readonly List<Point> session = new List<Point>();
        private long lastReading;
        private int warned;
        private int? remaining;
        private bool hasValidReading;

        public sealed class Point
        {
            public long time { get; set; }
            public int battery { get; set; }
            public bool? charging { get; set; }
        }
        public sealed class Disk
        {
            public List<Point> points { get; set; }
            public int warned { get; set; }
        }

        internal BatteryLog(string dir, long now)
        {
            path = Path.Combine(dir, "battery-history.json");
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 1500000L) return;
                var saved = Json.Deserialize<Disk>(File.ReadAllText(path,Encoding.UTF8));
                if (saved == null || saved.points == null) return;
                foreach (var p in saved.points)
                {
                    if (p == null || p.time < now-Lifetime || p.time > now || p.battery < 0 || p.battery > 100) continue;
                    if (samples.Count == 0 || p.time > samples[samples.Count-1].time) samples.Add(p);
                }
                if (samples.Count > 0 && (saved.warned == 10 || saved.warned == 20))
                    warned = saved.warned;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is InvalidOperationException || ex is FormatException || ex is OverflowException) { }
        }
        private void Save()
        {
            string tmp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string json = Json.Serialize(new Disk { points = samples, warned = warned });
                File.WriteAllText(tmp,json,new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            { /* Ignore a read-only data directory. In-memory history remains available. */ }
        }
        private bool Trim(long now)
        {
            int removed = samples.RemoveAll(p => p.time < now-Lifetime || p.time > now);
            if (samples.Count > 16000)
            {
                // Keep recent values in full and compact the oldest half if the sensor is noisy.
                for (int n=7999;n>0;n-=2) samples.RemoveAt(n);
                removed++;
            }
            if (samples.Count == 0) warned = 0;
            return removed != 0;
        }
        internal int Observe(Reading state, long now)
        {
            bool save = Trim(now);
            if (!state.connected || !state.battery.HasValue)
            {
                session.Clear();
                hasValidReading = false;
                remaining = null;
                if (save) Save();
                return 0;
            }
            var entry = new Point { time=now, battery=state.battery.Value, charging=state.charging };
            Point last = samples.Count == 0 ? null : samples[samples.Count-1];
            if (!hasValidReading || last == null || entry.charging != last.charging ||
                last.battery != entry.battery || now-last.time >= 5*Minute)
            {
                if (last == null || entry.time > last.time) samples.Add(entry);
                else samples[samples.Count-1] = entry;
                save = true;
            }
            hasValidReading = true;
            Estimate(entry,state.wired);
            int oldWarning = warned, notify = 0;
            if (entry.charging == true || entry.battery > 22) warned = 0;
            else if (warned == 10 && entry.battery > 12) warned = 20;
            if (state.alerts && !state.wired && entry.charging != true)
            {
                if (entry.battery <= 10 && warned != 10) notify = warned = 10;
                else if (entry.battery <= 20 && warned == 0) notify = warned = 20;
            }
            if (save || oldWarning != warned) Save();
            return notify;
        }

        // A session fit, not a manufacturer capacity estimate. Reject flat, noisy or discontinuous data.
        private void Estimate(Point current, bool wired)
        {
            long now = current.time;
            if (wired || current.charging != false || now <= lastReading || now-lastReading > 3*Minute ||
                (session.Count > 0 && Math.Abs(session[session.Count-1].battery-current.battery)>10))
            {
                session.Clear();
                remaining = null;
            }
            lastReading = now;
            if (wired || current.charging != false) return;
            if (session.Count > 0 && now-session[session.Count-1].time < Minute) return;
            session.Add(current);
            session.RemoveAll(p => p.time < now-6*60*Minute);
            remaining = null;
            int n = session.Count;
            if (n < 12 || now-session[0].time < 30*Minute || session[0].battery-current.battery < 3) return;
            int steps = 0;
            double sx=0, sy=0, sxx=0, sxy=0, syy=0;
            for (int i=0; i<n; i++)
            {
                var p = session[i];
                if (i > 0 && p.battery < session[i-1].battery) steps++;
                double x=(p.time-session[0].time)/(double)Minute, y=p.battery;
                sx+=x; sy+=y; sxx+=x*x; sxy+=x*y; syy+=y*y;
            }
            double xx=n*sxx-sx*sx, xy=n*sxy-sx*sy, yy=n*syy-sy*sy;
            if (steps<3 || xx<=0 || yy<=0 || xy>=0 || xy*xy/(xx*yy)<0.75) return;
            double minutes = current.battery*xx/(-xy);
            if (minutes > 0 && minutes <= 30*24*60) remaining = (int)Math.Ceiling(minutes);
        }

        internal string GetJson(long now)
        {
            if (Trim(now)) Save();
            var visible = samples;
            if (samples.Count > 1000)
            {
                visible = new List<Point>(1000);
                // Preserve the most recent 250 events and sample older entries uniformly by index.
                for (int i=0; i<750; i++) visible.Add(samples[i*(samples.Count-250)/750]);
                visible.AddRange(samples.GetRange(samples.Count-250,250));
            }
            int? forecast = now-lastReading > 3*Minute || now<lastReading ? null : remaining;
            return Json.Serialize(new { points = visible, remainingMinutes = forecast });
        }
    }
}
