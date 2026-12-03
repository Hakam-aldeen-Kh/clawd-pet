// Keyboard shortcuts, quick actions on a session, the "what did Claude do?" summary and update checks.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

partial class PetForm
{
    // ================================================================ keyboard shortcuts

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    const int HkJump = 1, HkHide = 2;
    const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;
    bool hotkeysOn;

    /// Ctrl+Alt+C: go to the session that needs you. Ctrl+Alt+H: hide / show Clawd.
    public void ApplyHotkeys()
    {
        if (hotkeysOn) { UnregisterHotKey(Handle, HkJump); UnregisterHotKey(Handle, HkHide); hotkeysOn = false; }
        if (!Cfg.Hotkeys) return;
        bool a = RegisterHotKey(Handle, HkJump, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.C);
        bool b = RegisterHotKey(Handle, HkHide, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.H);
        hotkeysOn = true;
        if (!a || !b)
        {
            string taken = (!a ? "Ctrl+Alt+C" : "") + (!a && !b ? " و " : "") + (!b ? "Ctrl+Alt+H" : "");
            Log("hotkey not registered (taken by another app): " + taken);
            Think(taken + " مستعمل ببرنامج تاني", 90);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)   // WM_HOTKEY
        {
            int id = m.WParam.ToInt32();
            if (id == HkJump) JumpToNeeded();
            else if (id == HkHide) { if (Visible || autoHidden) SetHidden(true, true); else TrayToggle(); }
            return;
        }
        base.WndProc(ref m);
    }

    /// The session that most needs you: waiting first (oldest), then the one that finished last, then a working one.
    void JumpToNeeded()
    {
        Sess pick = First("waiting");
        if (pick == null)
            foreach (Sess s in sessions)
                if (s.State == "done" && (pick == null || s.Ticks > pick.Ticks)) pick = s;
        if (pick == null) pick = First("working");
        if (pick == null) { if (Visible) Think("ما في جلسات هلق", 60); return; }
        if (pick.Id == doneSessId && doneT > 0) { doneT = 0; celebrateT = 0; UpdateTray(); }
        FocusSession(pick.Id);
    }

    // ================================================================ quick actions on a session (right click in the card)

    bool SessionMenuAt()
    {
        if (lastCard.IsEmpty) return false;
        Point fp = FramePoint(Cursor.Position);
        foreach (KeyValuePair<RectangleF, string> row in cardRows)
            if (row.Key.Contains(fp)) { ShowSessionMenu(row.Value); return true; }
        return false;
    }

    void ShowSessionMenu(string id)
    {
        Sess s = null;
        foreach (Sess x in sessions) if (x.Id == id) s = x;
        if (s == null) return;
        string cwd = s.Cwd;
        bool hasDir = !string.IsNullOrEmpty(cwd) && Directory.Exists(cwd);

        ContextMenuStrip m = new ContextMenuStrip();
        m.RightToLeft = RightToLeft.Yes;
        m.Renderer = new DarkMenuRenderer();
        m.ShowImageMargin = false;
        m.Font = Theme.Font(9.5f, false);
        m.ForeColor = Theme.Fg;
        ToolStripMenuItem head = new ToolStripMenuItem(s.Project) { Enabled = false };
        ToolStripMenuItem go = Item("روح على الجلسة", () => FocusSession(id));
        ToolStripMenuItem folder = Item("افتح مجلد المشروع", () => Run("explorer.exe", Quote(cwd), null));
        ToolStripMenuItem term = Item("افتح ترمينال هون", () => OpenTerminal(cwd, null));
        ToolStripMenuItem claude = Item("جلسة Claude جديدة هون", () => OpenTerminal(cwd, "claude"));
        ToolStripMenuItem copy = Item("انسخ المسار", () => { try { Clipboard.SetText(cwd); Think("نسخت المسار", 50); } catch { } });
        folder.Enabled = term.Enabled = claude.Enabled = hasDir;
        copy.Enabled = !string.IsNullOrEmpty(cwd);
        m.Items.AddRange(new ToolStripItem[] { head, new ToolStripSeparator(), go, folder, term, claude, copy });
        m.Closed += (a, b) => BeginInvoke((MethodInvoker)m.Dispose);
        hoverT = 0; infoT = 0;
        m.Show(Cursor.Position);
    }

