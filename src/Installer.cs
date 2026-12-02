// Self-installer: a copy named "ClawdPet-Setup.exe" (or "ClawdPet.exe install") installs the pet
// to %LOCALAPPDATA%\ClawdPet, links Claude Code (hooks + status line), starts it with Windows and runs it.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Installer
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Dest { get { return Path.Combine(Paths.Data, "ClawdPet.exe"); } }
    const MessageBoxOptions Rtl = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    public static bool IsSetupName()
    {
        return Path.GetFileNameWithoutExtension(Application.ExecutablePath).IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static void StopRunning()
    {
        try { EventWaitHandle ev = EventWaitHandle.OpenExisting(Program.QuitEventName); ev.Set(); } catch { }
        for (int i = 0; i < 20 && Process.GetProcessesByName("ClawdPet").Length > 0; i++) Thread.Sleep(150);
        foreach (Process p in Process.GetProcessesByName("ClawdPet"))
            if (p.Id != Process.GetCurrentProcess().Id) try { p.Kill(); } catch { }
    }

    public static int Install()
    {
        if (MessageBox.Show(
            "رح نصّب Clawd على جهازك:\n\n" +
            "• ينحط بـ " + Paths.Data + "\n" +
            "• يتربط مع Claude Code (hooks و statusLine بـ ~/.claude/settings.json، مع نسخة احتياطية)\n" +
            "• يشتغل لحاله مع ويندوز\n\nمنكمل؟",
            "تنصيب Clawd", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Rtl) != DialogResult.Yes)
            return 1;
        try
        {
            StopRunning();
            Directory.CreateDirectory(Paths.Data);
            string self = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(Dest), StringComparison.OrdinalIgnoreCase))
            {
                Exception last = null;
                for (int i = 0; i < 40; i++)   // hooks may be running the old copy for a moment
                {
                    try { File.Copy(self, Dest, true); last = null; break; }
                    catch (Exception ex) { last = ex; Thread.Sleep(250); }
                }
                if (last != null) throw last;
            }
            if (!HookInstaller.Install(Dest)) return 1;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue("ClawdPet", "\"" + Dest + "\"");
            Process.Start(Dest);
            MessageBox.Show("تم! Clawd صار منصّب وشغّال.\n\nأيقونته جنب الساعة، ومنها الإعدادات.\nافتح جلسة Claude جديدة ليبلّش يتابعها.",
                "تنصيب Clawd", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, Rtl);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show("ما زبط التنصيب:\n" + ex.Message, "تنصيب Clawd", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);
            return 1;
        }
    }

    public static int Uninstall()
    {
        if (MessageBox.Show("بدك تشيل Clawd؟\nرح ينشال ربطه مع Claude Code، وما عاد يشتغل مع ويندوز، وتنمسح ملفاته.",
            "إزالة Clawd", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, Rtl) != DialogResult.Yes)
            return 1;
        StopRunning();
        HookInstaller.Remove();
        try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) k.DeleteValue("ClawdPet", false); } catch { }
        // delete the folder once this process has exited
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + Paths.Data + "\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false;
            Process.Start(psi);
        }
        catch { }
        MessageBox.Show("انشال Clawd. مع السلامة!", "إزالة Clawd", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, Rtl);
        return 0;
    }
}
