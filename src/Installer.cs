// Self-installer: a copy named "ClawdPet-Setup.exe" (or "ClawdPet.exe install") opens a setup window that
// installs the pet to %LOCALAPPDATA%\ClawdPet like a normal Windows app: Start Menu (and optional desktop)
// shortcut, an entry in Settings > Apps (Add/Remove Programs), start with Windows, and the Claude Code link.
// The pet's data (config.txt, history.txt, its level and collection) lives in the same folder and is kept on
// reinstall, update and uninstall, unless the user ticks "delete its data" when uninstalling.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Installer
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ClawdPet";
    public const string AppName = "Clawd";
    public static string Dest { get { return Path.Combine(Paths.Data, "ClawdPet.exe"); } }
    static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); } }
    static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); } }
    const MessageBoxOptions Rtl = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    public static bool IsSetupName()
    {
        return Path.GetFileNameWithoutExtension(Application.ExecutablePath).IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static bool RunningInstalled()
    {
        return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(Dest), StringComparison.OrdinalIgnoreCase);
    }

    public static string InstalledVersion()
    {
        try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UninstallKey)) return k == null ? null : k.GetValue("DisplayVersion") as string; }
        catch { return null; }
    }

    public static bool StartsWithWindows()
    {
        try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("ClawdPet") != null; }
        catch { return false; }
    }

    static void StopRunning()
    {
        try { EventWaitHandle ev = EventWaitHandle.OpenExisting(Program.QuitEventName); ev.Set(); } catch { }
        for (int i = 0; i < 20 && Others().Length > 0; i++) Thread.Sleep(150);
        foreach (Process p in Others()) try { p.Kill(); } catch { }
    }

    static Process[] Others()
    {
        int me = Process.GetCurrentProcess().Id;
        return Array.FindAll(Process.GetProcessesByName("ClawdPet"), p => p.Id != me);
    }

    static void PrepUi()
    {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (Bitmap b = new Bitmap(1, 1)) using (Graphics g = Graphics.FromImage(b)) Theme.K = g.DpiX / 96f;
    }

    static bool Silent()
    {
        foreach (string a in Environment.GetCommandLineArgs())
        {
            string x = a.TrimStart('-', '/').ToLowerInvariant();
            if (x == "s" || x == "silent" || x == "quiet") return true;
        }
        return false;
    }

    /// "ClawdPet-Setup.exe /S": install with the defaults and no window (keeps existing choices and data).
    public static int Install()
    {
        if (Silent())
        {
            try
            {
                bool there = File.Exists(Dest);
                DoInstall(true, !there || StartsWithWindows(), File.Exists(DesktopLink));
                Process.Start(Dest);
                return 0;
            }
            catch { return 1; }
        }
        PrepUi();
        SetupForm f = new SetupForm(false);
        Application.Run(f);
        return f.Result;
    }

    public static int Uninstall()
    {
        if (Silent()) { DoUninstall(false); return 0; }
        PrepUi();
        SetupForm f = new SetupForm(true);
        Application.Run(f);
        return f.Result;
    }

    /// Copies this exe into place and registers it. Throws on failure.
    public static void DoInstall(bool hooks, bool startup, bool desktop)
    {
        StopRunning();
        Directory.CreateDirectory(Paths.Data);
        if (!RunningInstalled())
        {
            Exception last = null;
            for (int i = 0; i < 40; i++)   // hooks may be running the old copy for a moment
            {
                try { File.Copy(Application.ExecutablePath, Dest, true); last = null; break; }
                catch (Exception ex) { last = ex; Thread.Sleep(250); }
            }
            if (last != null) throw last;
        }
        if (hooks && !Providers.Install(HookProvider.Claude, Dest)) throw new Exception("ما قدرت عدّل ~/.claude/settings.json");
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (startup) k.SetValue("ClawdPet", "\"" + Dest + "\"");
            else k.DeleteValue("ClawdPet", false);
        }
        Register(Dest);
        MakeLink(StartMenuLink, Dest);
        if (desktop) MakeLink(DesktopLink, Dest);
        else try { if (File.Exists(DesktopLink)) File.Delete(DesktopLink); } catch { }
    }

    /// The entry in Settings > Apps.
    public static void Register(string exe)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppName + " (Claude pet)");
            k.SetValue("DisplayVersion", Program.Version);
            k.SetValue("Publisher", "Clawd Pet");
            k.SetValue("DisplayIcon", exe + ",0");
            k.SetValue("InstallLocation", Path.GetDirectoryName(exe));
            k.SetValue("UninstallString", "\"" + exe + "\" uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            try { k.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord); } catch { }
        }
    }

    /// Called when the installed pet starts: older installs (and updates) get the Apps entry and Start Menu link.
    public static void Refresh()
    {
        try
        {
            if (!RunningInstalled()) return;
            string v = InstalledVersion();
            if (v == Program.Version) return;
            Register(Dest);
            if (v == null) MakeLink(StartMenuLink, Dest);
        }
        catch { }
    }

    static void MakeLink(string link, string target)
    {
        try
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            try
            {
                object l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { link });
                Type lt = l.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, l, new object[] { target });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, l, new object[] { Path.GetDirectoryName(target) });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, l, new object[] { target + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, l, new object[] { "Clawd: رفيق بكسلي لـ Claude Code" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
                Marshal.ReleaseComObject(l);
            }
            finally { Marshal.ReleaseComObject(sh); }
        }
        catch { }
    }

    public static void DoUninstall(bool wipeData)
    {
        StopRunning();
        Providers.RemoveAll();
        try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) k.DeleteValue("ClawdPet", false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey); } catch { }
        try { if (File.Exists(StartMenuLink)) File.Delete(StartMenuLink); } catch { }
        try { if (File.Exists(DesktopLink)) File.Delete(DesktopLink); } catch { }
        // the exe may be this very process: delete it once we have exited
        string d = Paths.Data;
        string cmd = wipeData
            ? "rmdir /s /q \"" + d + "\""
            : "del /f /q \"" + Dest + "\" & rmdir /s /q \"" + Paths.Sessions + "\" & rmdir /s /q \"" + Path.Combine(d, "update") + "\"";
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & " + cmd);
            psi.CreateNoWindow = true; psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
        }
        catch { }
    }

    public static void ShowError(string title, Exception ex)
    {
        MessageBox.Show(ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);
    }

    /// Writes a multi-size .ico of the pet (used by build.ps1 to embed the exe icon).
    public static int WriteIcon(string path)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        byte[][] pngs = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            int n = sizes[i];
            using (Bitmap b = new Bitmap(n, n))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.Clear(Color.Transparent);
                    int c = Math.Max(1, n / 14);
                    Pose p = new Pose(); p.Reset();
                    p.Eyes = Sprite.EyeOpen;
                    int ox = (n - 12 * c) / 2, oy = (n - 10 * c) / 2 + c / 2;
                    Sprite.Draw(g, ox, oy, c, p, Skins.All[0], 0, 0);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    if (n >= 256) b.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    else
                    {
                        // classic 32-bit DIB entry: every reader (also System.Drawing.Icon) handles it
                        BinaryWriter d = new BinaryWriter(ms);
                        d.Write(40); d.Write(n); d.Write(n * 2); d.Write((short)1); d.Write((short)32);
                        d.Write(0); d.Write(0); d.Write(0); d.Write(0); d.Write(0); d.Write(0);
                        for (int yy = n - 1; yy >= 0; yy--)
                            for (int xx = 0; xx < n; xx++)
                            {
                                Color px = b.GetPixel(xx, yy);
                                d.Write(px.B); d.Write(px.G); d.Write(px.R); d.Write(px.A);
                            }
                        int maskRow = ((n + 31) / 32) * 4;
                        d.Write(new byte[maskRow * n]);
                        d.Flush();
                    }
                    pngs[i] = ms.ToArray();
                }
            }
        }
        using (BinaryWriter w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int off = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(pngs[i].Length); w.Write(off);
                off += pngs[i].Length;
            }
            foreach (byte[] p in pngs) w.Write(p);
        }
        return 0;
    }
}

