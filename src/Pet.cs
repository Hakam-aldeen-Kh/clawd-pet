// The desktop pet window: behaviour, moods, physics, Claude status, bubbles and tray.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

enum Act { Idle, Look, Walk, Run, Sit, Sleep, Yawn, Dance, Juggle, Read, Wave, Peek, Chase, Hiccup, Jump, Eat, Dizzy, Petted, ClimbWindow, JumpDown, Climb, Coffee, Ball,
    Plane, Sneeze, Workout, Whistle, Pounce, Sulk, Hide, Friend, Find, Hookah }

class Particle
{
    public float X, Y, VX, VY;
    public int Life, MaxLife, Kind; // 0 confetti, 1 heart, 2 z, 3 !, 4 note, 5 dust, 7 crumb, 8 steam, 9 rain, 10 snow, 11 smoke puff, 12 smoke ring
    public int Seed;                // gives each smoke puff its own ragged edge
    public Color C;
}

partial class PetForm : Form
{
    static readonly Color Key = Color.FromArgb(255, 0, 255);
    static readonly Color Ink = Color.FromArgb(28, 24, 22);
    static readonly Color Paper = Color.FromArgb(252, 250, 245);
    static readonly Color PaperLine = Color.FromArgb(44, 40, 38);
    static readonly Color Muted = Color.FromArgb(112, 104, 98);

    public readonly Config Cfg;
    readonly Random rnd = new Random();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    NotifyIcon tray;
    ContextMenuStrip menu;
    ToolStripMenuItem miHeader, miShow, miPomo, miMute;
    readonly List<ToolStripMenuItem> modeItems = new List<ToolStripMenuItem>();
    Icon icoIdle, icoWorking, icoWaiting, icoDone;
    SettingsForm settings;
    EventWaitHandle quitEvent, settingsEvent, doEvent;

    // geometry
    int S = 5, W, H, appliedSize = -1;
    float K = 1f;
    Rectangle wa;
    float px, py, vx, vy, hop, hopV;
    bool flying, thrown;
    int dir = 1;

    // behaviour
    Act act = Act.Idle;
    Act forcedAct = (Act)(-1);   // an action the user asked for runs even while Claude is working
    int actT, actLen = 60, phase;
    float targetX;
    int frame, blinkT = 80, lookT, thoughtT, thoughtCooldown = 900, saveT, maxImpact;
    string thought;
    readonly Pose pose = new Pose();

    // mouse
    bool mouseDown, dragging;
    Point downPt, grab;
    readonly List<KeyValuePair<Point, int>> dragTrail = new List<KeyValuePair<Point, int>>();
    int petLastX, petDir;
    readonly List<int> petFlips = new List<int>();
    int hoverT, infoT;

    // status
    List<Sess> sessions = new List<Sess>();
    readonly Dictionary<string, string> seenState = new Dictionary<string, string>();
    readonly Dictionary<string, long> seenTicks = new Dictionary<string, long>();
    readonly Dictionary<string, long> seenSince = new Dictionary<string, long>();
    bool firstScan = true, autoHidden;
    int celebrateT, doneT;
    string[] doneLines;
    readonly List<Particle> particles = new List<Particle>();
    bool openSettingsSoon;

    public PetForm()
    {
        Cfg = Config.Load();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Text = "Clawd";
        AutoScaleMode = AutoScaleMode.None;

        using (Graphics g = CreateGraphics()) K = g.DpiX / 96f;
        Theme.K = K;
        BuildIcons();
        BuildTray();
        ApplySize();

        // come back on the screen it was on last time (it may be gone: then the primary one)
        Screen home = Screen.PrimaryScreen;
        foreach (Screen sc in Screen.AllScreens) if (sc.DeviceName == Cfg.Screen) home = sc;
        wa = home.WorkingArea;
        px = wa.Left + wa.Width * (float)Cfg.HomeX - W / 2f;
        py = wa.Top - H / 2f;
        flying = true;
        SetBounds((int)px, (int)py, W, H);

        Cfg.Changed += ApplyConfig;
        Usage.Start();

        timer.Interval = 15;
        timer.Tick += (s, e) => FrameLoop();
        timer.Start();

        quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName);
        settingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.SettingsEventName);
        doEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.DoEventName);
        Thread qt = new Thread(() =>
        {
            WaitHandle[] hs = { quitEvent, settingsEvent, doEvent };
            while (true)
            {
                int i;
                try { i = WaitHandle.WaitAny(hs); } catch { Thread.Sleep(1000); continue; }
                if (i == 0) { Post(ExitApp); Thread.Sleep(3000); Environment.Exit(0); }
                // one failed BeginInvoke used to end this thread for good, so quit / settings / do stopped working
                if (i == 1) Post(OpenSettings); else Post(DoCommand);
            }
        });
        qt.IsBackground = true;
        qt.Start();
        StartWatchdog();
        WatchSessions();
        ApplyHotkeys();
        StartUpdateChecks();
        FunInit();
        SystemEvents.DisplaySettingsChanged += (s, e) => displaysChanged = true;
    }

    // ---------------------------------------------------------------- screens

    Screen[] screens;
    volatile bool displaysChanged;

    Screen[] Screens()
    {
        if (screens == null) screens = Screen.AllScreens;
        return screens;
    }

    /// A monitor was added, removed or rearranged: if the pet is now off every screen, drop it on the primary one.
    void OnDisplaysChanged()
    {
        displaysChanged = false;
        screens = null;
        Point c = new Point((int)px + W / 2, (int)py + H - 2);
        foreach (Screen sc in Screens()) if (sc.Bounds.Contains(c)) return;
        wa = Screen.PrimaryScreen.WorkingArea;
        px = wa.Left + wa.Width * 0.72f - W / 2f;
        py = wa.Top - H / 2f;
        vx = vy = 0;
        flying = true;
        onPlatform = false;
        climbSide = 0;
    }

    // a hook wrote a session file: scan on the next step instead of waiting for the poll
    volatile bool sessionsChanged;
    FileSystemWatcher sessWatcher;

    void WatchSessions()
    {
        try
        {
            Directory.CreateDirectory(Paths.Sessions);
            sessWatcher = new FileSystemWatcher(Paths.Sessions, "*.txt");
            sessWatcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite;
            FileSystemEventHandler h = (s, e) => sessionsChanged = true;
            sessWatcher.Changed += h; sessWatcher.Created += h; sessWatcher.Deleted += h;
            sessWatcher.Renamed += (s, e) => sessionsChanged = true;
            sessWatcher.Error += (s, e) => { try { sessWatcher.EnableRaisingEvents = false; sessWatcher.EnableRaisingEvents = true; } catch { } };
            sessWatcher.EnableRaisingEvents = true;
        }
        catch { }   // the 0.6 s poll still runs
    }

    /// BeginInvoke that never throws on the calling thread.
    void Post(MethodInvoker m)
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(m); } catch { }
    }

    // ---------------------------------------------------------------- watchdog
    // The frame loop is what reads the session files. It was seen to stop for hours while the process lived on,
    // so the pet stopped following Claude Code. A background thread watches its heartbeat: it logs where the UI
    // thread is stuck, tries to kick the timer, and if the loop stays dead it restarts the pet.

    volatile int beat = Environment.TickCount;

    void Heartbeat() { beat = Environment.TickCount; }

    void StartWatchdog()
    {
        Thread ui = Thread.CurrentThread;
        Thread w = new Thread(() =>
        {
            bool logged = false;
            int last = Environment.TickCount;
            while (true)
            {
                Thread.Sleep(2000);
                int now = Environment.TickCount;
                // the machine slept: give the UI thread time to wake up as well
                if (now - last > 10000) beat = now;
                last = now;
                int stall = now - beat;
                if (stall < 8000) { logged = false; continue; }
                if (!logged)
                {
                    logged = true;
                    Log("frame loop stalled " + stall / 1000 + "s\n" + StackOf(ui));
                    Post(() => { timer.Stop(); timer.Start(); });
                }
                if (stall > 30000)
                {
                    Log("frame loop still stalled after " + stall / 1000 + "s, restarting");
                    Restart();
                    return;
                }
            }
        });
        w.IsBackground = true;
        w.Priority = ThreadPriority.AboveNormal;
        w.Start();
    }

    static void Log(string msg)
    {
        try { Directory.CreateDirectory(Paths.Data); File.AppendAllText(Path.Combine(Paths.Data, "error.log"), DateTime.Now.ToString("s") + " " + msg + "\n\n"); } catch { }
    }

#pragma warning disable 618
    static string StackOf(Thread t)
    {
        try
        {
            t.Suspend();
            try { return new System.Diagnostics.StackTrace(t, false).ToString(); }
            finally { t.Resume(); }
        }
        catch (Exception ex) { return "(no stack: " + ex.Message + ")"; }
    }
