// More pet features: jump to a session's window, task history & daily summary,
// walking on windows, climbing screen edges, day/night, coffee, ball and cookie games.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

class HistItem
{
    public DateTime When;
    public string Project, Session;
    public int Seconds;
}

partial class PetForm
{
    // ================================================================ windows of sessions

    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    List<KeyValuePair<RectangleF, string>> cardRows = new List<KeyValuePair<RectangleF, string>>();
    string hoverRowId, popupSessId, doneSessId;
    Rectangle lastPopup;
    readonly List<KeyValuePair<RectangleF, string>> permButtons = new List<KeyValuePair<RectangleF, string>>();
    string permNonce;
    string hoverBtn;   // value of the bubble button under the mouse, for its hover look

    // AskUserQuestion answered on the bubble
    string askNonce;
    List<Approve.Question> askList;
    int askDone;
    readonly HashSet<int> askSel = new HashSet<int>();

    /// The question to show for a session whose AskUserQuestion is held by the hook, or null.
    Approve.Question AskQuestion(Sess s)
    {
        if (s.Detail != "question" || !s.Perm.EndsWith("|q")) return null;
        string n = s.Perm.Split('|')[0];
        if (n != askNonce)
        {
            askNonce = n; askSel.Clear();
            askList = Approve.ReadQuestions(n);
            askDone = Approve.ReadProgress(n).Count;
        }
        return askList != null && askDone < askList.Count ? askList[askDone] : null;
    }

    void AskClick(string v)
    {
        if (askList == null || askDone >= askList.Count) return;
        Approve.Question q = askList[askDone];
        string[] pick = null;
        if (v.StartsWith("opt:"))
        {
            int i = int.Parse(v.Substring(4));
            if (i >= q.Options.Count) return;
            if (q.Multi) { if (!askSel.Remove(i)) askSel.Add(i); Sfx("chirp"); return; }
            pick = new[] { q.Options[i] };
        }
        else if (v == "done")
        {
            if (askSel.Count == 0) { hopV = 0.8f * S; return; }
            List<int> idx = new List<int>(askSel); idx.Sort();
            List<string> labels = new List<string>();
            foreach (int i in idx) labels.Add(q.Options[i]);
            pick = labels.ToArray();
        }
        if (pick == null) return;
        Approve.AddProgress(askNonce, pick);
        askDone++; askSel.Clear();
        Sfx("pop"); hopV = 1.2f * S;
        if (askDone >= askList.Count) Approve.Send(askNonce, "answered");
    }