    static string Quote(string path)
    {
        // "D:\" would escape its closing quote
        string p = (path ?? "").TrimEnd('\\');
        if (p.EndsWith(":")) p += "\\.";
        return "\"" + p + "\"";
    }

    void Run(string exe, string args, string dir)
    {
        try
        {
            ProcessStartInfo si = new ProcessStartInfo(exe, args ?? "");
            si.UseShellExecute = true;
            if (dir != null) si.WorkingDirectory = dir;
            Process.Start(si);
        }
        catch (Exception ex) { Think("ما زبط: " + ex.Message, 80); }
    }

    /// Windows Terminal in that folder (running 'command' if given), or a PowerShell window when it is missing.
    void OpenTerminal(string cwd, string command)
    {
        string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
        if (File.Exists(wt))
            Run(wt, "-d " + Quote(cwd) + (command != null ? " cmd /k " + command : ""), cwd);
        else
            Run("powershell.exe", command != null ? "-NoExit -Command " + command : "-NoExit", cwd);
    }

    // ================================================================ "what did Claude do?"

    TurnSummary turnSum;
    int turnSumT;
    bool turnSumLoading;

    void ShowTurnSummary(string id)
    {
        Sess s = null;
        foreach (Sess x in sessions) if (x.Id == id) s = x;
        if (s == null || turnSumLoading) return;
        string transcript = s.Transcript, project = s.Project;
        turnSumLoading = true; turnSum = null; turnSumT = 750;
        doneT = 0; celebrateT = 0; UpdateTray();
        Thread t = new Thread(() =>
        {
            TurnSummary r = TurnSummary.Read(transcript, project);
            Post(() => { turnSum = r; turnSumLoading = false; turnSumT = 750; });
        });
        t.IsBackground = true;
        t.Start();
    }

    /// "ClawdPet.exe do what": the summary of the session that finished last.
    void ShowLatestTurnSummary()
    {
        Sess pick = null;
        foreach (Sess s in sessions) if (s.State == "done" && (pick == null || s.Ticks > pick.Ticks)) pick = s;
        if (pick == null) foreach (Sess s in sessions) if (pick == null || s.Ticks > pick.Ticks) pick = s;
        if (pick != null) ShowTurnSummary(pick.Id);
    }

    static string Dur(TimeSpan t)
    {
        if (t.TotalHours >= 1) return (int)t.TotalHours + " س " + t.Minutes + " د";
        if (t.TotalMinutes >= 1) return (int)t.TotalMinutes + " د " + t.Seconds + " ث";
        return Math.Max(1, (int)t.TotalSeconds) + " ث";
    }