/// The setup / uninstall window, in the same dark style as the settings.
class SetupForm : Form
{
    public int Result = 1;
    readonly bool uninstall;
    readonly Panel body = new Panel();
    PetPreview preview;

    public SetupForm(bool uninstall)
    {
        this.uninstall = uninstall;
        Text = uninstall ? "إزالة Clawd" : "تنصيب Clawd";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false; MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Bg; ForeColor = Theme.Fg;
        Font = Theme.Font(9.5f, false);
        RightToLeft = RightToLeft.Yes;
        ClientSize = new Size(Theme.Px(480), Theme.Px(uninstall ? 490 : 560));
        Config cfg = File.Exists(Paths.Config) ? Config.Load() : new Config();
        int sk = cfg.Skin >= 0 && cfg.Skin < Skins.All.Length ? cfg.Skin : 0;
        try { Icon = Sprite.MakeIcon(Skins.All[sk], 0, Color.Empty); } catch { }

        preview = new PetPreview();
        preview.SkinIndex = sk; preview.Acc = cfg.Accessory;
        preview.BackColor = Theme.Bg;
        preview.SetBounds(Theme.Px(24), Theme.Px(20), ClientSize.Width - Theme.Px(48), Theme.Px(150));
        Controls.Add(preview);

        body.SetBounds(0, Theme.Px(178), ClientSize.Width, ClientSize.Height - Theme.Px(178));
        body.BackColor = Theme.Bg;
        Controls.Add(body);
        if (uninstall) BuildUninstall(); else BuildInstall();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(Handle); }