    static void Focus(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9);
        // a tap of Alt lets a background app hand the focus over
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
        SetForegroundWindow(h);
    }

    /// Brings the window that hosts a session (terminal, editor or Claude app) to the front.
    public bool FocusSession(string id)
    {
        Sess s = null;
        foreach (Sess x in sessions) if (x.Id == id) s = x;
        if (s == null) return false;
        string[] w = (s.Window ?? "").Split('|');
        long hv;
        if (w.Length > 0 && long.TryParse(w[0], out hv) && IsWindow(new IntPtr(hv))) { Focus(new IntPtr(hv)); return true; }
        string proc = w.Length > 1 ? w[1] : "claude";
        foreach (Process p in Process.GetProcessesByName(proc))
            if (p.MainWindowHandle != IntPtr.Zero) { Focus(p.MainWindowHandle); return true; }
        Think("ما لقيت نافذتها", 50);
        return false;
    }

    // ================================================================ history & daily summary

    static string HistFile { get { return Path.Combine(Paths.Data, "history.txt"); } }
    List<HistItem> history;
    public int summaryT;

    void RecordDone(Sess s)
    {
        try
        {
            int secs = (int)Math.Max(1, TimeSpan.FromTicks(s.Ticks - s.Since).TotalSeconds);
            Directory.CreateDirectory(Paths.Data);
            File.AppendAllText(HistFile, DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "|" +
                s.Project.Replace("|", " ") + "|" + secs + "|" + s.Id + "\n", new UTF8Encoding(false));
            history = null;
        }
        catch { }
    }

    public List<HistItem> History(int days)
    {
        if (history == null)
        {
            history = new List<HistItem>();
            try
            {
                if (File.Exists(HistFile))
                    foreach (string line in File.ReadAllLines(HistFile, Encoding.UTF8))
                    {
                        string[] p = line.Split('|');
                        if (p.Length < 3) continue;
                        DateTime t; int sec;
                        if (!DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                        if (!int.TryParse(p[2], out sec)) continue;
                        history.Add(new HistItem { When = t, Project = p[1], Seconds = sec, Session = p.Length > 3 ? p[3] : "" });
                    }
            }
            catch { }
        }
        DateTime from = DateTime.Now.Date.AddDays(-(days - 1));
        return history.FindAll(h => h.When >= from);
    }

    public static string Dur(int secs)
    {
        if (secs <= 0) return "—";
        TimeSpan t = TimeSpan.FromSeconds(secs);
        if (t.TotalHours >= 1) return (int)t.TotalHours + ":" + t.Minutes.ToString("00") + " س";
        if (t.TotalMinutes >= 1) return (int)t.TotalMinutes + " د";
        return t.Seconds + " ث";
    }

    public void ShowSummary() { if (Cfg.Hidden) SetHidden(false, true); summaryT = 600; }

    // ================================================================ day / night

    public bool IsNight() { int h = DateTime.Now.Hour; return h >= 22 || h < 6; }

    /// The accessory actually drawn: a night cap at night when nothing else is worn.
    /// The accessory actually drawn: the chosen one, else a holiday or weather one, else a night cap at night.
    public int EffAcc()
    {
        if (Cfg.Accessory != 0) return Cfg.Accessory;
        string h = Cfg.Holidays ? HolidayNow() : null;
        if (h == "ramadan") return Sprite.AccLantern;
        if (h != null) return 1;
        if (Cfg.Weather && weatherKind == "snow") return Sprite.AccBeanie;
        if (Cfg.Weather && weatherKind == "sun" && weatherTemp >= 30) return 2;
        return Cfg.DayNight && IsNight() ? 7 : 0;
    }

    // ================================================================ platforms (window title bars)

    IntPtr platHwnd;
    Rectangle platRect;
    bool onPlatform;
    IntPtr targetHwnd;
    Rectangle targetRect;

    bool WindowRect(IntPtr h, out Rectangle r)
    {
        r = Rectangle.Empty;
        RECT rc;
        if (DwmGetWindowAttribute(h, 9, out rc, Marshal.SizeOf(typeof(RECT))) != 0 && !GetWindowRect(h, out rc)) return false;
        r = Rectangle.FromLTRB(rc.L, rc.T, rc.R, rc.B);
        return r.Width > 0 && r.Height > 0;
    }

    /// The foreground window when it is a sensible place to stand on.
    bool StandableWindow(out IntPtr h, out Rectangle r)
    {
        h = GetForegroundWindow();
        r = Rectangle.Empty;
        if (h == IntPtr.Zero || h == Handle || (settings != null && !settings.IsDisposed && h == settings.Handle)) return false;
        if (!IsWindowVisible(h) || IsIconic(h) || IsZoomed(h)) return false;
        int cloaked;
        if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
        StringBuilder cls = new StringBuilder(128);
        GetClassName(h, cls, 128);
        string c = cls.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c.StartsWith("Windows.UI")) return false;
        if (!WindowRect(h, out r)) return false;
        if (r.Width < Theme.Px(260) || r.Top < wa.Top + Theme.Px(40) || r.Top > wa.Bottom - Theme.Px(140)) return false;
        if (r.Right < wa.Left || r.Left > wa.Right) return false;
        return true;
    }

    float GroundY() { return onPlatform ? platRect.Top - H : wa.Bottom - H; }

    void PlatformBounds(ref float minX, ref float maxX)
    {
        if (!onPlatform) return;
        minX = Math.Max(minX, platRect.Left + Theme.Px(4) - SpriteOx());
        maxX = Math.Min(maxX, platRect.Right - Theme.Px(4) - SpriteOx() - 12 * S);
    }

    void PlatformTick()
    {
        if (!onPlatform) return;
        Rectangle r;
        if (!IsWindow(platHwnd) || !IsWindowVisible(platHwnd) || IsIconic(platHwnd) || IsZoomed(platHwnd) || !WindowRect(platHwnd, out r))
        {
            LeavePlatform(0);
            return;
        }
        if (r != platRect)
        {
            int dx = r.Left - platRect.Left, dy = r.Top - platRect.Top;
            px += dx;   // ride along when the window moves
            platRect = r;
            OnPlatformMoved(dx, dy);
            if (!onPlatform) return;
            if (r.Top < wa.Top || r.Top > wa.Bottom - Theme.Px(40)) LeavePlatform(0);
        }
    }

    void LeavePlatform(float push)
    {
        onPlatform = false;
        platHwnd = IntPtr.Zero;
        if (!dragging) { flying = true; thrown = false; vx = push; vy = -0.6f * S; }
    }

    /// Ballistic jump towards a point (screen coordinates of the window's top-left).
    void JumpTo(float tx, float ty, int ticks)
    {
        float g = 0.3f * S;
        vx = (tx - px) / ticks;
        vy = (ty - py - 0.5f * g * ticks * ticks) / ticks;
        flying = true;
        thrown = false;
        Sfx("jump");
    }

    /// Lets Fly() land on the window we jumped at. Returns true when it landed.
    bool FlyLand(float prevPy)
    {
        if (targetHwnd == IntPtr.Zero || vy <= 0) return false;
        float top = targetRect.Top - H;
        float cx = px + W / 2f;
        if (prevPy <= top && py >= top && cx > targetRect.Left + 4 * S && cx < targetRect.Right - 4 * S)
        {
            py = top;
            onPlatform = true;
            platHwnd = targetHwnd;
            platRect = targetRect;
            targetHwnd = IntPtr.Zero;
            flying = false; vx = vy = 0;
            hopV = 0.6f * S;
            StartAct(Act.Idle);
            Think("شو في هون؟", 45);
            return true;
        }
        return false;
    }

    // ================================================================ games

    bool ballOn, cookieOn, cookieDrag;
    float bx, by, bvx, bvy, kx, ky, kvy;
    int ballKicks, cookieRest;

    float FloorScreenY() { return onPlatform ? platRect.Top : wa.Bottom; }

    public void StartBall()
    {
        if (Cfg.Hidden) SetHidden(false, true);
        Point c = Cursor.Position;
        float r = 1.5f * S;
        if (c.X > px + Theme.Px(60) && c.X < px + W - Theme.Px(60) && c.Y < FloorScreenY() - r) { bx = c.X; by = c.Y; }
        else { bx = px + W / 2f + (rnd.Next(2) == 0 ? -1 : 1) * Theme.Px(200); by = FloorScreenY() - Theme.Px(220); }
        bvx = (float)(rnd.NextDouble() - 0.5) * S;
        bvy = 0;
        ballOn = true;
        ballKicks = 0;
        Sfx("pop");
        Try(Act.Ball);
    }

    public void StartCookie()
    {
        if (Cfg.Hidden) SetHidden(false, true);
        int side = rnd.Next(2) == 0 ? -1 : 1;
        kx = px + W / 2f + side * Theme.Px(190);
        ky = FloorScreenY() - Theme.Px(200);
        kvy = 0;
        cookieOn = true;
        cookieDrag = false;
        cookieRest = 0;
        Sfx("pop");
        Think("كوكيز!! جيبلي ياها", 70);
    }

    RectangleF CookieRect() { float c = 0.8f * S; return new RectangleF(kx - px - 2.5f * c, ky - py - 2.5f * c, 5 * c, 5 * c); }
    RectangleF BallRect() { float r = 1.6f * S; return new RectangleF(bx - px - r, by - py - r, 2 * r, 2 * r); }

    void GamesTick()
    {
        float g = 0.3f * S;
        float winL = px + Theme.Px(24), winR = px + W - Theme.Px(24);
        if (ballOn)
        {
            float r = 1.6f * S, floor = FloorScreenY() - r;
            bvy += g; bx += bvx; by += bvy;
            if (by > floor) { by = floor; bvy = Math.Abs(bvy) > 1.2f * S ? -bvy * 0.55f : 0; bvx *= 0.9f; }
            if (by >= floor - 0.5f) bvx *= 0.97f;
            float l = Math.Max(wa.Left + r, winL), rr = Math.Min(wa.Right - r, winR);
            if (bx < l) { bx = l; bvx = Math.Abs(bvx) * 0.7f; }
            if (bx > rr) { bx = rr; bvx = -Math.Abs(bvx) * 0.7f; }
        }
        if (cookieOn)
        {
            if (cookieDrag)
            {
                Point c = Cursor.Position;
                kx = Math.Max(winL, Math.Min(winR, c.X));
                ky = Math.Min(FloorScreenY() - 2 * S, c.Y);
                kvy = 0;
            }
            else
            {
                float floor = FloorScreenY() - 2 * S;
                kvy += g; ky += kvy;
                if (ky >= floor) { ky = floor; kvy = 0; cookieRest++; }
            }
            // close enough to the mouth: eat it
            float mx = px + W / 2f, my = py + H - 5 * S - hop;
            if (Math.Abs(kx - mx) < 6 * S && Math.Abs(ky - my) < 7 * S && act != Act.Eat)
            {
                cookieOn = false; cookieDrag = false;
                Feed();
                return;
            }
            // lying on the floor for a moment: walk over to it
            bool busy = act == Act.Eat || act == Act.Sleep || flying || dragging;
            if (!cookieDrag && cookieRest > 20 && !busy && act != Act.Walk)
            {
                StartAct(Act.Walk);
                forcedAct = Act.Walk;
                targetX = kx - W / 2f;
                cookieRest = 0;
            }
        }
    }

    void DrawGames(Graphics g)
    {
        if (ballOn)
        {
            RectangleF r = BallRect();
            float c = r.Width / 4f;
            Color red = Color.FromArgb(232, 82, 96), blu = Color.FromArgb(92, 164, 232), wht = Color.FromArgb(250, 248, 240);
            string[] rows = { ".rr.", "rwwb", "rwwb", ".bb." };
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    char ch = rows[y][x];
                    if (ch == '.') continue;
                    using (SolidBrush b = new SolidBrush(ch == 'r' ? red : ch == 'b' ? blu : wht))
                        g.FillRectangle(b, (int)(r.X + x * c), (int)(r.Y + y * c), (int)Math.Ceiling(c), (int)Math.Ceiling(c));
                }
            Mark(Rectangle.Inflate(Rectangle.Round(r), 4, 4));
        }
        if (cookieOn)
        {
            RectangleF r = CookieRect();
            float c = r.Width / 5f;
            Color dough = Color.FromArgb(200, 144, 82), chip = Color.FromArgb(92, 56, 30);
            string[] rows = { ".ddd.", "ddcdd", "dcddd", "dddcd", ".ddd." };
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++)
                {
                    char ch = rows[y][x];
                    if (ch == '.') continue;
                    using (SolidBrush b = new SolidBrush(ch == 'c' ? chip : dough))
                        g.FillRectangle(b, (int)(r.X + x * c), (int)(r.Y + y * c), (int)Math.Ceiling(c), (int)Math.Ceiling(c));
                }
            Mark(Rectangle.Inflate(Rectangle.Round(r), 4, 4));
        }
    }

    // ================================================================ extra actions

    int climbSide;      // -1 left wall, +1 right wall, 0 not climbing
    float climbY, climbTop;

    void FeatureWeights(Dictionary<Act, double> w)
    {
        if (Cfg.Still) return;
        if (onPlatform) { w[Act.JumpDown] = 7; w[Act.Run] = 0; w[Act.Peek] = 0; w[Act.Chase] = 0; }
        else
        {
            IntPtr h; Rectangle r;
            if (StandableWindow(out h, out r)) w[Act.ClimbWindow] = 6;
            w[Act.Climb] = 3;
        }
        int hour = DateTime.Now.Hour;
        if (hour >= 6 && hour < 11) w[Act.Coffee] = 7;
    }

    void StartActExtra(Act a)
    {
        switch (a)
        {
            case Act.ClimbWindow:
                {
                    IntPtr h; Rectangle r;
                    if (!StandableWindow(out h, out r)) { act = Act.Idle; actLen = 30; return; }
                    float cx = Math.Max(r.Left + Theme.Px(40), Math.Min(r.Right - Theme.Px(40), px + W / 2f));
                    targetHwnd = h; targetRect = r;
                    actLen = 60;
                    hopV = 0.5f * S;
                    phase = 0;
                    targetX = cx - W / 2f;
                    break;
                }
            case Act.JumpDown: actLen = 20; break;
            case Act.Climb:
                {
                    actLen = 3000;
                    float minX, maxX;
                    Bounds(out minX, out maxX);
                    dir = (px - minX) < (maxX - px) ? -1 : 1;
                    targetX = dir < 0 ? minX : maxX;
                    climbSide = 0; climbY = 0;
                    climbTop = (float)(wa.Height * (0.3 + rnd.NextDouble() * 0.4));
                    break;
                }
            case Act.Coffee: actLen = 220; Think("قهوة الصبح…", 60); break;
            case Act.Ball: actLen = 900; break;
            default: StartActFun(a); break;
        }
    }

    void RunActExtra(bool blink, float minX, float maxX, ref bool allowOffscreen)
    {
        switch (act)
        {
            case Act.ClimbWindow:
                // crouch for a moment, then leap
                pose.Sit = actT < 12;
                pose.ArmL = pose.ArmR = actT < 12 ? 1 : -2;
                if (actT == 14)
                {
                    float ty = targetRect.Top - H;
                    if (!IsWindow(targetHwnd)) { targetHwnd = IntPtr.Zero; StartAct(Act.Idle); break; }
                    JumpTo(targetX, ty, 30);
                }
                break;

            case Act.JumpDown:
                pose.Sit = actT < 10;
                if (actT == 12)
                {
                    float c = px + W / 2f;
                    float push = (c - platRect.Left < platRect.Right - c ? -1 : 1) * 1.3f * S;
                    LeavePlatform(push);
                    vy = -1.4f * S;
                    Sfx("jump");
                }
                break;

            case Act.Climb:
                allowOffscreen = true;
                if (phase == 0)
                {
                    if (Math.Abs(targetX - px) <= Speed()) { px = targetX; phase = 1; actT = 0; climbSide = dir; }
                    else { Walk(Speed(), false); act = Act.Climb; }
                }
                else if (phase == 1)
                {
                    climbY += 0.35f * S;
                    pose.Leg = (actT / 5) % 2 + 1;
                    pose.ArmL = (actT / 5) % 2 == 0 ? -1 : 0;
                    pose.ArmR = (actT / 5) % 2 == 0 ? 0 : -1;
                    pose.FreeEyes = false; pose.EyeDy = -1;
                    if (climbY >= climbTop) { phase = 2; actT = 0; Think(rnd.Next(2) == 0 ? "شوف كيف عالي!" : "ويييي", 50); }
                }
                else if (phase == 2)
                {
                    pose.FreeEyes = false;
                    pose.EyeDx = -climbSide;
                    if (actT % 40 < 8) pose.ArmR = -2;
                    if (actT > 110)
                    {
                        // let go and drop back down
                        climbSide = 0;
                        flying = true; thrown = false;
                        vx = -dir * 0.8f * S; vy = 0;
                        climbY = 0;
                        Sfx("jump");
                    }
                }
                if (climbSide != 0) py = GroundY() - climbY;
                break;

            case Act.Coffee:
                pose.Prop = Sprite.PropMug;
                pose.ArmR = -1;
                bool sip = actT % 50 > 38;
                pose.Mouth = sip ? Sprite.MouthSmall : Sprite.MouthNone;
                pose.Eyes = sip ? Sprite.EyeHappy : pose.Eyes;
                if (actT % 14 == 0) Spawn(8, W / 2f + 5.5f * S, H - 8.5f * S - hop, 0, -0.18f * S / 3f, 40, Color.FromArgb(200, 200, 205));
                if (actT >= actLen) { Cfg.Energy = Config.Clamp(Cfg.Energy + 6); ChooseNext(); }
                break;

            case Act.Ball:
                {
                    if (!ballOn) { ChooseNext(); break; }
                    float center = px + W / 2f, d = bx - center;
                    float floor = FloorScreenY() - 1.6f * S;
                    if (ballKickT > 0)
                    {
                        // the leg stays out for a moment after the kick
                        ballKickT--;
                        pose.Kick = ballKickT > 6 ? 2 : 3;
                        pose.FaceLeft = dir < 0;
                        pose.EyeDx = dir; pose.FreeEyes = false;
                        pose.Eyes = Sprite.EyeHappy; pose.Mouth = Sprite.MouthO;
                        pose.BodyDx = ballKickT > 6 ? dir : 0;
                        pose.ArmL = dir > 0 ? -2 : 1; pose.ArmR = dir > 0 ? 1 : -2;
                    }
                    else if (Math.Abs(d) > 3 * S)
                    {
                        dir = Math.Sign(d);
                        px += dir * Speed() * 1.9f;
                        int ph = (frame / 2) % 4;
                        pose.Leg = ph == 1 ? 1 : ph == 3 ? 2 : 0;
                        pose.FaceLeft = dir < 0;
                        pose.EyeDx = dir; pose.FreeEyes = false;
                        pose.Mouth = Sprite.MouthSmile;
                    }
                    else if (by > floor - 6 * S)
                    {
                        int kdir = rnd.Next(3) == 0 ? -dir : dir;
                        bvx = kdir * (0.9f + (float)rnd.NextDouble() * 0.9f) * S;
                        bvy = -(1.6f + (float)rnd.NextDouble() * 1.2f) * S;
                        ballKicks++;
                        ballKickT = 12;
                        hopV = 0.9f * S;
                        Sfx("kick");
                        if (rnd.Next(3) == 0) Spawn(1, W / 2f - 3 * S, H - 12 * S - hop, 0, -0.3f * S / 3f, 30, Color.FromArgb(232, 64, 92));
                    }
                    if (ballKicks >= 7 || actT >= actLen)
                    {
                        ballOn = false;
                        Confetti(12);
                        Cfg.Happy = Config.Clamp(Cfg.Happy + 8);
                        AddXp(5);
                        Think("كمان مرة؟", 60);
                        ChooseNext();
                    }
                    break;
                }

            default:
                RunActFun(blink, minX, maxX, ref allowOffscreen);
                break;
        }
    }

    /// Draws the pet, rotated against the wall while climbing.
    void DrawPetSprite(Graphics g, int ox, int oy)
    {
        int acc = EffAcc();
        if (act != Act.Climb || climbSide == 0 || flying || dragging)
        {
            Sprite.Draw(g, ox, oy, S, pose, Skins.At(Cfg.Skin, frame), acc, frame);
            return;
        }
        int accH = AccessoryHeight() / Math.Max(1, S);
        using (Bitmap b = new Bitmap(12 * S, (8 + accH) * S, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {
            using (Graphics bg = Graphics.FromImage(b))
            {
                bg.Clear(Color.Transparent);
                Sprite.Draw(bg, 0, accH * S, S, pose, Skins.At(Cfg.Skin, frame), acc, frame);
            }
            b.RotateFlip(climbSide > 0 ? RotateFlipType.Rotate270FlipNone : RotateFlipType.Rotate90FlipNone);
            int wall = climbSide > 0 ? (int)(wa.Right - px) - b.Width : (int)(wa.Left - px);
            g.DrawImage(b, wall, H - b.Height - (int)hop, b.Width, b.Height);
            Mark(new Rectangle(wall - S, H - b.Height - 2 * S, b.Width + 2 * S, b.Height + 2 * S));
        }
    }

    // ================================================================ mouse

    bool FeatureMouseDown()
    {
        Point fp = FramePoint(Cursor.Position);
        if (FunMouseDown(fp)) return true;
        if (cookieOn && CookieRect().Contains(fp)) { cookieDrag = true; Sfx("chirp"); return true; }
        if (ballOn && BallRect().Contains(fp))
        {
            bvy = -2.4f * S; bvx = (float)(rnd.NextDouble() - 0.5) * 2.4f * S;
            Sfx("kick");
            return true;
        }
        if (!lastCard.IsEmpty)
            foreach (KeyValuePair<RectangleF, string> row in cardRows)
                if (row.Key.Contains(fp)) { FocusSession(row.Value); hoverT = 0; infoT = 0; return true; }
        return false;
    }

    bool FeatureMouseUp()
    {
        if (cookieDrag) { cookieDrag = false; cookieRest = 0; return true; }
        return FunMouseUp();
    }

    /// A click on a speech bubble about a session jumps to that session.
    bool PopupClick()
    {
        if (turnSumT > 0 && lastPopup.Contains(FramePoint(Cursor.Position))) { turnSumT = 0; turnSum = null; return true; }
        if (summaryT > 0 && lastPopup.Contains(FramePoint(Cursor.Position))) { summaryT = 0; return true; }
        if (popupSessId == null || lastPopup.IsEmpty || !lastPopup.Contains(FramePoint(Cursor.Position))) return false;
        foreach (KeyValuePair<RectangleF, string> b in permButtons)
            if (b.Key.Contains(FramePoint(Cursor.Position)))
            {
                if (b.Value.StartsWith("opt:") || b.Value == "done") { AskClick(b.Value); return true; }
                if (b.Value.StartsWith("summary:")) { ShowTurnSummary(b.Value.Substring(8)); return true; }
                Approve.Send(permNonce, b.Value);
                if (b.Value == "terminal") FocusSession(popupSessId);
                else { hopV = 1.2f * S; Sfx(b.Value == "allow" ? "pop" : "chirp"); }
                return true;
            }
        string id = popupSessId;
        if (doneT > 0) { doneT = 0; celebrateT = 0; UpdateTray(); }
        FocusSession(id);
        return true;
    }

    void Sfx(string name)
    {
        bool small = name == "chirp" || name == "kick" || name == "eat" || name == "jump" || name == "pop";
        if (small && !Cfg.SfxSmall) return;
        global::Sfx.Play(Cfg, name);
    }

    // ================================================================ per-tick

    /// Warns once per limit window when the 5-hour or weekly plan limit passes 80% and again at 95%.
    void CheckLimits()
    {
        if (!Cfg.LimitWarn) return;
        Limits.Info li = Limits.Get();
        if (!li.Any) return;
        WarnLimit("5h", "حد الـ 5 ساعات", li.FivePct, li.FiveReset);
        WarnLimit("7d", "الحد الأسبوعي", li.WeekPct, li.WeekReset);
    }

    void WarnLimit(string key, string name, double pct, DateTime reset)
    {
        int level = pct >= 95 ? 95 : pct >= 80 ? 80 : 0;
        if (level == 0) return;
        string mark = key + level + ":" + reset.Ticks;
        List<string> seen = new List<string>((Cfg.LimitWarned ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        if (seen.Contains(mark)) return;
        // reaching 95 first also counts as having warned about 80
        seen.Add(mark);
        if (level == 95) seen.Add(key + "80:" + reset.Ticks);
        while (seen.Count > 8) seen.RemoveAt(0);
        Cfg.LimitWarned = string.Join(",", seen.ToArray());
        Cfg.Save();
        string when = Limits.ResetText(reset);
        Nudge(new[] { name + " وصل " + (int)pct + "%", when != "" ? when : "خفّف شوي" }, IcoBolt, level == 95 ? Theme.Red : Theme.Yellow, 300);
        Chime();
        Balloon("Clawd · " + name, (int)pct + "%" + (when != "" ? " · " + when : ""));
        hopV = 1.2f * S;
    }

    void FeaturesTick()
    {
        if (summaryT > 0) summaryT--;
        if (frame % 25 != 0) return;
        if (frame % 125 == 0) CheckLimits();
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (Cfg.Summary && DateTime.Now.Hour >= Cfg.SummaryHour && Cfg.SummaryDay != today && Cfg.DoneToday > 0 &&
            Count("working") == 0 && Count("waiting") == 0 && Visible && summaryT == 0)
        {
            Cfg.SummaryDay = today;
            Cfg.Save();
            summaryT = 750;
            Sfx("nudge");
        }
    }
}

partial class PetForm
{
    void DumpState()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("act=" + act + " forced=" + forcedAct + " flying=" + flying + " dragging=" + dragging + " platform=" + onPlatform +
                          " climbSide=" + climbSide + " infoT=" + infoT + " hoverT=" + hoverT + " summaryT=" + summaryT + " visible=" + Visible +
                          " px=" + px + " py=" + py + " W=" + W + " H=" + H + " wa=" + wa);
            sb.AppendLine("phase=" + phase + " actT=" + actT + " plane=" + planeOn + " plx=" + plx + " ply=" + ply + " friend=" + friendOn + "/" + fPhase +
                          " snow=" + snowOn + " find=" + findItem + " weather=" + weatherKind + "/" + weatherTemp + " holiday=" + HolidayNow() +
                          " thinking=" + ThinkingNow() + " err=" + errT + " busy=" + !float.IsNaN(busyAnchor) + " S=" + S + " K=" + K);
            foreach (Sess s in sessions) sb.AppendLine(s.Id + " " + s.State + " " + s.Project + " ticks=" + s.Ticks);
            File.WriteAllText(Path.Combine(Paths.Data, "dump.txt"), sb.ToString());
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(Paths.Data, "dump.txt"), ex.ToString()); }
    }
}