    void DrawTurnSummary(Graphics g, int centerX, int bottomY)
    {
        Font fT = F(10.5f, true), fS = F(8.5f, false), fH = F(8.5f, true), fM = Theme.MonoFont(), fX = F(7.5f, false);
        int w = Theme.Px(340), pad = Theme.Px(14), badge = Theme.Px(30);
        TurnSummary t = turnSum;
        float lineM = fM.GetHeight(g) + Theme.Px(3), lineS = Theme.Px(20);
        int files = t == null ? 0 : Math.Min(5, t.Files.Count), cmds = t == null ? 0 : Math.Min(3, t.Commands.Count);

        float h = pad + badge + Theme.Px(10);
        if (t == null || t.Error != "") h += lineS;
        else
        {
            h += Theme.Px(26) + Theme.Px(10);                                                   // stat chips
            if (t.Files.Count > 0) h += lineS + files * lineM + (t.Files.Count > files ? lineM : 0) + Theme.Px(8);
            if (t.Commands.Count > 0) h += lineS + cmds * lineM + (t.CommandCount > cmds ? lineM : 0) + Theme.Px(8);
            if (t.Files.Count == 0 && t.Commands.Count == 0) h += lineS;
        }
        h += Theme.Px(16) + pad;
        Rectangle r = Frame(g, w, (int)Math.Ceiling(h), centerX, bottomY, false);
        int R = r.Right - pad, L = r.X + pad;
        float cy = r.Y + pad;

        Badge(g, 2, Theme.Green, R - badge, (int)cy, badge);
        Txt(g, "شو عمل Claude", fT, new RectangleF(L, cy - 1, R - badge - Theme.Px(10) - L, badge * 0.58f), PopFg, 0);
        Txt(g, turnSum != null ? turnSum.Project : "", F(8f, false), new RectangleF(L, cy + badge * 0.55f, R - badge - Theme.Px(10) - L, badge * 0.45f), PopSub, 0);
        cy += badge + Theme.Px(10);

        if (t == null || t.Error != "")
        {
            Txt(g, t == null ? "عم اقرا سجل الجلسة…" : t.Error, fS, new RectangleF(L, cy, R - L, lineS), PopSub, 0);
            cy += lineS;
        }
        else
        {
            // stat chips, right to left: time · tools · tokens · agents
            float right = R;
            List<string> chips = new List<string>();
            if (t.Took.Ticks > 0) chips.Add(Dur(t.Took));
            chips.Add(t.Tools + " أداة");
            if (t.InTokens + t.OutTokens > 0) chips.Add(Usage.Tokens(t.InTokens) + " داخل · " + Usage.Tokens(t.OutTokens) + " طالع");
            if (t.Agents > 0) chips.Add(t.Agents + " وكيل");
            foreach (string c in chips)
            {
                if (right - Meas(g, c, F(8f, true)).Width - Theme.Px(14) < L) break;
                right = Chip(g, c, F(8f, true), right, cy, Theme.Px(22), Theme.Accent) - Theme.Px(6);
            }
            cy += Theme.Px(26) + Theme.Px(10);

            if (t.Files.Count > 0)
            {
                Txt(g, "ملفات تعدّلت (" + t.Files.Count + ")", fH, new RectangleF(L, cy, R - L, lineS), PopSub, 0);
                cy += lineS;
                for (int i = 0; i < files; i++) { Txt(g, t.Files[i], fM, new RectangleF(L, cy, R - L, lineM), PopFg, 0); cy += lineM; }
                if (t.Files.Count > files) { Txt(g, "+" + (t.Files.Count - files) + " كمان", fX, new RectangleF(L, cy, R - L, lineM), PopSub, 0); cy += lineM; }
                cy += Theme.Px(8);
            }
            if (t.Commands.Count > 0)
            {
                Txt(g, "أوامر (" + t.CommandCount + ")", fH, new RectangleF(L, cy, R - L, lineS), PopSub, 0);
                cy += lineS;
                for (int i = 0; i < cmds; i++) { Txt(g, t.Commands[i], fM, new RectangleF(L, cy, R - L, lineM), Color.FromArgb(232, 214, 196), 0); cy += lineM; }
                if (t.CommandCount > cmds) { Txt(g, "+" + (t.CommandCount - cmds) + " كمان", fX, new RectangleF(L, cy, R - L, lineM), PopSub, 0); cy += lineM; }
                cy += Theme.Px(8);
            }
            if (t.Files.Count == 0 && t.Commands.Count == 0)
            {
                Txt(g, "ما عدّل ملفات وما شغّل أوامر، بس حكى", fS, new RectangleF(L, cy, R - L, lineS), PopSub, 0);
                cy += lineS;
            }
        }
        Txt(g, "اكبس لتسكّر", fX, new RectangleF(L, r.Bottom - pad - Theme.Px(14), R - L, Theme.Px(14)), Alpha(PopSub, 170), 2);
    }

