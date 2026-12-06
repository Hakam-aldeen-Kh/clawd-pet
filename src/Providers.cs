// Multi-provider hook installers: Claude Code, Cursor, DeepSeek, Codex.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

enum HookProvider { Claude = 0, Cursor = 1, DeepSeek = 2, Codex = 3 }

static class Providers
{
    public static readonly HookProvider[] All = { HookProvider.Claude, HookProvider.Cursor, HookProvider.DeepSeek, HookProvider.Codex };
    public static readonly string[] ShortNames = { "Claude", "Cursor", "DeepSeek", "Codex" };

    public static string Id(HookProvider p)
    {
        switch (p)
        {
            case HookProvider.Cursor: return "cursor";
            case HookProvider.DeepSeek: return "deepseek";
            case HookProvider.Codex: return "codex";
            default: return "claude";
        }
    }

    public static HookProvider Parse(string s)
    {
        if (s == null) return HookProvider.Claude;
        switch (s.Trim().ToLowerInvariant())
        {
            case "cursor": return HookProvider.Cursor;
            case "deepseek": return HookProvider.DeepSeek;
            case "codex": return HookProvider.Codex;
            default: return HookProvider.Claude;
        }
    }

    public static string DisplayName(HookProvider p)
    {
        switch (p)
        {
            case HookProvider.Cursor: return "Cursor";
            case HookProvider.DeepSeek: return "DeepSeek";
            case HookProvider.Codex: return "Codex";
            default: return "Claude Code";
        }
    }

    public static string Guide(HookProvider p)
    {
        switch (p)
        {
            case HookProvider.Cursor:
                return "اكبس «اربط» وخلاص — Clawd بيكتب إعدادات Cursor لحاله، بدون ما تعدّل أي ملف. بعدين أعد تشغيل الـ Agent. الموافقات بتضل جوا Cursor؛ Clawd بيوريك حالة الجلسات والمزاج.";
            case HookProvider.DeepSeek:
                return "اكبس «اربط» وخلاص — Clawd بيربط DeepSeek لحاله. إذا سألك عن ثقة المجلد وافق، وبعدين أعد تشغيل الجلسة.";
            case HookProvider.Codex:
                return "اكبس «اربط» وخلاص — Clawd بيكتب hooks لـ Codex. بعدين افتح Codex وشغّل /hooks ووثّق (trust) أوامر Clawd؛ بدون trust ما بتشتغل.";
            default:
                return "اكبس «اربط» وخلاص — Clawd بيربط Claude Code لحاله (جلسات + حدود الخطة). بعدين أعد تشغيل جلسات Claude Code المفتوحة.";
        }
    }

    public static string ConnectPrompt(HookProvider p)
    {
        string name = DisplayName(p);
        switch (p)
        {
            case HookProvider.Cursor:
                return "رح يربط Clawd مع Cursor تلقائياً (بيكتب hooks عندك).\nما في حاجة تعدّل ملفات بإيدك.\n\nمنكمل؟";
            case HookProvider.DeepSeek:
                return "رح يربط Clawd مع DeepSeek تلقائياً.\nما في حاجة تعدّل ملفات بإيدك.\n\nمنكمل؟";
            case HookProvider.Codex:
                return "رح يربط Clawd مع Codex تلقائياً.\nبعد الربط لازم توثّق الـ hooks من جوا Codex بـ /hooks.\n\nمنكمل؟";
            default:
                return "رح يربط Clawd مع " + name + " تلقائياً (جلسات + حدود الخطة).\nما في حاجة تعدّل ملفات بإيدك.\n\nمنكمل؟";
        }
    }

    public static bool SupportsApprove(HookProvider p)
    {
        return p == HookProvider.Claude || p == HookProvider.Codex;
    }

    public static bool SupportsStatusLine(HookProvider p)
    {
        return p == HookProvider.Claude || p == HookProvider.DeepSeek;
    }

