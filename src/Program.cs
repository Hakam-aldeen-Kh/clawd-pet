// ClawdPet - a pixel Claude mascot that lives above your taskbar and
// shows what your Claude Code sessions are doing.
// Pure .NET Framework 4 / WinForms, C# 5 (builds with the csc.exe shipped in Windows).
//
//   ClawdPet.exe                 run the pet (single instance)
//   ClawdPet.exe settings        open the settings window of the running pet
//   ClawdPet.exe quit            close the running pet
//   ClawdPet.exe hook            agent hook mode (Claude / Cursor / DeepSeek / Codex; reads JSON from stdin)
//   ClawdPet.exe install-hooks   add Claude Code hooks to ~/.claude/settings.json
//   ClawdPet.exe remove-hooks    remove Clawd hooks from all supported agents

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Clawd")]
[assembly: AssemblyProduct("Clawd")]
[assembly: AssemblyDescription("A pixel Claude Code desktop pet")]
[assembly: AssemblyCompany("Clawd Pet")]
[assembly: AssemblyVersion(Program.Version + ".0")]
[assembly: AssemblyFileVersion(Program.Version + ".0")]

static class Paths
{
    public static string Data { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClawdPet"); } }
    public static string Sessions { get { return Path.Combine(Data, "sessions"); } }
    public static string Config { get { return Path.Combine(Data, "config.txt"); } }
    public static string ClaudeSettings
    {
        get
        {
            string o = Environment.GetEnvironmentVariable("CLAWD_SETTINGS");
            if (!string.IsNullOrEmpty(o)) return o;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");
        }
    }
}

static class Program
{
    public const string Version = "1.1.0";
    public const string QuitEventName = "Local\\ClawdPet_Quit_v1";
    public const string SettingsEventName = "Local\\ClawdPet_Settings_v1";
    public const string DoEventName = "Local\\ClawdPet_Do_v1";
    static Mutex mutex;

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static void Signal(string name)
    {
        try { EventWaitHandle ev = EventWaitHandle.OpenExisting(name); ev.Set(); } catch { }
    }

    [STAThread]
    static int Main(string[] args)
    {
        string cmd = args.Length > 0 ? args[0].TrimStart('-', '/').ToLowerInvariant() : "";
        if (cmd == "hook") return Hook.Run(args);
        if (cmd == "install" || ((cmd == "" || cmd == "s" || cmd == "silent" || cmd == "quiet") && Installer.IsSetupName())) return Installer.Install();
        if (cmd == "uninstall") return Installer.Uninstall();
        if (cmd == "make-icon") return Installer.WriteIcon(args.Length > 1 ? args[1] : "clawd.ico");
        if (cmd == "statusline") return Limits.RunStatusLine(Hook.ReadStdin(3000));
        if (cmd == "install-hooks") return Providers.Install(HookProvider.Claude, Application.ExecutablePath) ? 0 : 1;
        if (cmd == "remove-hooks" || cmd == "uninstall-hooks") { Providers.RemoveAll(); return 0; }
        if (cmd == "quit" || cmd == "stop" || cmd == "exit") { Signal(QuitEventName); return 0; }
        if (cmd == "do" || cmd == "feed" || cmd == "show" || cmd == "hide" || cmd == "pomo")
        {
            // ClawdPet.exe do dance | feed | show | hide
            string what = cmd == "do" ? (args.Length > 1 ? args[1] : "jump") : cmd;
            try { Directory.CreateDirectory(Paths.Data); File.WriteAllText(Path.Combine(Paths.Data, "do.txt"), what); } catch { }
            Signal(DoEventName);
            return 0;
        }

        if (cmd == "apply-update") return Updater.Apply(args);
        bool justUpdated = cmd == "updated";
        if (justUpdated) cmd = "";
        if (cmd == "restart")
        {
            // started by the watchdog of a stuck pet: wait for it to be gone, then run normally
            int old;
            if (args.Length > 1 && int.TryParse(args[1], out old))
                try { System.Diagnostics.Process.GetProcessById(old).WaitForExit(10000); } catch { }
            cmd = "";
        }

        bool created;
        mutex = new Mutex(true, "Local\\ClawdPet_Single_v1", out created);
        if (!created)
        {
            if (cmd == "settings" || cmd == "")
            {
                if (args.Length > 1) try { File.WriteAllText(Path.Combine(Paths.Data, "page.txt"), args[1]); } catch { }
                Signal(SettingsEventName);
            }
            return 0;
        }

        try { SetProcessDPIAware(); } catch { }
        Installer.Refresh();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) =>
        {
            try
            {
                Directory.CreateDirectory(Paths.Data);
                File.AppendAllText(Path.Combine(Paths.Data, "error.log"), DateTime.Now.ToString("s") + " " + e.Exception + "\n\n");
            }
            catch { }
        };
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        PetForm pet = new PetForm();
        if (cmd == "settings") pet.OpenSettingsSoon();
        pet.JustUpdated = justUpdated;
        Application.Run(pet);
        GC.KeepAlive(mutex);
        return 0;
    }
}