    /// The "done" bubble, with a "what happened?" button.
    void DrawDone(Graphics g, int centerX, int bottomY)
    {
        Font f1 = F(10f, true), f2 = F(8.5f, false), fb = F(8.5f, true);
        int pad = Theme.Px(12), badge = Theme.Px(30), btnH = Theme.Px(26);
        string l1 = doneLines[0], l2 = doneLines.Length > 1 ? doneLines[1] : "", btn = "شو صار؟";
        SizeF s1 = Meas(g, l1, f1), s2 = Meas(g, l2, f2), sb = Meas(g, btn, fb);
        float btnW = sb.Width + Theme.Px(22);
        int w = (int)Math.Min(Theme.Px(400), Math.Max(Theme.Px(230), Math.Max(s1.Width, s2.Width) + badge + btnW + 2 * pad + Theme.Px(22)));
        float th = s1.Height + Theme.Px(3) + s2.Height;
        int h = (int)Math.Ceiling(Math.Max(badge, th) + 2 * pad);
        Rectangle r = Frame(g, w, h, centerX, bottomY, false);
        int R = r.Right - pad, L = r.X + pad;
        Badge(g, 2, Theme.Green, R - badge, r.Y + (h - badge) / 2, badge);
        float tx = R - badge - Theme.Px(10), ty = r.Y + (h - th) / 2f;
        RectangleF b = new RectangleF(L, r.Y + (h - btnH) / 2f, btnW, btnH);
        Txt(g, l1, f1, new RectangleF(b.Right + Theme.Px(8), ty, tx - b.Right - Theme.Px(8), s1.Height), PopFg, 0);
        Txt(g, l2, f2, new RectangleF(b.Right + Theme.Px(8), ty + s1.Height + Theme.Px(3), tx - b.Right - Theme.Px(8), s2.Height), PopSub, 0);
        string val = "summary:" + doneSessId;
        bool hot = hoverBtn == val;
        FillRound(g, hot ? Color.FromArgb(255, PopRaised.R + 18, PopRaised.G + 18, PopRaised.B + 18) : PopRaised, b, btnH / 2f);
        using (Pen pen = new Pen(Alpha(Theme.Green, hot ? 200 : 130), 1))
        using (System.Drawing.Drawing2D.GraphicsPath gp = RoundRect(new RectangleF(b.X + 0.5f, b.Y + 0.5f, b.Width - 1, b.Height - 1), btnH / 2f))
            g.DrawPath(pen, gp);
        Txt(g, btn, fb, b, PopFg, 1);
        permButtons.Add(new KeyValuePair<RectangleF, string>(b, val));
    }

    // ================================================================ updates

    Updater.Release pendingUpdate;
    ToolStripMenuItem miUpdate;
    public bool JustUpdated;
    bool updating;

    void StartUpdateChecks()
    {
        Thread t = new Thread(() =>
        {
            Thread.Sleep(30000);
            while (true)
            {
                if (Cfg.UpdateCheck)
                {
                    try
                    {
                        Updater.Release r = Updater.Check(Cfg.UpdateRepo);
                        if (r != null) Post(() => OnUpdateAvailable(r));
                    }
                    catch { }   // offline, private repository, rate limit: try again later
                }
                Thread.Sleep(TimeSpan.FromHours(6));
            }
        });
        t.IsBackground = true;
        t.Priority = ThreadPriority.BelowNormal;
        t.Start();
    }

    void OnUpdateAvailable(Updater.Release r)
    {
        pendingUpdate = r;
        if (miUpdate != null) { miUpdate.Text = "حدّث لـ " + r.Tag; miUpdate.Visible = true; }
        if (Cfg.UpdateSeen == r.Tag) return;
        Cfg.UpdateSeen = r.Tag; Cfg.Save();
        Nudge(new[] { "في نسخة جديدة " + r.Tag, "حدّث من قائمة الأيقونة" }, IcoStar, Theme.Accent, 300);
        Chime();
        Balloon("Clawd · نسخة جديدة " + r.Tag, r.Notes != "" ? r.Notes : "حدّث من قائمة الأيقونة");
    }

    public void StartUpdate()
    {
        Updater.Release r = pendingUpdate;
        if (r == null || updating) return;
        updating = true;
        Think("عم نزّل " + r.Tag + "…", 200);
        Thread t = new Thread(() =>
        {
            string err = Updater.Download(r);
            Post(() =>
            {
                updating = false;
                if (err != null) { Think(err, 160); Log("update failed: " + err); return; }
                ExitApp();   // the downloaded build replaces this one and starts again
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    void MoreTick()
    {
        if (turnSumT > 0 && !turnSumLoading) turnSumT--;
    }
}