    public static string SettingsPath(HookProvider p)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        switch (p)
        {
            case HookProvider.Cursor:
                {
                    string o = Environment.GetEnvironmentVariable("CLAWD_CURSOR_HOOKS");
                    if (!string.IsNullOrEmpty(o)) return o;
                    return Path.Combine(home, ".cursor", "hooks.json");
                }
            case HookProvider.DeepSeek:
                {
                    string o = Environment.GetEnvironmentVariable("CLAWD_DEEPSEEK_SETTINGS");
                    if (!string.IsNullOrEmpty(o)) return o;
                    return Path.Combine(home, ".deepseeker-code", "settings.json");
                }
            case HookProvider.Codex:
                {
                    string o = Environment.GetEnvironmentVariable("CLAWD_CODEX_HOOKS");
                    if (!string.IsNullOrEmpty(o)) return o;
                    string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                    if (!string.IsNullOrEmpty(codexHome)) return Path.Combine(codexHome, "hooks.json");
                    return Path.Combine(home, ".codex", "hooks.json");
                }
            default:
                return Paths.ClaudeSettings;
        }
    }

    public static bool IsInstalled(HookProvider p)
    {
        try
        {
            string path = SettingsPath(p);
            if (!File.Exists(path)) return false;
            return File.ReadAllText(path).IndexOf("ClawdPet.exe", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch { return false; }
    }

    public static bool AnyInstalled()
    {
        foreach (HookProvider p in All) if (IsInstalled(p)) return true;
        return false;
    }

    public static bool StatusLineInstalled(HookProvider p)
    {
        if (!SupportsStatusLine(p)) return IsInstalled(p);
        try
        {
            string raw;
            Dictionary<string, object> settings = LoadJson(SettingsPath(p), out raw);
            return OursStatusLine(settings);
        }
        catch { return false; }
    }

    public static bool IsFullyInstalled(HookProvider p)
    {
        if (!IsInstalled(p)) return false;
        if (SupportsStatusLine(p)) return StatusLineInstalled(p);
        return true;
    }

    public static string ConnectedSummary()
    {
        List<string> names = new List<string>();
        foreach (HookProvider p in All) if (IsInstalled(p)) names.Add(ShortNames[(int)p]);
        return names.Count == 0 ? "" : string.Join(" · ", names.ToArray());
    }

    public static bool Install(HookProvider p, string exePath)
    {
        try
        {
            switch (p)
            {
                case HookProvider.Cursor: return InstallCursor(exePath);
                case HookProvider.DeepSeek: return InstallFlatSettings(p, exePath, true);
                case HookProvider.Codex: return InstallNested(p, exePath, false, true);
                default: return InstallNested(p, exePath, true, true);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("ClawdPet: could not update " + Path.GetFileName(SettingsPath(p)) + "\n" + ex.Message);
            return false;
        }
    }

    public static bool Remove(HookProvider p)
    {
        try
        {
            switch (p)
            {
                case HookProvider.Cursor: return RemoveCursor();
                case HookProvider.DeepSeek: return RemoveFlatSettings(p, true);
                case HookProvider.Codex: return RemoveNested(p, false);
                default: return RemoveNested(p, true);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("ClawdPet: could not update " + Path.GetFileName(SettingsPath(p)) + "\n" + ex.Message);
            return false;
        }
    }

    public static void RemoveAll()
    {
        foreach (HookProvider p in All)
        {
            try { Remove(p); } catch { }
        }
    }

    public static void ReinstallInstalled(string exePath)
    {
        foreach (HookProvider p in All)
        {
            try { if (IsInstalled(p)) Install(p, exePath); } catch { }
        }
    }

    // ---------------------------------------------------------------- shared JSON helpers

    static Dictionary<string, object> LoadJson(string path, out string raw)
    {
        raw = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
        if (raw.Trim() == "") return new Dictionary<string, object>();
        return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(raw);
    }

    static void SaveJson(string path, Dictionary<string, object> settings, string raw)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (raw != "") File.WriteAllText(path + ".bak-clawdpet", raw, new UTF8Encoding(false));
        StringBuilder sb = new StringBuilder();
        Json.Write(sb, settings, 0);
        sb.Append('\n');
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    static bool CommandIsOurs(object cmd)
    {
        return Convert.ToString(cmd).IndexOf("ClawdPet.exe", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool IsOursNestedGroup(object group)
    {
        Dictionary<string, object> g = group as Dictionary<string, object>;
        if (g == null || !g.ContainsKey("hooks")) return false;
        IEnumerable hs = g["hooks"] as IEnumerable;
        if (hs == null) return false;
        foreach (object h in hs)
        {
            Dictionary<string, object> hd = h as Dictionary<string, object>;
            if (hd != null && hd.ContainsKey("command") && CommandIsOurs(hd["command"])) return true;
        }
        return false;
    }

    static bool IsOursFlatEntry(object entry)
    {
        Dictionary<string, object> e = entry as Dictionary<string, object>;
        if (e == null) return false;
        if (e.ContainsKey("command") && CommandIsOurs(e["command"])) return true;
        return IsOursNestedGroup(e);
    }

    static void StripNested(Dictionary<string, object> hooks)
    {
        List<string> keys = new List<string>(hooks.Keys);
        foreach (string k in keys)
        {
            IEnumerable arr = hooks[k] as IEnumerable;
            if (arr == null || hooks[k] is string || hooks[k] is IDictionary) continue;
            ArrayList keep = new ArrayList();
            foreach (object g in arr) if (!IsOursNestedGroup(g)) keep.Add(g);
            if (keep.Count == 0) hooks.Remove(k); else hooks[k] = keep;
        }
    }

    static void StripFlat(Dictionary<string, object> hooks)
    {
        List<string> keys = new List<string>(hooks.Keys);
        foreach (string k in keys)
        {
            IEnumerable arr = hooks[k] as IEnumerable;
            if (arr == null || hooks[k] is string || hooks[k] is IDictionary) continue;
            ArrayList keep = new ArrayList();
            foreach (object g in arr) if (!IsOursFlatEntry(g)) keep.Add(g);
            if (keep.Count == 0) hooks.Remove(k); else hooks[k] = keep;
        }
    }

    static bool OursStatusLine(Dictionary<string, object> settings)
    {
        Dictionary<string, object> sl = settings.ContainsKey("statusLine") ? settings["statusLine"] as Dictionary<string, object> : null;
        return sl != null && sl.ContainsKey("command") && CommandIsOurs(sl["command"]);
    }

    static string HookCommand(string exePath)
    {
        return "\"" + exePath.Replace('\\', '/') + "\" hook";
    }

    static string StatusCommand(string exePath)
    {
        return "\"" + exePath.Replace('\\', '/') + "\" statusline";
    }

    // ---------------------------------------------------------------- Claude / Codex nested

    static readonly string[] ClaudeEvents = {
        "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure",
        "Notification", "Stop", "SubagentStart", "SubagentStop", "SessionEnd"
    };

    static readonly string[] CodexEvents = {
        "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure",
        "Stop", "SubagentStart", "SubagentStop", "SessionEnd"
    };

    static bool InstallNested(HookProvider p, string exePath, bool withStatusLine, bool withNotification)
    {
        string path = SettingsPath(p);
        string raw;
        Dictionary<string, object> settings = LoadJson(path, out raw);
        Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
        if (hooks == null) { hooks = new Dictionary<string, object>(); settings["hooks"] = hooks; }
        StripNested(hooks);

        string command = HookCommand(exePath);
        Config cfg = Config.Load();
        List<string> events = new List<string>(p == HookProvider.Codex ? CodexEvents : ClaudeEvents);
        if (!withNotification) events.Remove("Notification");
        if (SupportsApprove(p) && cfg.ApproveFromPet) events.Add("PermissionRequest");

        foreach (string ev in events)
        {
            Dictionary<string, object> h = new Dictionary<string, object>();
            h["type"] = "command";
            h["command"] = command;
            h["timeout"] = ev == "PermissionRequest" ? Config.ApproveSeconds[cfg.ApproveWait] + 15 : 10;
            Dictionary<string, object> group = new Dictionary<string, object>();
            if (ev == "PreToolUse" || ev == "PostToolUse" || ev == "PostToolUseFailure" || ev == "PermissionRequest")
                group["matcher"] = "*";
            group["hooks"] = new ArrayList { h };
            ArrayList arr = hooks.ContainsKey(ev) ? hooks[ev] as ArrayList : null;
            if (arr == null) { arr = new ArrayList(); hooks[ev] = arr; }
            arr.Add(group);
        }

        if (SupportsApprove(p) && cfg.ApproveFromPet)
        {
            Dictionary<string, object> h = new Dictionary<string, object>();
            h["type"] = "command";
            h["command"] = "\"" + exePath.Replace('\\', '/') + "\" hook ask";
            h["timeout"] = Config.ApproveSeconds[cfg.ApproveWait] * 2 + 40;
            Dictionary<string, object> group = new Dictionary<string, object>();
            group["matcher"] = "AskUserQuestion";
            group["hooks"] = new ArrayList { h };
            ((ArrayList)hooks["PreToolUse"]).Add(group);
        }

        if (withStatusLine && (!settings.ContainsKey("statusLine") || OursStatusLine(settings)))
        {
            Dictionary<string, object> sl = new Dictionary<string, object>();
            sl["type"] = "command";
            sl["command"] = StatusCommand(exePath);
            sl["padding"] = 0;
            settings["statusLine"] = sl;
        }

        SaveJson(path, settings, raw);
        return true;
    }

    static bool RemoveNested(HookProvider p, bool withStatusLine)
    {
        string path = SettingsPath(p);
        if (!File.Exists(path) && !IsInstalled(p)) return true;
        string raw;
        Dictionary<string, object> settings = LoadJson(path, out raw);
        Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
        if (withStatusLine && OursStatusLine(settings)) settings.Remove("statusLine");
        if (hooks != null)
        {
            StripNested(hooks);
            if (hooks.Count == 0) settings.Remove("hooks");
        }
        SaveJson(path, settings, raw);
        return true;
    }

    // ---------------------------------------------------------------- DeepSeek flat settings.json

    static readonly string[] DeepSeekEvents = {
        "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure",
        "Stop", "SubagentStart", "SubagentStop", "SessionEnd"
    };

    static bool InstallFlatSettings(HookProvider p, string exePath, bool withStatusLine)
    {
        string path = SettingsPath(p);
        string raw;
        Dictionary<string, object> settings = LoadJson(path, out raw);
        Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
        if (hooks == null) { hooks = new Dictionary<string, object>(); settings["hooks"] = hooks; }
        StripFlat(hooks);

        string command = HookCommand(exePath);
        foreach (string ev in DeepSeekEvents)
        {
            Dictionary<string, object> h = new Dictionary<string, object>();
            h["type"] = "command";
            h["command"] = command;
            h["timeout"] = 10;
            if (ev == "PreToolUse" || ev == "PostToolUse" || ev == "PostToolUseFailure") h["matcher"] = "*";
            ArrayList arr = hooks.ContainsKey(ev) ? hooks[ev] as ArrayList : null;
            if (arr == null) { arr = new ArrayList(); hooks[ev] = arr; }
            arr.Add(h);
        }

        if (withStatusLine && (!settings.ContainsKey("statusLine") || OursStatusLine(settings)))
        {
            Dictionary<string, object> sl = new Dictionary<string, object>();
            sl["type"] = "command";
            sl["command"] = StatusCommand(exePath);
            sl["padding"] = 0;
            settings["statusLine"] = sl;
        }

        SaveJson(path, settings, raw);
        return true;
    }

    static bool RemoveFlatSettings(HookProvider p, bool withStatusLine)
    {
        string path = SettingsPath(p);
        if (!File.Exists(path)) return true;
        string raw;
        Dictionary<string, object> settings = LoadJson(path, out raw);
        Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
        if (withStatusLine && OursStatusLine(settings)) settings.Remove("statusLine");
        if (hooks != null)
        {
            StripFlat(hooks);
            if (hooks.Count == 0) settings.Remove("hooks");
        }
        SaveJson(path, settings, raw);
        return true;
    }

    // ---------------------------------------------------------------- Cursor hooks.json (version 1, camelCase, flat)

    static readonly string[] CursorEvents = {
        "sessionStart", "sessionEnd", "beforeSubmitPrompt", "preToolUse", "postToolUse",
        "postToolUseFailure", "stop", "subagentStart", "subagentStop"
    };

    static bool InstallCursor(string exePath)
    {
        string path = SettingsPath(HookProvider.Cursor);
        string raw;
        Dictionary<string, object> settings = LoadJson(path, out raw);
        if (!settings.ContainsKey("version")) settings["version"] = 1;
        Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
        if (hooks == null) { hooks = new Dictionary<string, object>(); settings["hooks"] = hooks; }
        StripFlat(hooks);

        string command = HookCommand(exePath);
        foreach (string ev in CursorEvents)
        {
            Dictionary<string, object> h = new Dictionary<string, object>();
            h["command"] = command;
            h["timeout"] = 10;
            ArrayList arr = hooks.ContainsKey(ev) ? hooks[ev] as ArrayList : null;
            if (arr == null) { arr = new ArrayList(); hooks[ev] = arr; }
            arr.Add(h);
        }

        SaveJson(path, settings, raw);
        return true;
    }

    static bool RemoveCursor()
    {
        string path = SettingsPath(HookProvider.Cursor);
        if (!File.Exists(path)) return true;
        string raw;
        Dictionary<string, object> settings = LoadJson(path, out raw);
        Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
        if (hooks != null)
        {
            StripFlat(hooks);
            if (hooks.Count == 0) settings.Remove("hooks");
        }
        SaveJson(path, settings, raw);
        return true;
    }
}

/// Backward-compatible facade used by install scripts and older call sites (Claude by default; Remove clears all).
static class HookInstaller
{
    public static bool StatusLineInstalled()
    {
        return Providers.StatusLineInstalled(HookProvider.Claude);
    }

    public static bool Install(string exePath)
    {
        return Providers.Install(HookProvider.Claude, exePath);
    }

    public static bool Remove()
    {
        Providers.RemoveAll();
        return true;
    }
}