    int y;
    T Add<T>(T c, int h, int gap) where T : Control
    {
        int pad = Theme.Px(24);
        c.BackColor = Theme.Bg;
        c.SetBounds(pad, y, body.Width - 2 * pad, h > 0 ? h : c.Height);
        body.Controls.Add(c);
        y += c.Height + gap;
        return c;
    }

    Label Lbl(string text, float pt, bool bold, Color c, int h)
    {
        Label l = new Label();
        l.Text = text; l.Font = Theme.Font(pt, bold); l.ForeColor = c;
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.RightToLeft = RightToLeft.Yes;
        return Add(l, Theme.Px(h), 0);
    }

    void Buttons(string okText, Color? tint, string cancelText, Action ok)
    {
        int pad = Theme.Px(24), bh = Theme.Px(40), gap = Theme.Px(10);
        int bw = (body.Width - 2 * pad - gap) / 2;
        int by = body.Height - pad - bh;
        FlatButton okB = new FlatButton(okText, tint == null);
        okB.Tint = tint;
        okB.BackColor = Theme.Bg;
        okB.SetBounds(body.Width - pad - bw, by, bw, bh);
        okB.Click += (s, e) => ok();
        body.Controls.Add(okB);
        if (cancelText != null)
        {
            FlatButton no = new FlatButton(cancelText, false);
            no.BackColor = Theme.Bg;
            no.SetBounds(pad, by, bw, bh);
            no.Click += (s, e) => Close();
            body.Controls.Add(no);
        }
        else okB.SetBounds(pad, by, body.Width - 2 * pad, bh);
    }

    void Clear() { body.Controls.Clear(); y = 0; }