#pragma warning restore 618

    void Restart()
    {
        try { tray.Visible = false; } catch { }
        try
        {
            // CreateProcess, not ShellExecute: ShellExecute from this background (MTA) thread is
            // asynchronous and is lost when the process exits right after
            System.Diagnostics.ProcessStartInfo si = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,
                "restart " + System.Diagnostics.Process.GetCurrentProcess().Id);
            si.UseShellExecute = false;
            System.Diagnostics.Process.Start(si);
        }
        catch { }
        Environment.Exit(3);
    }

    public void OpenSettingsSoon() { openSettingsSoon = true; }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000 | 0x8 | 0x80000; // TOOLWINDOW | NOACTIVATE | TOPMOST | LAYERED
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (JustUpdated) Nudge(new[] { "تحدّثت لـ v" + Program.Version, "شكراً ♥" }, IcoStar, Theme.Accent, 220);
        if (Cfg.Hidden) Hide();
        if (openSettingsSoon) OpenSettings();
    }

    // ================================================================ setup

    void ApplySize()
    {
        if (appliedSize == Cfg.Size) return;
        appliedSize = Cfg.Size;
        int[] bases = { 3, 4, 5, 7 };
        S = Math.Max(2, (int)Math.Round(bases[Cfg.Size] * K));
        W = Math.Max(Theme.Px(660), 64 * S);
        H = Theme.Px(420) + 20 * S;
        if (IsHandleCreated)
        {
            py = wa.Bottom - H;
            SetBounds((int)px, (int)py, W, H);
        }
    }

    void BuildIcons()
    {
        Skin sk = Skins.All[Cfg.Skin];
        Icon[] old = { icoIdle, icoWorking, icoWaiting, icoDone };
        icoIdle = Sprite.MakeIcon(sk, 0, Color.Empty);
        icoWorking = Sprite.MakeIcon(sk, 0, Theme.Yellow);
        icoWaiting = Sprite.MakeIcon(sk, 0, Theme.Red);
        icoDone = Sprite.MakeIcon(sk, 0, Theme.Green);
        if (tray != null) { tray.Icon = icoIdle; UpdateTray(); }
        foreach (Icon i in old) if (i != null) try { i.Dispose(); } catch { }
    }

    int lastSkin = -1;
    void ApplyConfig()
    {
        ApplySize();
        if (lastSkin != Cfg.Skin) { lastSkin = Cfg.Skin; BuildIcons(); }
        if (Cfg.Hidden != !Visible && !autoHidden) SetHidden(Cfg.Hidden, false);
        foreach (ToolStripMenuItem mi in modeItems) mi.Checked = (int)mi.Tag == (int)Cfg.Mode;
        if (act != Act.Sleep && Cfg.Mode == Mode.Focus) StartAct(Act.Idle);
    }

    ToolStripMenuItem Item(string text, Action a)
    {
        ToolStripMenuItem mi = new ToolStripMenuItem(text);
        mi.Click += (s, e) => a();
        return mi;
    }

    void BuildTray()
    {
        lastSkin = Cfg.Skin;
        menu = new ContextMenuStrip();
        menu.RightToLeft = RightToLeft.Yes;
        menu.Renderer = new DarkMenuRenderer();
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;
        menu.Font = Theme.Font(9.5f, false);
        menu.ForeColor = Theme.Fg;

        miHeader = new ToolStripMenuItem("Clawd") { Enabled = false };
        miShow = Item("إخفاء", () => SetHidden(!Cfg.Hidden, true));

        ToolStripMenuItem acts = new ToolStripMenuItem("اعمل حركة");
        acts.DropDown.RightToLeft = RightToLeft.Yes;
        acts.DropDownItems.AddRange(new ToolStripItem[] {
            Item("ارقص", () => Try(Act.Dance)),
            Item("العب بالطابات", () => Try(Act.Juggle)),
            Item("اقرا كتاب", () => Try(Act.Read)),
            Item("نط", () => Try(Act.Jump)),
            Item("سلّم (لوّح)", () => Try(Act.Wave)),
            Item("الحق الماوس", () => Try(Act.Chase)),
            Item("اتخبى وطلّ", () => Try(Act.Peek)),
            Item("اطلع على النافذة", () => Try(onPlatform ? Act.JumpDown : Act.ClimbWindow)),
            Item("تسلّق الحيط", () => Try(Act.Climb)),
            Item("اشرب قهوة", () => Try(Act.Coffee)),
            Item("اعمل طيارة ورق", () => Try(Act.Plane)),
            Item("اعطس", () => Try(Act.Sneeze)),
            Item("تمرّن", () => Try(Act.Workout)),
            Item("دخّن شيشة", () => Try(Act.Hookah)),
            Item("صفّر وتمشّى", () => Try(Act.Whistle)),
            Item("انقض عالماوس", () => Try(Act.Pounce)),
            Item("نادي صاحبك", () => Try(Act.Friend)),
            Item("دوّر على شي", () => Try(Act.Find)),
            Item("نام / فيق", () => Try(act == Act.Sleep ? Act.Idle : Act.Sleep)),
        });
        StyleDrop(acts);

        ToolStripMenuItem modes = new ToolStripMenuItem("الوضع");
        for (int i = 0; i < Config.ModeNames.Length; i++)
        {
            int m = i;
            ToolStripMenuItem mi = Item(Config.ModeNames[i], () => { Cfg.Mode = (Mode)m; Cfg.Touch(); });
            mi.Tag = i;
            mi.Checked = (int)Cfg.Mode == i;
            modeItems.Add(mi);
            modes.DropDownItems.Add(mi);
        }
        StyleDrop(modes);

        menu.Items.AddRange(new ToolStripItem[] {
            miHeader, new ToolStripSeparator(),
            miShow,
            Item("الإعدادات…", OpenSettings),
            Item("شو الوضع؟", () => { if (Cfg.Hidden) SetHidden(false, true); infoT = 150; }),
            new ToolStripSeparator(),
            Item("اعطيه كوكيز (اسحبها لعنده)", StartCookie),
            Item("ارميله طابة", StartBall),
            Item("ارميله كرة ثلج", StartSnowball),
            Item("العب غمّيضة", () => Try(Act.Hide)),
            Item("ملخص اليوم", ShowSummary),
            miPomo = Item("مؤقت تركيز", TogglePomo),
            miMute = Item("كتم الأصوات", () => { Cfg.Muted = !Cfg.Muted; Cfg.Touch(); }),
            acts, modes,
            miUpdate = Item("حدّث", StartUpdate),
            new ToolStripSeparator(),
            Item("إغلاق", ExitApp) });
        menu.Opening += (s, e) =>
        {
            miHeader.Text = Cfg.Name + " · " + Config.MoodName(CurrentMood());
            miShow.Text = Cfg.Hidden ? "إظهار" : "إخفاء";
            miMute.Checked = Cfg.Muted;
            miUpdate.Visible = pendingUpdate != null;
            miPomo.Text = PomoActive ? "وقّف مؤقت التركيز (" + PomoLeft() + ")" : "مؤقت تركيز " + Config.PomoMinutes[Cfg.PomoLen] + " دقيقة";
        };

        tray = new NotifyIcon();
        tray.Icon = icoIdle;
        tray.Text = Cfg.Name;
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) TrayToggle(); };
        tray.BalloonTipClicked += (s, e) => { if (Cfg.Hidden) SetHidden(false, true); };
    }

    static void StyleDrop(ToolStripMenuItem mi)
    {
        ToolStripDropDownMenu dd = mi.DropDown as ToolStripDropDownMenu;
        if (dd == null) return;
        dd.RightToLeft = RightToLeft.Yes;
        dd.Renderer = new DarkMenuRenderer();
        dd.ShowImageMargin = false;
        dd.ShowCheckMargin = true;
        dd.Font = Theme.Font(9.5f, false);
    }

    public void SetHidden(bool h, bool save)
    {
        Cfg.Hidden = h;
        if (h) Hide();
        else if (!autoHidden) { Show(); hopV = 1.4f * S; }
        if (save) Cfg.Touch();
    }

    public void OpenSettings()
    {
        if (settings == null || settings.IsDisposed) settings = new SettingsForm(this);
        settings.Show();
        try
        {
            string pf = Path.Combine(Paths.Data, "page.txt");
            if (File.Exists(pf)) { int pg; if (int.TryParse(File.ReadAllText(pf).Trim(), out pg)) settings.SelectPage(pg); File.Delete(pf); }
        }
        catch { }
        settings.TopMost = true; settings.TopMost = false;
        if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
        settings.Activate();
    }

    void ShowMenu()
    {
        // NotifyIcon's own routine brings the menu to the foreground so it closes when clicking elsewhere
        try
        {
            System.Reflection.MethodInfo mi = typeof(NotifyIcon).GetMethod("ShowContextMenu",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (mi != null) { mi.Invoke(tray, null); return; }
        }
        catch { }
        menu.Show(Cursor.Position);
    }

    public void ExitApp()
    {
        timer.Stop();
        try { UnregisterHotKey(Handle, HkJump); UnregisterHotKey(Handle, HkHide); } catch { }
        Cfg.Save();
        tray.Visible = false;
        tray.Dispose();
        Application.Exit();
    }

    // ================================================================ startup / hooks / sessions API

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool IsStartup()
    {
        try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("ClawdPet") != null; }
        catch { return false; }
    }

    public void SetStartup(bool on)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("ClawdPet", "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue("ClawdPet", false);
            }
        }
        catch { }
    }

    public bool HooksInstalled()
    {
        try
        {
            return File.Exists(Paths.ClaudeSettings) &&
                File.ReadAllText(Paths.ClaudeSettings).IndexOf("ClawdPet.exe", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch { return false; }
    }

    public void ClearSessions()
    {
        try { foreach (string f in Directory.GetFiles(Paths.Sessions, "*.txt")) File.Delete(f); } catch { }
        sessions = new List<Sess>();
        UpdateTray();
    }

    public List<Sess> LiveSessions()
    {
        List<Sess> live = new List<Sess>();
        foreach (Sess s in sessions) if (s.State != "stale") live.Add(s);
        live.Sort((a, b) => b.Ticks.CompareTo(a.Ticks));
        return live;
    }

    // ================================================================ moods & actions

    public Mood CurrentMood()
    {
        if (celebrateT > 0) return Mood.Excited;
        if (Count("working") > 0) return Mood.Busy;
        switch (Cfg.Mode)
        {
            case Mode.Playful: return Mood.Happy;
            case Mode.Calm: return Mood.Normal;
            case Mode.Sleepy: return Mood.Sleepy;
            case Mode.Party: return Mood.Excited;
            case Mode.Focus: return Mood.Normal;
        }
        if (Cfg.Energy < 20) return Mood.Sleepy;
        if (Cfg.Full < 20) return Mood.Hungry;
        if (Cfg.Happy > 72) return Mood.Happy;
        if (Cfg.Happy < 30) return Mood.Bored;
        return Mood.Normal;
    }

    static string BehaviourKey(Act a)
    {
        switch (a)
        {
            case Act.Dance: return "dance";
            case Act.Juggle: return "juggle";
            case Act.Read: return "read";
            case Act.Sleep: return "sleep";
            case Act.Yawn: return "yawn";
            case Act.Wave: return "wave";
            case Act.Run: return "run";
            case Act.Chase: return "chase";
            case Act.Peek: return "peek";
            case Act.Hiccup: return "hiccup";
            case Act.ClimbWindow: return "windows";
            case Act.Climb: return "climb";
            case Act.Coffee: return "coffee";
            default: return FunKey(a);
        }
    }

    bool CursorNear()
    {
        Point c = Cursor.Position;
        return c.Y > wa.Bottom - Theme.Px(260) && c.Y < wa.Bottom && c.X > wa.Left && c.X < wa.Right;
    }

    void ChooseNext()
    {
        Mood m = CurrentMood();
        Dictionary<Act, double> w = new Dictionary<Act, double>();
        w[Act.Idle] = 18; w[Act.Look] = 8; w[Act.Sit] = 10; w[Act.Jump] = 3;
        w[Act.Yawn] = 2; w[Act.Dance] = 4; w[Act.Juggle] = 4; w[Act.Read] = 5; w[Act.Wave] = 3; w[Act.Hiccup] = 1;
        if (!Cfg.Still)
        {
            w[Act.Walk] = 42; w[Act.Run] = 6; w[Act.Peek] = 3;
            if (CursorNear()) w[Act.Chase] = 6;
        }

        FeatureWeights(w);
        FunWeights(w);
        Action<Act, double> mul = (a, f) => { if (w.ContainsKey(a)) w[a] *= f; };
        switch (m)
        {
            case Mood.Happy:
            case Mood.Excited:
                mul(Act.Dance, 3); mul(Act.Juggle, 2); mul(Act.Run, 3); mul(Act.Jump, 3); mul(Act.Wave, 2); mul(Act.Sit, 0.5); break;
            case Mood.Bored:
                mul(Act.Sit, 3); mul(Act.Look, 2); mul(Act.Walk, 0.5); mul(Act.Dance, 0); mul(Act.Run, 0); mul(Act.Jump, 0.3); break;
            case Mood.Sleepy:
                w[Act.Sleep] = 40; mul(Act.Yawn, 6); mul(Act.Sit, 2); mul(Act.Run, 0); mul(Act.Dance, 0); mul(Act.Jump, 0); break;
            case Mood.Hungry:
                mul(Act.Sit, 2); mul(Act.Dance, 0.3); mul(Act.Run, 0.3); break;
        }
        switch (Cfg.Mode)
        {
            case Mode.Calm: mul(Act.Read, 5); mul(Act.Sit, 2); mul(Act.Run, 0); mul(Act.Dance, 0.2); mul(Act.Walk, 0.6); mul(Act.Jump, 0.3); break;
            case Mode.Sleepy: w[Act.Sleep] = 70; break;
            case Mode.Party: w[Act.Dance] = 80; mul(Act.Juggle, 4); mul(Act.Jump, 4); mul(Act.Sit, 0.1); mul(Act.Read, 0.1); break;
            case Mode.Focus:
                w.Clear(); w[Act.Idle] = 10; w[Act.Look] = 3; break;
        }

        double total = 0;
        List<Act> keys = new List<Act>(w.Keys);
        foreach (Act a in keys)
        {
            string bk = BehaviourKey(a);
            if (bk != null && !Cfg.On(bk)) w[a] = 0;
            total += w[a];
        }
        if (total <= 0) { StartAct(Act.Idle); return; }
        double r = rnd.NextDouble() * total;
        foreach (Act a in keys)
        {
            r -= w[a];
            if (r <= 0) { StartAct(a); return; }
        }
        StartAct(Act.Idle);
    }

    float Speed() { float[] m = { 0.6f, 1f, 1.6f }; return 0.42f * S * m[Cfg.Speed]; }

    void PickTarget(float span)
    {
        float minX, maxX;
        Bounds(out minX, out maxX);
        span = Math.Max(Theme.Px(60), Math.Min(maxX - minX, span));
        targetX = px + (float)(rnd.NextDouble() * 2 - 1) * span;
        if (targetX < minX) targetX = minX + rnd.Next(Theme.Px(80));
        if (targetX > maxX) targetX = maxX - rnd.Next(Theme.Px(80));
    }

    void Bounds(out float minX, out float maxX)
    {
        Rectangle area = wa;
        if (!onPlatform)
        {
            // walk on to a neighbouring screen whose taskbar line is at the same height
            foreach (Screen sc in Screens())
            {
                Rectangle o = sc.WorkingArea;
                if (Math.Abs(o.Bottom - wa.Bottom) > 2) continue;
                if (Math.Abs(o.Left - wa.Right) <= 2) area.Width = o.Right - area.Left;
                if (Math.Abs(o.Right - wa.Left) <= 2) { area.Width = area.Right - o.Left; area.X = o.Left; }
            }
        }
        minX = area.Left - (W - 12 * S) / 2f;
        maxX = area.Right - (W + 12 * S) / 2f;
        PlatformBounds(ref minX, ref maxX);
    }

    public void Try(Act a)
    {
        if (Cfg.Hidden) SetHidden(false, true);
        celebrateT = 0;
        StartAct(a);
        forcedAct = a;
    }

    void StartAct(Act a)
    {
        if (a != forcedAct) forcedAct = (Act)(-1);
        if (a != Act.Walk && a != Act.Run && a != Act.Peek) walkV = 0;
        act = a; actT = 0; phase = 0;
        switch (a)
        {
            case Act.Idle: actLen = 25 + rnd.Next(70); break;
            case Act.Look: actLen = 50 + rnd.Next(50); break;
            case Act.Walk: actLen = 2000; PickTarget(Theme.Px(480)); break;
            case Act.Run: actLen = 2000; PickTarget(Theme.Px(900)); break;
            case Act.Sit: actLen = 120 + rnd.Next(200); break;
            case Act.Sleep: actLen = 100000; break;
            case Act.Yawn: actLen = 50; break;
            case Act.Dance: actLen = 160 + rnd.Next(120); break;
            case Act.Juggle: actLen = 150 + rnd.Next(100); break;
            case Act.Read: actLen = 260 + rnd.Next(260); break;
            case Act.Wave: actLen = 55; break;
            case Act.Peek:
                {
                    actLen = 2000;
                    float minX, maxX;
                    Bounds(out minX, out maxX);
                    dir = (px - minX) < (maxX - px) ? -1 : 1;
                    targetX = dir < 0 ? minX - 7 * S : maxX + 7 * S;
                    break;
                }
            case Act.Chase: actLen = 220; break;
            case Act.Hiccup: actLen = 34; hopV = 0.8f * S; Think("هِك!", 40); break;
            case Act.Jump: actLen = 30; hopV = 1.7f * S; break;
            case Act.Eat: actLen = 100; break;
            case Act.Dizzy: actLen = 90; break;
            case Act.Petted: actLen = 50; break;
            default: StartActExtra(a); break;
        }
    }

    void DoCommand()
    {
        string what = "";
        try { string f = Path.Combine(Paths.Data, "do.txt"); what = File.ReadAllText(f).Trim().ToLowerInvariant(); File.Delete(f); } catch { }
        if (what == "feed") { Feed(); return; }
        if (what == "show") { SetHidden(false, true); return; }
        if (what == "hide") { SetHidden(true, true); return; }
        if (what == "pet") { PetIt(); return; }
        if (what == "info") { infoT = 160; return; }
        if (what == "pomo" || what == "pomodoro") { TogglePomo(); return; }
        if (what == "dump") { DumpState(); return; }
        if (what == "what") { ShowLatestTurnSummary(); return; }
        if (what == "ball") { StartBall(); return; }
        if (what == "snowball") { StartSnowball(); return; }
        if (what == "seek" || what == "hideseek") { Try(Act.Hide); return; }
        if (what == "cookie") { StartCookie(); return; }
        if (what == "summary") { ShowSummary(); return; }
        foreach (Act a in Enum.GetValues(typeof(Act)))
            if (a.ToString().ToLowerInvariant() == what) { Try(a); return; }
    }

    public void ToggleSleep() { Try(act == Act.Sleep ? Act.Idle : Act.Sleep); }

    public void Feed()
    {
        if (Cfg.Hidden) SetHidden(false, true);
        Cfg.Full = Config.Clamp(Cfg.Full + 35);
        Cfg.Happy = Config.Clamp(Cfg.Happy + 6);
        Cfg.Feeds++;
        AddXp(5);
        Cfg.Save();
        StartAct(Act.Eat);
        forcedAct = Act.Eat;
        Sfx("eat");
    }

    public void PetIt()
    {
        if (Cfg.Hidden) SetHidden(false, true);
        Cfg.Happy = Config.Clamp(Cfg.Happy + 8);
        Cfg.Pets++;
        AddXp(3);
        StartAct(Act.Petted);
        actLen = 70;
    }

    void Think(string text, int ticks)
    {
        thought = text; thoughtT = ticks;
    }

    void RandomThought()
    {
        if (!Cfg.On("thoughts") || Cfg.Mode == Mode.Focus) return;
        string[] pool;
        switch (CurrentMood())
        {
            case Mood.Happy: pool = new[] { "♪ ♫", "يوم حلو!", "بحبك ♥", "شو منعمل اليوم؟" }; break;
            case Mood.Excited: pool = new[] { "يلااا!", "♪ ♫ ♪", "حفلة!!" }; break;
            case Mood.Bored: pool = new[] { "ملّيت…", "حدا يلعب معي؟", "داعبني شوي" }; break;
            case Mood.Sleepy: pool = new[] { "نعسان…", "يااااه…", "بدي نام" }; break;
            case Mood.Hungry: pool = new[] { "جوعان…", "بدي كوكيز!", "طعميني شي" }; break;
            default: pool = new[] { "شو عم تعمل؟", "hmm…", "…", "اشتقتلك" }; break;
        }
        if (Cfg.DoneToday > 0 && rnd.Next(4) == 0) Think("خلّصنا " + Cfg.DoneToday + " مهام اليوم!", 90);
        else Think(pool[rnd.Next(pool.Length)], 80);
    }

    // ================================================================ Claude status

    void ScanSessions()
    {
        List<Sess> list = new List<Sess>();
        long now = DateTime.UtcNow.Ticks;
        string[] files;
        try { files = Directory.Exists(Paths.Sessions) ? Directory.GetFiles(Paths.Sessions, "*.txt") : new string[0]; }
        catch { files = new string[0]; }
        if (frame % 750 == 1)
            try
            {
                foreach (string t in Directory.GetFiles(Paths.Sessions, "*.tmp"))
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(t) > TimeSpan.FromMinutes(5)) File.Delete(t);
            }
            catch { }

        foreach (string f in files)
        {
            Sess s = Sess.Load(f);
            if (s == null) continue;
            double ageMin = TimeSpan.FromTicks(now - s.Ticks).TotalMinutes;
            if (ageMin > 24 * 60) { try { File.Delete(f); } catch { } continue; }
            if (s.State == "working" && ageMin > 30) s.State = "stale";
            if (s.State == "waiting" && ageMin > 240) s.State = "stale";
            if (s.State == "idle" && ageMin > 120) s.State = "stale";
            list.Add(s);

            string ps; long pt, pSince;
            bool known = seenState.TryGetValue(s.Id, out ps);
            seenTicks.TryGetValue(s.Id, out pt);
            seenSince.TryGetValue(s.Id, out pSince);
            if (!firstScan && (!known || pt != s.Ticks))
            {
                if (s.State == "done" && (ps != "done" || pSince != s.Since)) OnDone(s);
                else if (s.State == "waiting" && ps != "waiting") OnWaiting(s);
                else if (s.State == "working" && ps != "working") WakeUp();
            }
            seenState[s.Id] = s.State; seenTicks[s.Id] = s.Ticks; seenSince[s.Id] = s.Since;
            CheckToolError(s);
        }
        // A conversation that is resumed gets a new session id, and the old one never sees a Stop.
        // If a newer session runs in the same folder, an older "working" one that went quiet is left over.
        foreach (Sess s in list)
        {
            if (s.State != "working" && s.State != "waiting") continue;
            if (TimeSpan.FromTicks(now - s.Ticks).TotalMinutes < 5) continue;
            foreach (Sess o in list)
                if (o != s && o.Ticks > s.Ticks && string.Equals(o.Cwd, s.Cwd, StringComparison.OrdinalIgnoreCase)) { s.State = "stale"; break; }
        }
        firstScan = false;
        sessions = list;
        UpdateTray();
    }

    int Count(string state)
    {
        int n = 0;
        foreach (Sess s in sessions) if (s.State == state) n++;
        return n;
    }

    Sess First(string state)
    {
        Sess best = null;
        foreach (Sess s in sessions) if (s.State == state && (best == null || s.Since < best.Since)) best = s;
        return best;
    }

    void WakeUp()
    {
        if (act == Act.Sleep || act == Act.Sit || act == Act.Read) StartAct(Act.Idle);
    }

    public static string Elapsed(long since)
    {
        TimeSpan t = TimeSpan.FromTicks(Math.Max(0, DateTime.UtcNow.Ticks - since));
        if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        return string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
    }

    void OnDone(Sess s)
    {
        WakeUp();
        StartAct(Act.Idle);
        celebrateT = 75;
        SizeParty(s);
        int[] holds = { 250, 750, int.MaxValue };
        doneT = holds[Cfg.DoneHold];
        string took = Elapsed(s.Since);
        doneLines = new[] { "خلصت!", s.Project + (Cfg.ShowElapsed ? "  ·  " + took : "") };
        hopV = 1.5f * S;
        Confetti(bigParty ? 50 : celebrateT < 75 ? 10 : 30);
        Cfg.RollDay();
        Cfg.DoneToday++; Cfg.TotalDone++;
        UpdateStreak();
        AddXp(20);
        Cfg.Happy = Config.Clamp(Cfg.Happy + 6);
        Cfg.Save();
        doneSessId = s.Id;
        RecordDone(s);
        if (Cfg.SoundDone) Sfx("done");
        if (Cfg.NotifyWin && (Cfg.Hidden || autoHidden))
            tray.ShowBalloonTip(5000, "Claude خلص ✓", s.Project + " · " + took, ToolTipIcon.Info);
    }

    void OnWaiting(Sess s)
    {
        WakeUp();
        hopV = 1.3f * S;
        if (Cfg.SoundWaiting) Sfx("ask");
        if (Cfg.NotifyWin && (Cfg.Hidden || autoHidden))
            tray.ShowBalloonTip(5000, "Claude ناطرك · " + s.Project,
                s.Detail == "question" && s.Question != "" ? s.QuestionText : (s.Tool != "" ? "بدو موافقتك: " + s.Tool : WaitText(s)), ToolTipIcon.Warning);
    }

    static string WaitText(Sess s) { return s.Detail == "question" ? "عندي سؤال إلك" : "بدي موافقتك"; }

    void UpdateTray()
    {
        if (tray == null) return;
        int wk = Count("working"), wt = Count("waiting");
        string t; Icon ic;
        if (wt > 0) { ic = icoWaiting; t = Cfg.Name + " · ناطر موافقتك (" + First("waiting").Project + ")"; }
        else if (wk > 0) { ic = icoWorking; t = Cfg.Name + " · عم يشتغل" + (wk > 1 ? " (" + wk + ")" : " (" + First("working").Project + ")"); }
        else if (doneT > 0) { ic = icoDone; t = Cfg.Name + " · خلص ✓"; }
        else { ic = icoIdle; t = Cfg.Name + " · " + Config.MoodName(CurrentMood()); }
        if (autoHidden && !Cfg.Hidden && wt == 0 && wk == 0) t = Cfg.Name + " · مخفي (شاشة كاملة) · اكبس لترجّعه";
        if (t.Length > 63) t = t.Substring(0, 62) + "…";
        if (tray.Icon != ic) tray.Icon = ic;
        if (tray.Text != t) tray.Text = t;
    }

    // ================================================================ fullscreen detection

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    // Shell surfaces that cover a whole screen for a moment (Alt+Tab, Task View, Start, lock screen, ...)
    static readonly string[] ShellOverlays = {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow",
        "MultitaskingViewFrame", "TaskSwitcherWnd", "ForegroundStaging", "Windows.UI.Core.CoreWindow",
        "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow", "LockScreenBackstopFrame" };

    int fullStreak;
    IntPtr shownOver, hiddenFor;   // the user brought the pet back while this window was in front: don't hide for it again

    /// Is a real fullscreen window (video, game, slideshow) in front, on the pet's screen?
    /// Only a window that covers the whole monitor, is not just maximized (a maximized window with an
    /// auto-hide taskbar covers the screen too) and is not a shell overlay counts.
    bool FullscreenInFront(out IntPtr fg, out string why)
    {
        why = "";
        fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle || (settings != null && !settings.IsDisposed && fg == settings.Handle)) return false;
        StringBuilder cls = new StringBuilder(256);
        GetClassName(fg, cls, 256);
        string c = cls.ToString();
        if (Array.IndexOf(ShellOverlays, c) >= 0) return false;
        RECT r;
        if (!GetWindowRect(fg, out r)) return false;
        Screen fs = Screen.FromHandle(fg);
        Rectangle b = fs.Bounds;
        if (!(r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom)) return false;
        if (fs.DeviceName != Screen.FromPoint(new Point((int)px + W / 2, (int)py + H - 2)).DeviceName) return false;
        if (IsZoomed(fg)) return false;
        const int WS_CAPTION = 0xC00000;
        bool caption = (GetWindowLong(fg, -16) & WS_CAPTION) == WS_CAPTION;
        // a window with a title bar that covers the screen is only fullscreen if Windows says so too
        int quns = 0;
        try { SHQueryUserNotificationState(out quns); } catch { }
        bool shellSaysFull = quns == 2 || quns == 3 || quns == 4;   // busy (fullscreen app), D3D fullscreen, presentation
        if (caption && !shellSaysFull) return false;
        string proc = "";
        try { uint pid; GetWindowThreadProcessId(fg, out pid); proc = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { }
        why = "class=" + c + " proc=" + proc + " rect=" + r.L + "," + r.T + "," + r.R + "," + r.B + " caption=" + caption + " quns=" + quns;
        return true;
    }

    void CheckFullscreen()
    {
        bool full = false;
        IntPtr fg = IntPtr.Zero;
        string why = "";
        if (Cfg.HideFullscreen)
            try { full = FullscreenInFront(out fg, out why); } catch { }
        if (shownOver != IntPtr.Zero)
        {
            // the user brought the pet back over this window: keep it shown until the window leaves fullscreen or closes
            if (fg == shownOver && !full) shownOver = IntPtr.Zero;
            else if (!IsWindow(shownOver)) shownOver = IntPtr.Zero;
            if (full && fg == shownOver) full = false;
        }
        // hide only after it stays fullscreen for 2 checks (~2 s), so a passing overlay doesn't make it blink
        fullStreak = full ? fullStreak + 1 : 0;
        if (full && fullStreak < 2) return;
        if (full != autoHidden)
        {
            autoHidden = full;
            if (full) { hiddenFor = fg; Log("auto-hide for fullscreen window: " + why); }
            if (!Cfg.Hidden) { if (full) Hide(); else Show(); }
            UpdateTray();
        }
    }

    /// Tray click: show the pet if it can't be seen (hidden by the user or by a fullscreen window), else hide it.
    void TrayToggle()
    {
        if (!Visible)
        {
            if (autoHidden) { shownOver = hiddenFor; autoHidden = false; fullStreak = 0; }
            SetHidden(false, true);
        }
        else SetHidden(true, true);
    }

    // ================================================================ main loop

    void Tick()
    {
        frame++;
        if (frame % 15 == 1 || sessionsChanged) { sessionsChanged = false; ScanSessions(); }
        if (frame % 25 == 0) CheckFullscreen();
        if (doneT > 0 && doneT != int.MaxValue && --doneT == 0) UpdateTray();
        if (infoT > 0) infoT--;
        if (celebrateT > 0) celebrateT--;
        if (thoughtT > 0) thoughtT--;
        UpdateNeeds();
        ExtrasTick();
        MoreTick();
        FeaturesTick();

        if (!Visible) return;

        if (displaysChanged) OnDisplaysChanged();
        Screen scr = Screen.FromPoint(new Point((int)px + W / 2, (int)py + H - 2));
        wa = scr.WorkingArea;
        if (!dragging && !flying && !onPlatform)
        {
            Cfg.Screen = scr.DeviceName;
            Cfg.HomeX = Math.Max(0, Math.Min(1, (px + W / 2f - wa.Left) / Math.Max(1, wa.Width)));
        }
        PlatformTick();
        float ground = GroundY();
        float minX, maxX;
        Bounds(out minX, out maxX);
        if (act == Act.Climb && climbSide != 0 && (wk0() > 0 || wt0() > 0) && act != forcedAct)
        {
            climbSide = 0; climbY = 0; flying = true; thrown = false; vx = -dir * 0.8f * S; vy = 0;
        }

        int wk = Count("working"), wt = Count("waiting");
        pose.Reset();
        pose.FaceLeft = dir < 0;

        if (hop > 0 || hopV != 0)
        {
            hop += hopV;
            hopV -= 0.22f * S;
            if (hop <= 0) { hop = 0; hopV = 0; }
        }
        if (--blinkT <= 0) blinkT = 60 + rnd.Next(140);
        bool blink = blinkT < 4;

        bool allowOffscreen = false;
        if (dragging)
        {
            pose.Dangle = true;
            pose.ArmL = pose.ArmR = -2;
            pose.Eyes = Sprite.EyeWide;
            pose.Mouth = Sprite.MouthSmall;
            pose.FreeEyes = false;
            hop = 0; hopV = 0;
        }
        else if (flying)
        {
            Fly(ground, minX, maxX);
        }
        else
        {
            if (!(act == Act.Climb && climbSide != 0) && Math.Abs(py - ground) > 0.5f) py = ground;

            if (celebrateT > 0)
            {
                pose.ArmL = pose.ArmR = -2;
                pose.Eyes = Sprite.EyeHappy;
                pose.Mouth = Sprite.MouthSmile;
                pose.FreeEyes = false;
                if (hop == 0 && celebrateT > 15) hopV = 1.3f * S;
                if (celebrateT % 12 == 0) Confetti(6);
            }
            else if (act == Act.Petted || act == Act.Eat || act == Act.Dizzy || act == forcedAct)
            {
                RunAct(blink, minX, maxX, ref allowOffscreen);
            }
            else if (wt > 0)
            {
                pose.ArmR = (frame / 6) % 2 == 0 ? -2 : 0;
                pose.Eyes = blink ? Sprite.EyeClosed : Sprite.EyeWide;
                if (hop == 0 && frame % 60 == 0) hopV = 1.0f * S;
            }
            else if (wk > 0 && BusyWork()) { }
            else if (wk > 0)
            {
                bool a = (frame / 3) % 2 == 0;
                pose.Eyes = blink ? Sprite.EyeClosed : Sprite.EyeOpen;
                if (Cfg.Laptop)
                {
                    pose.Prop = Sprite.PropLaptop;
                    pose.PropFrame = frame / 3;
                    pose.ArmL = pose.ArmR = 1;
                    pose.EyeDy = 1;
                    pose.FreeEyes = false;
                }
                else { pose.ArmL = a ? 0 : 1; pose.ArmR = a ? 1 : 0; }
                ThinkPose();
            }
            else
            {
                RunAct(blink, minX, maxX, ref allowOffscreen);
            }
        }

        FunOverlay(wk, wt);

        // eyes follow the mouse
        if (pose.FreeEyes && Cfg.EyesFollow && (pose.Eyes == Sprite.EyeOpen || pose.Eyes == Sprite.EyeWide))
        {
            Point c = Cursor.Position;
            float cx = px + W / 2f, cy = py + H - 6 * S - hop;
            float dx = c.X - cx, dy = c.Y - cy;
            if (dx * dx + dy * dy < Theme.Px(700) * Theme.Px(700))
            {
                pose.EyeDx = dx > Theme.Px(30) ? 1 : dx < -Theme.Px(30) ? -1 : 0;
                pose.EyeDy = dy < -Theme.Px(70) ? -1 : 0;
            }
        }

        // hover card
        Rectangle spr = SpriteScreenRect();
        Point mp = Cursor.Position;
        if (!dragging && !mouseDown && spr.Contains(mp)) hoverT++;
        else if (hoverT > 18 && CardScreenRect().Contains(mp)) { }
        else hoverT = 0;

        // random thoughts
        if (--thoughtCooldown <= 0)
        {
            thoughtCooldown = 1000 + rnd.Next(2000);
            if (wk == 0 && wt == 0 && act != Act.Sleep && thoughtT == 0) RandomThought();
        }

        // particles
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            Particle p = particles[i];
            p.X += p.VX; p.Y += p.VY;
            if (p.Kind == 0 || p.Kind == 7) p.VY += 0.04f * S;
            if (p.Kind == 8 && p.Life < 10 && rnd.Next(3) == 0) { particles.RemoveAt(i); continue; }
            if (p.Kind == 4 || p.Kind == 10) p.X += (float)Math.Sin((p.MaxLife - p.Life) * 0.25) * 0.3f * S / 3f;
            if (p.Kind == 11 || p.Kind == 12) { p.VX *= 0.97f; p.VY *= 0.985f; }   // smoke slows down as it spreads
            if (--p.Life <= 0 || p.Y > H) particles.RemoveAt(i);
        }

        GamesTick();
        FunTick();

        if (!dragging && !allowOffscreen && !flying)
        {
            if (px < minX) px = minX;
            if (px > maxX) px = maxX;
        }
    }

    int wk0() { return Count("working"); }
    int wt0() { return Count("waiting"); }

    void UpdateNeeds()
    {
        const double dt = 1 / 1500.0; // minutes per tick
        bool asleep = act == Act.Sleep && Visible;
        double drain = Cfg.Mode == Mode.Playful ? 0.5 : Cfg.Mode == Mode.Party ? 1.3 : 0.9;
        if (Cfg.DayNight && IsNight()) drain *= 1.6;
        Cfg.Energy = Config.Clamp(Cfg.Energy + (asleep ? 7 : -drain) * dt);
        Cfg.Full = Config.Clamp(Cfg.Full - 0.45 * dt);
        Cfg.Happy = Config.Clamp(Cfg.Happy - (Cfg.Full < 25 ? 0.8 : 0.3) * dt);
        if (++saveT >= 750) { saveT = 0; Cfg.RollDay(); Cfg.Save(); }
    }

    void Fly(float ground, float minX, float maxX)
    {
        pose.Dangle = true;
        pose.ArmL = pose.ArmR = -2;
        pose.Eyes = Sprite.EyeWide;
        pose.Mouth = Sprite.MouthO;
        pose.FreeEyes = false;
        vy += 0.3f * S;
        float prevY = py;
        px += vx; py += vy;
        if (FlyLand(prevY)) return;
        if (px < minX) { px = minX; maxImpact = Math.Max(maxImpact, (int)Math.Abs(vx)); vx = -vx * 0.6f; }
        if (px > maxX) { px = maxX; maxImpact = Math.Max(maxImpact, (int)Math.Abs(vx)); vx = -vx * 0.6f; }
        if (py >= ground)
        {
            py = ground;
            maxImpact = Math.Max(maxImpact, (int)vy);
            if (vy > 3.2f * S)
            {
                vy = -vy * 0.42f; vx *= 0.7f;
                for (int i = 0; i < 4; i++) Spawn(5, W / 2f + (i - 2) * S, H - S, (i - 2) * 0.3f, -0.3f, 12, Color.FromArgb(150, 140, 130));
            }
            else
            {
                flying = false; vy = 0; vx = 0;
                targetHwnd = IntPtr.Zero;
                hopV = 0.6f * S;
                if (thrown && maxImpact > 6 * S) { StartAct(Act.Dizzy); Cfg.Happy = Config.Clamp(Cfg.Happy - 3); }
                else StartAct(Act.Idle);
                maxImpact = 0;
                thrown = false;
            }
        }
    }

    void Walk(float speed, bool runAnim)
    {
        float d = targetX - px, ad = Math.Abs(d);
        if (ad < 1f && Math.Abs(walkV) < 0.8f) { px = targetX; walkV = 0; StartAct(Act.Idle); return; }
        dir = d > 0 ? 1 : -1;
        // ease in, cruise, ease out near the target
        float brake = Math.Min(1f, ad / (speed * 9f));
        float want = dir * speed * Math.Max(0.22f, brake);
        walkV += (want - walkV) * 0.16f;
        if (Math.Abs(walkV) > ad) walkV = d;
        px += walkV;
        stepDist += Math.Abs(walkV);
        pose.FaceLeft = dir < 0;
        pose.EyeDx = dir;
        pose.FreeEyes = false;
        int ph = (int)(stepDist / (S * (runAnim ? 1.6f : 1.25f))) % 4;
        pose.Leg = ph == 1 ? 1 : ph == 3 ? 2 : 0;
        pose.ArmL = ph == 1 ? 1 : 0;
        pose.ArmR = ph == 3 ? 1 : 0;
        if (runAnim && frame % 4 == 0) Spawn(5, W / 2f - dir * 5 * S, H - S, -dir * 0.2f * S / 3f, -0.15f * S / 3f, 14, Color.FromArgb(160, 150, 140));
    }

    void RunAct(bool blink, float minX, float maxX, ref bool allowOffscreen)
    {
        actT++;
        pose.Eyes = blink ? Sprite.EyeClosed : Sprite.EyeOpen;
        Mood m = CurrentMood();
        if (m == Mood.Bored && pose.Eyes == Sprite.EyeOpen && act != Act.Look) pose.Eyes = Sprite.EyeSad;

        // auto sleep when exhausted
        if (Cfg.Mode == Mode.Auto && Cfg.Energy < 12 && act != Act.Sleep && Cfg.On("sleep") &&
            (act == Act.Idle || act == Act.Sit || act == Act.Look)) { StartAct(Act.Sleep); Think("تعبت… رح نام", 70); }

        switch (act)
        {
            case Act.Idle:
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Look:
                pose.FreeEyes = false;
                pose.EyeDx = actT < actLen / 3 ? -1 : actT < 2 * actLen / 3 ? 1 : 0;
                if (actT == actLen / 2 && rnd.Next(3) == 0) Think("؟", 30);
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Walk:
                Walk(Speed() * (m == Mood.Bored ? 0.6f : 1f), false);
                break;

            case Act.Run:
                Walk(Speed() * 2.3f, true);
                break;

            case Act.Sit:
                pose.Sit = true;
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Sleep:
                pose.Sit = true;
                pose.Eyes = Sprite.EyeClosed;
                pose.FreeEyes = false;
                if (frame % 40 == 0) Spawn(2, W / 2f + 4 * S, H - 8 * S, 0.12f * S / 3f, -0.3f * S / 3f, 70, Muted);
                if (Cfg.Energy >= 96 && Cfg.Mode != Mode.Sleepy) { StartAct(Act.Yawn); Think("صباح الخير!", 60); }
                else if (Cfg.Mode == Mode.Sleepy && actT > 1500) ChooseNext();
                break;

            case Act.Yawn:
                pose.ArmL = pose.ArmR = -2;
                pose.Eyes = Sprite.EyeClosed;
                pose.Mouth = actT < 40 ? Sprite.MouthO : Sprite.MouthNone;
                pose.FreeEyes = false;
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Dance:
                {
                    int beat = (actT / 7) % 4;
                    pose.BodyDx = beat == 1 ? 1 : beat == 3 ? -1 : 0;
                    pose.ArmL = beat < 2 ? -2 : 0;
                    pose.ArmR = beat < 2 ? 0 : -2;
                    pose.Leg = beat % 2 == 0 ? 1 : 2;
                    pose.Eyes = Sprite.EyeHappy;
                    pose.Mouth = Sprite.MouthSmile;
                    pose.FreeEyes = false;
                    if (hop == 0 && actT % 28 == 0) hopV = 0.9f * S;
                    if (actT % 16 == 0) SpawnNote();
                    if (actT >= actLen) ChooseNext();
                    break;
                }

            case Act.Juggle:
                pose.Prop = Sprite.PropBalls;
                pose.ArmL = (frame / 5) % 2 == 0 ? -1 : 0;
                pose.ArmR = (frame / 5) % 2 == 0 ? 0 : -1;
                pose.EyeDy = -1;
                pose.FreeEyes = false;
                if (actT >= actLen) { ChooseNext(); if (rnd.Next(3) == 0) Think("تا-دا!", 40); }
                break;

            case Act.Read:
                pose.Sit = true;
                pose.Prop = Sprite.PropBook;
                pose.PropFrame = actT;
                pose.EyeDy = 1;
                pose.FreeEyes = false;
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Wave:
                pose.ArmR = (actT / 5) % 2 == 0 ? -2 : -1;
                pose.Mouth = Sprite.MouthSmile;
                if (actT == 1) Think("هاي!", 45);
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Peek:
                allowOffscreen = true;
                if (phase == 0)
                {
                    float d = targetX - px;
                    if (Math.Abs(d) <= Speed()) { px = targetX; phase = 1; actT = 0; }
                    else Walk(Speed(), false);
                    act = Act.Peek; // Walk() may have reset it
                }
                else if (phase == 1)
                {
                    pose.FreeEyes = false;
                    pose.EyeDx = -dir;
                    if (actT > 70 + rnd.Next(4))
                    {
                        phase = 2;
                        targetX = px - dir * 14 * S;
                        hopV = 1.2f * S;
                        Think("بخ!", 35);
                    }
                }
                else
                {
                    float d = targetX - px;
                    if (Math.Abs(d) <= Speed() * 1.5f) { StartAct(Act.Idle); }
                    else { px += Math.Sign(d) * Speed() * 1.5f; pose.EyeDx = Math.Sign(d); pose.Leg = (frame / 3) % 2 + 1; }
                }
                break;

            case Act.Chase:
                {
                    Point c = Cursor.Position;
                    float center = px + W / 2f;
                    float d = c.X - center;
                    if (Math.Abs(d) > 4 * S)
                    {
                        dir = Math.Sign(d);
                        px += dir * Speed() * 2.1f;
                        pose.FaceLeft = dir < 0;
                        int ph = (frame / 2) % 4;
                        pose.Leg = ph == 1 ? 1 : ph == 3 ? 2 : 0;
                        pose.Eyes = Sprite.EyeWide;
                    }
                    else
                    {
                        pose.ArmL = pose.ArmR = -2;
                        pose.Mouth = Sprite.MouthSmile;
                        if (hop == 0) hopV = 1.3f * S;
                        if (actT % 10 == 0) Spawn(1, W / 2f - 3 * S, H - 13 * S, 0, -0.3f * S / 3f, 30, Theme.Red);
                    }
                    if (actT >= actLen || !CursorNear()) ChooseNext();
                    break;
                }

            case Act.Hiccup:
                pose.Eyes = Sprite.EyeWide;
                pose.Mouth = Sprite.MouthSmall;
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Jump:
                pose.ArmL = pose.ArmR = -2;
                pose.Eyes = Sprite.EyeHappy;
                pose.Mouth = Sprite.MouthSmile;
                if (actT >= actLen && hop == 0) ChooseNext();
                break;

            case Act.Eat:
                pose.Prop = Sprite.PropCookie;
                pose.PropFrame = Math.Min(3, actT / 25);
                pose.ArmR = -1;
                pose.Mouth = (actT / 5) % 2 == 0 ? Sprite.MouthO : Sprite.MouthNone;
                pose.Eyes = Sprite.EyeHappy;
                pose.FreeEyes = false;
                if (actT % 25 == 0 && actT > 0 && actT <= 75)
                    for (int i = 0; i < 4; i++)
                        Spawn(7, W / 2f + 4 * S, H - 5 * S - hop, (float)(rnd.NextDouble() - 0.5) * S * 0.4f, -(float)rnd.NextDouble() * S * 0.3f, 25, Color.FromArgb(200, 144, 82));
                if (actT == 90) Think("ممم! شكراً ♥", 50);
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Dizzy:
                pose.Eyes = Sprite.EyeDizzy;
                pose.Mouth = Sprite.MouthSmall;
                pose.FreeEyes = false;
                pose.BodyDx = (actT / 10) % 2 == 0 ? 0 : (actT / 20) % 2 == 0 ? 1 : -1;
                if (actT == 60) Think("دايخ…", 40);
                if (actT >= actLen) ChooseNext();
                break;

            case Act.Petted:
                pose.Eyes = actT % 30 < 22 ? Sprite.EyeHeart : Sprite.EyeHappy;
                pose.Mouth = Sprite.MouthSmile;
                pose.FreeEyes = false;
                if (actT % 12 == 0) Spawn(1, W / 2f + (rnd.Next(9) - 4) * S, H - 10 * S - hop, 0, -0.3f * S / 3f, 35, Color.FromArgb(232, 64, 92));
                if (actT >= actLen) ChooseNext();
                break;

            default:
                RunActExtra(blink, minX, maxX, ref allowOffscreen);
                break;
        }
    }

    void Spawn(int kind, float x, float y, float vxx, float vyy, int life, Color c)
    {
        Particle p = new Particle();
        p.Kind = kind; p.X = x; p.Y = y; p.VX = vxx; p.VY = vyy; p.Life = p.MaxLife = life; p.C = c; p.Seed = rnd.Next();
        particles.Add(p);
    }

    void SpawnNote()
    {
        Color[] cs = { Theme.Accent, Theme.Blue, Theme.Green, Color.FromArgb(230, 120, 170) };
        Spawn(4, W / 2f + (rnd.Next(2) == 0 ? -7 : 6) * S, H - 9 * S - hop, 0, -0.35f * S / 3f, 50, cs[rnd.Next(cs.Length)]);
    }

    void Confetti(int n)
    {
        Color[] cs = { Theme.Accent, Theme.Yellow, Theme.Green, Theme.Blue, Color.FromArgb(230, 120, 170) };
        for (int i = 0; i < n; i++)
            Spawn(0, W / 2f, H - 6 * S - hop,
                (float)(rnd.NextDouble() * 2 - 1) * 1.2f * S, -(float)(0.8 + rnd.NextDouble() * 1.4) * S,
                40 + rnd.Next(30), cs[rnd.Next(cs.Length)]);
    }

    // ================================================================ geometry helpers

    int AccessoryHeight()
    {
        return Sprite.AccessoryTop[EffAcc()] * S;
    }

    int SpriteOx() { return (W - 12 * S) / 2; }
    int SpriteOy() { return H - 8 * S - (int)hop; }

    int HeadTop()
    {
        int top = SpriteOy() + HideSink() + (pose.Sit ? 2 * S : 0) - (pose.Dangle ? S : 0) - AccessoryHeight();
        if (pose.Prop == Sprite.PropBalls || pose.Prop == Sprite.PropUmbrella) top = Math.Min(top, SpriteOy() - 5 * S);
        return top;
    }

    Rectangle SpriteScreenRect()
    {
        return new Rectangle((int)px + SpriteOx(), (int)py + SpriteOy(), 12 * S, 8 * S);
    }

    Rectangle lastCard;
    Rectangle CardScreenRect() { return new Rectangle(lastCard.X + (int)px, lastCard.Y + (int)py, lastCard.Width, lastCard.Height); }

    // ================================================================ mouse

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right) { if (!SessionMenuAt()) ShowMenu(); return; }
        if (e.Button != MouseButtons.Left) return;
        if (FeatureMouseDown()) return;
        mouseDown = true; dragging = false;
        downPt = Cursor.Position;
        grab = new Point(Cursor.Position.X - (int)px, Cursor.Position.Y - (int)py);
        dragTrail.Clear();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point c = Cursor.Position;
        if (!mouseDown)
        {
            // petting = rubbing the mouse left/right over the pet
            if (!SpriteScreenRect().Contains(c)) return;
            int d = Math.Sign(c.X - petLastX);
            if (d != 0 && d != petDir && Math.Abs(c.X - petLastX) > 2)
            {
                petFlips.Add(frame);
                petDir = d;
            }
            petLastX = c.X;
            petFlips.RemoveAll(f => frame - f > 30);
            if (petFlips.Count >= 4)
            {
                petFlips.Clear();
                if (act != Act.Petted) { PetIt(); Cfg.Save(); }
                else { actLen = actT + 50; Cfg.Happy = Config.Clamp(Cfg.Happy + 1); }
            }
            return;
        }
        if (!dragging && (Math.Abs(c.X - downPt.X) > 4 || Math.Abs(c.Y - downPt.Y) > 4))
        {
            dragging = true; flying = false;
            onPlatform = false; targetHwnd = IntPtr.Zero;
            if (act == Act.Climb) { climbSide = 0; climbY = 0; StartAct(Act.Idle); }
        }
        if (dragging)
        {
            px = c.X - grab.X;
            py = c.Y - grab.Y;
            dragTrail.Add(new KeyValuePair<Point, int>(c, frame));
            if (dragTrail.Count > 8) dragTrail.RemoveAt(0);
            prevPx = px; prevPy = py;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && FeatureMouseUp()) return;
        if (e.Button != MouseButtons.Left || !mouseDown) return;
        mouseDown = false;
        if (dragging)
        {
            dragging = false;
            flying = true;
            thrown = true;
            maxImpact = 0;
            vx = vy = 0;
            if (Cfg.Throwable && dragTrail.Count >= 2)
            {
                KeyValuePair<Point, int> a = dragTrail[0], b = dragTrail[dragTrail.Count - 1];
                int dt = Math.Max(1, b.Value - a.Value);
                if (frame - b.Value < 4)
                {
                    float cap = 6f * S;
                    vx = Math.Max(-cap, Math.Min(cap, (b.Key.X - a.Key.X) / (float)dt));
                    vy = Math.Max(-cap, Math.Min(cap, (b.Key.Y - a.Key.Y) / (float)dt));
                }
            }
            return;
        }
        // simple click
        if (PopupClick()) return;
        if (doneT > 0 || infoT > 0) { doneT = 0; infoT = 0; celebrateT = 0; UpdateTray(); return; }
        if (act == Act.Sleep) { StartAct(Act.Idle); pose.Eyes = Sprite.EyeWide; Think("ها؟! شو صار؟", 50); hopV = 1.2f * S; return; }
        if (act == Act.Sit || act == Act.Read) StartAct(Act.Idle);
        Cfg.Happy = Config.Clamp(Cfg.Happy + 2);
        if (hop == 0) hopV = 1.3f * S;
        Spawn(1, W / 2f - 3 * S, H - 12 * S - hop, 0, -0.35f * S / 3f, 35, Color.FromArgb(232, 64, 92));
        Sfx("chirp");
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left) infoT = 160;
    }

    // ================================================================ drawing

    void PaintAll(Graphics g)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.None;

        int ox = SpriteOx(), oy = SpriteOy();
        DrawFunBack(g);
        DrawPetSprite(g, ox, oy + HideSink());
        DrawParticles(g);
        DrawGames(g);

        int headTop = HeadTop();
        int cx = W / 2;
        DrawFun(g, cx, headTop);
        if (act == Act.Dizzy && !flying && !dragging) DrawStars(g, cx, headTop);

        int wk = Count("working"), wt = Count("waiting");
        if (wt > 0 && !dragging && (frame / 10) % 2 == 0) DrawBang(g, cx + 7 * S, headTop - S);

        int bottom = headTop - S;
        if (dragging || flying) { lastCard = Rectangle.Empty; lastHud = Rectangle.Empty; return; }

        // plan limits are shown only inside the hover / status card
        lastHud = Rectangle.Empty;

        // popups are expensive to draw, so they are cached and refreshed a few times a second
        // bubble buttons: hover look and a hand cursor
        string hb = null;
        Point fpt = FramePoint(Cursor.Position);
        foreach (KeyValuePair<RectangleF, string> b in permButtons) if (b.Key.Contains(fpt)) hb = b.Value;
        hoverBtn = hb;
        Cursor want = hb != null ? Cursors.Hand : Cursors.Default;
        if (Cursor != want) Cursor = want;
        hoverRowId = null;
        if (!lastCard.IsEmpty)
            foreach (KeyValuePair<RectangleF, string> row in cardRows)
                if (row.Key.Contains(FramePoint(Cursor.Position))) hoverRowId = row.Value;
        string sig = (infoT > 0 || hoverT > 18) + "|" + (doneT > 0) + "|" + (nudgeT > 0) + "|" + wt + "|" + wk + "|" + (summaryT > 0) + "|" + hoverRowId + "|" +
                     (thoughtT > 0 ? thought : "") + "|" + PomoActive + "|" + Cfg.WorkBubble + "|" + (wt > 0 ? First("waiting").Perm : "") + "|" + hoverBtn + "|" + turnSumT / 25 + turnSumLoading
                     + "|" + (wt > 0 && First("waiting").Perm != "" ? (DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond).ToString() : "") + "|" + askDone + "|" + string.Join(",", new List<int>(askSel).ConvertAll(i => i.ToString()).ToArray());
        Cached(g, popLayer, 150, bottom, sig, pg => DrawPopups(pg, cx, bottom, wk, wt));
    }

    void DrawPopups(Graphics g, int cx, int bottom, int wk, int wt)
    {
        lastCard = Rectangle.Empty;
        lastPopup = Rectangle.Empty;
        popupSessId = null;
        permButtons.Clear();
        if (turnSumT > 0) { DrawTurnSummary(g, cx, bottom); return; }
        if (summaryT > 0 && !(infoT > 0 || hoverT > 18)) { DrawSummary(g, cx, bottom); return; }
        if (infoT > 0 || hoverT > 18) { DrawCard(g, cx, bottom); return; }
        if (doneT > 0 && doneLines != null) { popupSessId = doneSessId; DrawDone(g, cx, bottom); return; }
        if (nudgeT > 0 && nudgeLines != null) { DrawBubble(g, nudgeLines, cx, bottom, nudgeIcon, nudgeColor, 0); return; }
        if (wt > 0)
        {
            Sess s = First("waiting");
            popupSessId = s.Id;
            DrawAsk(g, s, cx, bottom, wt);
            return;
        }
        if (wk > 0 && !(act == Act.Hide && phase == 1))   // the work bubble would give its hiding place away
        {
            Sess s = First("working");
            popupSessId = s.Id;
            if (Cfg.WorkBubble == 0)
            {
                List<Sess> working = new List<Sess>();
                foreach (Sess x in sessions) if (x.State == "working") working.Add(x);
                working.Sort((a, b) => a.Since.CompareTo(b.Since));
                DrawWork(g, working, cx, bottom);
            }
            else if (Cfg.WorkBubble == 1)
                DrawBubble(g, new[] { Cfg.ShowElapsed ? Elapsed(s.Since) : "…" }, cx, bottom, 1, Theme.Yellow, wk > 1 ? wk : 0);
            else
                DrawSpinner(g, cx - 5 * Math.Max(3, (S + 2) / 2) / 2, bottom - 6 * Math.Max(3, (S + 2) / 2), Math.Max(3, (S + 2) / 2));
            return;
        }
        if (thoughtT > 0 && thought != null) { DrawThought(g, thought, cx, bottom); return; }
        if (PomoActive) DrawPomoChip(g, cx, bottom);
    }

    static readonly int[][] SpinFrames = {
        new[] { 2,2 },
        new[] { 2,1, 1,2, 2,2, 3,2, 2,3 },
        new[] { 2,0, 2,1, 0,2, 1,2, 2,2, 3,2, 4,2, 2,3, 2,4, 1,1, 3,1, 1,3, 3,3 },
        new[] { 2,0, 2,1, 0,2, 1,2, 2,2, 3,2, 4,2, 2,3, 2,4, 0,0, 1,1, 3,3, 4,4, 4,0, 3,1, 1,3, 0,4 },
    };

    void DrawSpinner(Graphics g, int x, int y, int cell)
    {
        int[] seq = { 0, 1, 2, 3, 2, 1 };
        int[] f = SpinFrames[seq[(frame / 3) % seq.Length]];
        using (SolidBrush b = new SolidBrush(Theme.Accent))
            for (int i = 0; i < f.Length; i += 2) g.FillRectangle(b, x + f[i] * cell, y + f[i + 1] * cell, cell, cell);
    }

    void DrawCheck(Graphics g, int x, int y, int c, Color col)
    {
        using (SolidBrush b = new SolidBrush(col))
        {
            g.FillRectangle(b, x, y + 2 * c, c, c);
            g.FillRectangle(b, x + c, y + 3 * c, c, c);
            g.FillRectangle(b, x + 2 * c, y + 2 * c, c, c);
            g.FillRectangle(b, x + 3 * c, y + c, c, c);
            g.FillRectangle(b, x + 4 * c, y, c, c);
        }
    }

    void DrawBang(Graphics g, int x, int y)
    {
        int c = Math.Max(2, S * 2 / 3);
        using (SolidBrush b = new SolidBrush(Theme.Red))
        {
            g.FillRectangle(b, x, y - 5 * c, c, 3 * c);
            g.FillRectangle(b, x, y - c, c, c);
        }
    }

    void DrawStars(Graphics g, int cx, int top)
    {
        int c = Math.Max(2, S / 2);
        using (SolidBrush b = new SolidBrush(Theme.Yellow))
            for (int i = 0; i < 3; i++)
            {
                double a = frame * 0.18 + i * Math.PI * 2 / 3;
                int x = cx + (int)(Math.Cos(a) * 6 * S), y = top - S + (int)(Math.Sin(a) * 1.5 * S);
                g.FillRectangle(b, x, y - c, c, 3 * c);
                g.FillRectangle(b, x - c, y, 3 * c, c);
            }
    }

    int ClampBubbleX(int x, int w)
    {
        int minLeft = Math.Max(0, wa.Left - (int)px);
        int maxLeft = Math.Min(W - w - Theme.Px(4), wa.Right - (int)px - w - Theme.Px(4));
        if (x > maxLeft) x = maxLeft;
        if (x < minLeft) x = minLeft;
        return x;
    }

    /// Smoke is drawn on a grid of square cells, each filled once, so the see-through colour stays even
    /// (overlapping rectangles would leave darker patches). Puffs get a ragged edge from the particle's seed.
    void DrawSmoke(Graphics g, Particle p, int c)
    {
        int age = p.MaxLife - p.Life;
        float frac = p.Life / (float)p.MaxLife;
        float fade = Math.Min(1f, frac * 1.8f) * Math.Min(1f, 0.35f + age / 6f);
        int cell = Math.Max(2, c * 3 / 4);
        float cx = p.X, cy = p.Y;
        if (p.Kind == 11)
        {
            float r = (0.7f + age * 0.045f) * c / cell;   // radius in cells
            int n = (int)Math.Ceiling(r + 1);
            int edge = (int)(150 * fade), core = (int)(190 * fade);
            using (SolidBrush be = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, edge)), p.C)))
            using (SolidBrush bc = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, core)), p.C)))
                for (int j = -n; j <= n; j++)
                    for (int i = -n; i <= n; i++)
                    {
                        double d = Math.Sqrt(i * i + j * j * 1.25);
                        // a little noise on the rim, fixed per particle and cell so it does not flicker
                        int h = unchecked(p.Seed * 31 + i * 7919 + j * 104729);
                        double rim = r + ((h >> 4) & 7) / 7.0 * 0.9 - 0.45;
                        if (d > rim) continue;
                        g.FillRectangle(d < r * 0.5 ? bc : be, (int)cx + i * cell - cell / 2, (int)cy + j * cell - cell / 2, cell, cell);
                    }
        }
        else
        {
            float r = (1.2f + age * 0.06f) * c / cell;   // half the ring's width, in cells
            const double squash = 0.5;                   // seen from the side, so it is an oval
            int n = (int)Math.Ceiling(r + 1);
            int a = (int)(170 * fade);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, a)), p.C)))
                for (int j = -n; j <= n; j++)
                    for (int i = -n; i <= n; i++)
                    {
                        double d = Math.Sqrt(i * i + (j / squash) * (j / squash));
                        if (Math.Abs(d - r) > 0.75) continue;
                        g.FillRectangle(b, (int)cx + i * cell - cell / 2, (int)cy + j * cell - cell / 2, cell, cell);
                    }
        }
    }

    void DrawParticles(Graphics g)
    {
        int c = Math.Max(2, S * 2 / 3);
        foreach (Particle p in particles)
        {
            using (SolidBrush b = new SolidBrush(p.C))
            {
                int x = (int)p.X, y = (int)p.Y;
                switch (p.Kind)
                {
                    case 0: g.FillRectangle(b, x, y, c, c); break;
                    case 1:
                        g.FillRectangle(b, x + c, y, c, c); g.FillRectangle(b, x + 3 * c, y, c, c);
                        g.FillRectangle(b, x, y + c, 5 * c, c);
                        g.FillRectangle(b, x + c, y + 2 * c, 3 * c, c);
                        g.FillRectangle(b, x + 2 * c, y + 3 * c, c, c);
                        break;
                    case 2:
                        g.FillRectangle(b, x, y, 3 * c, c); g.FillRectangle(b, x + c, y + c, c, c);
                        g.FillRectangle(b, x, y + 2 * c, 3 * c, c);
                        break;
                    case 4: // music note
                        g.FillRectangle(b, x + c, y, c, 3 * c); g.FillRectangle(b, x + 2 * c, y, c, c);
                        g.FillRectangle(b, x, y + 2 * c, 2 * c, 2 * c);
                        break;
                    case 5: if (p.Life > 3) g.FillRectangle(b, x, y, c, c); break;
                    case 7: g.FillRectangle(b, x, y, Math.Max(1, c / 2), Math.Max(1, c / 2)); break;
                    case 9: g.FillRectangle(b, x, y, Math.Max(1, c / 3), c * 2); break;
                    case 10: g.FillRectangle(b, x, y, Math.Max(1, c / 2), Math.Max(1, c / 2)); break;
                    case 11: // smoke puff: a soft round cloud that grows and fades as it rises
                    case 12: // smoke ring: a thin oval that widens and fades
                        DrawSmoke(g, p, c);
                        break;
                    case 8: // steam
                        {
                            int sx = x + (int)(Math.Sin((p.MaxLife - p.Life) * 0.3) * c);
                            g.FillRectangle(b, sx, y, Math.Max(1, c / 2), c);
                            break;
                        }
                }
            }
        }
    }
}