    void BuildInstall()
    {
        Clear();
        string old = Installer.InstalledVersion();
        bool there = File.Exists(Installer.Dest);
        string verb = !there ? "تنصيب" : old == Program.Version ? "إعادة تنصيب" : "تحديث";

        Lbl("Clawd", 18f, true, Theme.Fg, 38);
        Lbl("رفيق بكسلي بيعيش فوق شريط المهام وبيتابع جلسات Claude Code · نسخة " + Program.Version, 9f, false, Theme.Sub, 24);
        y += Theme.Px(10);

        Config cfg = File.Exists(Paths.Config) ? Config.Load() : null;
        if (cfg != null)
            Add(new HintBox("لقيت داتا " + cfg.Name + ": مستوى " + cfg.Level() + " و" + cfg.TotalDone + " مهمة خلصت. رح تضل محفوظة متل ما هي.", 44), 0, Theme.Px(10));
        else y += Theme.Px(6);

        ToggleRow hooks = Add(new ToggleRow("اربطه مع Claude Code", "بيضيف hooks لإعدادات Claude Code، مع نسخة احتياطية", true), 0, Theme.Px(8));
        ToggleRow start = Add(new ToggleRow("يشتغل لحاله مع ويندوز", null, !there || Installer.StartsWithWindows()), 0, Theme.Px(8));
        ToggleRow desk = Add(new ToggleRow("اختصار على سطح المكتب", "وبكل الأحوال بتلاقيه بقائمة ابدأ وبإعدادات التطبيقات", false), 0, Theme.Px(8));

        Buttons(verb, null, "إلغاء", () =>
        {
            Cursor = Cursors.WaitCursor;
            Enabled = false;
            try { Installer.DoInstall(hooks.Checked, start.Checked, desk.Checked); }
            catch (Exception ex) { Enabled = true; Cursor = Cursors.Default; Installer.ShowError("ما زبط التنصيب", ex); return; }
            Enabled = true; Cursor = Cursors.Default;
            Result = 0;
            try { Process.Start(Installer.Dest); } catch { }
            Done("تم! " + (cfg != null ? cfg.Name : "Clawd") + " صار شغّال",
                "أيقونته جنب الساعة، ومنها الإعدادات. بتلاقيه بقائمة ابدأ باسم Clawd، وبتقدر تشيله من إعدادات ويندوز > التطبيقات." +
                (hooks.Checked ? "\nافتح جلسة Claude جديدة ليبلّش يتابعها." : ""));
        });
    }

    void BuildUninstall()
    {
        Clear();
        Config cfg = File.Exists(Paths.Config) ? Config.Load() : new Config();
        Lbl("بدك تشيل " + cfg.Name + "؟", 16f, true, Theme.Fg, 36);
        Lbl("رح ينشال ربطه مع Claude Code، وما عاد يشتغل مع ويندوز", 9f, false, Theme.Sub, 24);
        y += Theme.Px(14);
        ToggleRow wipe = Add(new ToggleRow("امسح داتاه كمان", "المستوى (" + cfg.Level() + ")، المجموعة، الإعدادات والتاريخ", false), 0, Theme.Px(10));
        HintBox note = Add(new HintBox("داتاه رح تضل محفوظة، فإذا رجعت نصّبته بيرجع متل ما كان.", 44), 0, 0);
        wipe.Changed += (s, e) => note.Text = wipe.Checked ? "رح تنمسح كل داتاه وما فيك ترجّعها." : "داتاه رح تضل محفوظة، فإذا رجعت نصّبته بيرجع متل ما كان.";

        Buttons("شيله", Theme.Red, "خليه", () =>
        {
            Cursor = Cursors.WaitCursor;
            try { Installer.DoUninstall(wipe.Checked); } catch (Exception ex) { Cursor = Cursors.Default; Installer.ShowError("ما زبطت الإزالة", ex); return; }
            Cursor = Cursors.Default;
            Result = 0;
            Done("انشال. مع السلامة!", wipe.Checked ? "انمسح كل شي." : "داتاه محفوظة بـ " + Paths.Data + " لما ترجع.");
        });
    }

    void Done(string title, string text)
    {
        Clear();
        y += Theme.Px(8);
        Lbl(title, 16f, true, Theme.Fg, 40);
        Label l = Lbl(text, 9.5f, false, Theme.Sub, 110);
        l.TextAlign = ContentAlignment.TopCenter;
        Buttons("تمام", null, null, Close);
    }
}
