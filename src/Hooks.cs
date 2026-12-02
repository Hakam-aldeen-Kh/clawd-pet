// Claude Code hook handling: session status files, hook entry point and installer.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// ---------------------------------------------------------------- sessions

class Sess
{
    public string Id = "", State = "", Cwd = "", Detail = "";
    public string Transcript = "", Tool = "", Question = "";
    public string Window = "";   // "hwnd|processName" of the window hosting the session (terminal, editor or Claude app)   // Question: "count|text\x1fopt1\x1fopt2"

    public int QuestionCount
    {
        get { int bar = Question.IndexOf('|'); int n; return bar > 0 && int.TryParse(Question.Substring(0, bar), out n) ? n : (Question == "" ? 0 : 1); }
    }

    public string QuestionText
    {
        get { string q = Question.Substring(Question.IndexOf('|') + 1); int i = q.IndexOf('\x1f'); return i < 0 ? q : q.Substring(0, i); }
    }

    public string[] QuestionOptions
    {
        get
        {
            string q = Question.Substring(Question.IndexOf('|') + 1);
            string[] parts = q.Split('\x1f');
            string[] o = new string[Math.Max(0, parts.Length - 1)];
            Array.Copy(parts, 1, o, 0, o.Length);
            return o;
        }
    }
    public long Ticks, Since;

    public string Project
    {
        get
        {
            if (string.IsNullOrEmpty(Cwd)) return "Claude";
            string n = Path.GetFileName(Cwd.TrimEnd('\\', '/'));
            return string.IsNullOrEmpty(n) ? Cwd : n;
        }
    }

    public static Sess Load(string file)
    {
        try
        {
            string[] l = File.ReadAllLines(file, Encoding.UTF8);
            if (l.Length < 3) return null;
            Sess s = new Sess();
            s.Id = Path.GetFileNameWithoutExtension(file);
            s.State = l[0].Trim();
            s.Ticks = long.Parse(l[1].Trim(), CultureInfo.InvariantCulture);
            s.Since = long.Parse(l[2].Trim(), CultureInfo.InvariantCulture);
            s.Cwd = l.Length > 3 ? l[3] : "";
            s.Detail = l.Length > 4 ? l[4] : "";
            s.Transcript = l.Length > 5 ? l[5] : "";
            s.Tool = l.Length > 6 ? l[6] : "";
            s.Question = l.Length > 7 ? l[7] : "";
            s.Window = l.Length > 8 ? l[8] : "";
            return s;
        }
        catch { return null; }
    }

    static string Clean(string v) { return (v ?? "").Replace("\r", " ").Replace("\n", " "); }

    public void Save(string file)
    {
        string tmp = file + "." + Process.GetCurrentProcess().Id + ".tmp";
        File.WriteAllText(tmp, State + "\n" + Ticks.ToString(CultureInfo.InvariantCulture) + "\n" +
            Since.ToString(CultureInfo.InvariantCulture) + "\n" + (Cwd ?? "").Replace("\n", " ") + "\n" +
            Clean(Detail) + "\n" + Clean(Transcript) + "\n" + Clean(Tool) + "\n" + Clean(Question) + "\n" + Clean(Window) + "\n", new UTF8Encoding(false));
        try { if (File.Exists(file)) File.Delete(file); } catch { }
        File.Move(tmp, file);
    }
}

static class Hook
{
    static string Str(Dictionary<string, object> d, string k)
    {
        object v;
        if (d != null && d.TryGetValue(k, out v) && v != null) return v.ToString();
        return "";
    }

    internal static string ReadStdin(int ms)
    {
        string result = "";
        Thread t = new Thread(delegate ()
        {
            try
            {
                using (Stream s = Console.OpenStandardInput())
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                    result = r.ReadToEnd();
            }
            catch { }
        });
        t.IsBackground = true;
        t.Start();
        t.Join(ms);
        return result ?? "";
    }

    static string Short(string v, int max)
    {
        v = (v ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        while (v.Contains("  ")) v = v.Replace("  ", " ");
        return v.Length > max ? v.Substring(0, max - 1) + "…" : v;
    }

    /// "Bash: npm test", "Edit: Program.cs" ...
    static string Summarize(string tool, Dictionary<string, object> ti)
    {
        if (string.IsNullOrEmpty(tool)) return "";
        string arg = "";
        if (ti != null)
        {
            foreach (string k in new[] { "command", "file_path", "notebook_path", "url", "pattern", "query", "description", "prompt" })
                if (ti.ContainsKey(k) && ti[k] is string && (string)ti[k] != "") { arg = (string)ti[k]; break; }
            if (arg != "" && (arg.Contains("\\") || arg.Contains("/")) && !arg.Contains(" ") && arg.Length > 2)
            {
                try { string fn = Path.GetFileName(arg.TrimEnd('/', '\\')); if (fn != "") arg = fn; } catch { }
            }
        }
        string name = tool.StartsWith("mcp__") ? tool.Substring(tool.LastIndexOf("__") + 2) : tool;
        return arg == "" ? name : name + ": " + Short(arg, 70);
    }

    /// First AskUserQuestion question with its option labels.
    static string QuestionOf(Dictionary<string, object> ti)
    {
        if (ti == null || !ti.ContainsKey("questions")) return "1|عندي سؤال إلك";
        IEnumerable qs = ti["questions"] as IEnumerable;
        if (qs == null) return "1|عندي سؤال إلك";
        int count = 0;
        string first = null;
        foreach (object o in qs)
        {
            count++;
            if (first != null) continue;
            Dictionary<string, object> q = o as Dictionary<string, object>;
            if (q == null) continue;
            StringBuilder sb = new StringBuilder(Short(Str(q, "question"), 160));
            IEnumerable opts = q.ContainsKey("options") ? q["options"] as IEnumerable : null;
            if (opts != null)
                foreach (object op in opts)
                {
                    Dictionary<string, object> od = op as Dictionary<string, object>;
                    string label = od != null ? Str(od, "label") : Convert.ToString(op);
                    if (label != "") sb.Append('\x1f').Append(Short(label, 40));
                }
            first = sb.ToString();
        }
        return Math.Max(1, count) + "|" + (first ?? "عندي سؤال إلك");
    }

    public static int Run(string[] args)
    {
        try
        {
            string input = ReadStdin(3000);
            if (Environment.GetEnvironmentVariable("CLAWD_DEBUG") == "1")
            {
                Directory.CreateDirectory(Paths.Data);
                File.AppendAllText(Path.Combine(Paths.Data, "hook.log"), DateTime.Now.ToString("s") + " len=" + input.Length + " " + input.Replace("\n", " ") + "\n");
            }
            Dictionary<string, object> d = null;
            try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(input); }
            catch
            {
                // tolerate slightly malformed JSON (e.g. unescaped Windows paths)
                d = new Dictionary<string, object>();
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(input, "\"(\\w+)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
                    if (!d.ContainsKey(m.Groups[1].Value)) d[m.Groups[1].Value] = m.Groups[2].Value.Replace("\\\\", "\\");
            }

            string ev = Str(d, "hook_event_name");
            if (ev == "" && args.Length > 1) ev = args[1];
            StringBuilder sb = new StringBuilder();
            foreach (char c in Str(d, "session_id")) if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            string sid = sb.Length > 0 ? sb.ToString() : "default";

            Directory.CreateDirectory(Paths.Sessions);
            string file = Path.Combine(Paths.Sessions, sid + ".txt");

            if (ev == "SessionEnd")
            {
                try { if (File.Exists(file)) File.Delete(file); } catch { }
                return 0;
            }

            string state = null, detail = "", toolSum = null, question = null;
            string tool = Str(d, "tool_name");
            Dictionary<string, object> ti = null;
            if (d != null && d.ContainsKey("tool_input")) ti = d["tool_input"] as Dictionary<string, object>;
            switch (ev)
            {
                case "UserPromptSubmit":
                    state = "working"; question = ""; toolSum = ""; break;
                case "PreToolUse":
                    if (tool == "AskUserQuestion" || tool == "ExitPlanMode")
                    {
                        state = "waiting"; detail = "question";
                        question = tool == "AskUserQuestion" ? QuestionOf(ti) : "1|خطة جاهزة وبدها موافقتك";
                    }
                    else { state = "working"; detail = tool; question = ""; }
                    toolSum = Summarize(tool, ti);
                    break;
                case "PostToolUse":
                    state = "working"; detail = tool; question = ""; break;
                case "Stop":
                    state = "done"; question = ""; break;
                case "Notification":
                    {
                        string nt = Str(d, "notification_type"), msg = Str(d, "message");
                        if (nt == "idle_prompt" || nt == "auth_success") return 0;
                        if (msg.IndexOf("waiting for your input", StringComparison.OrdinalIgnoreCase) >= 0) return 0;
                        state = "waiting"; detail = msg;
                        break;
                    }
                default:
                    return 0;
            }

            Sess prev = File.Exists(file) ? Sess.Load(file) : null;
            long now = DateTime.UtcNow.Ticks;
            Sess s = new Sess();
            s.State = state;
            s.Ticks = now;
            s.Cwd = Str(d, "cwd");
            if (s.Cwd == "" && prev != null) s.Cwd = prev.Cwd;
            s.Detail = detail;
            s.Transcript = Str(d, "transcript_path");
            if (s.Transcript == "" && prev != null) s.Transcript = prev.Transcript;
            s.Tool = toolSum ?? (prev != null ? prev.Tool : "");
            s.Question = question ?? (prev != null ? prev.Question : "");
            s.Window = prev != null ? prev.Window : "";
            if (s.Window == "" || ev == "UserPromptSubmit") s.Window = WinFinder.HostWindow();
            bool continuing = prev != null && (prev.State == "working" || prev.State == "waiting");
            if (state == "working" && ev == "UserPromptSubmit") continuing = false;
            s.Since = continuing ? prev.Since : now;
            s.Save(file);
        }
        catch { }
        return 0;
    }
}

// ---------------------------------------------------------------- hook installer

static class HookInstaller
{
    static readonly string[] Events = { "UserPromptSubmit", "PreToolUse", "PostToolUse", "Notification", "Stop", "SessionEnd" };

    static Dictionary<string, object> LoadSettings(out string raw)
    {
        raw = File.Exists(Paths.ClaudeSettings) ? File.ReadAllText(Paths.ClaudeSettings, Encoding.UTF8) : "";
        if (raw.Trim() == "") return new Dictionary<string, object>();
        return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(raw);
    }

    static bool IsOurs(object group)
    {
        Dictionary<string, object> g = group as Dictionary<string, object>;
        if (g == null || !g.ContainsKey("hooks")) return false;
        IEnumerable hs = g["hooks"] as IEnumerable;
        if (hs == null) return false;
        foreach (object h in hs)
        {
            Dictionary<string, object> hd = h as Dictionary<string, object>;
            if (hd != null && hd.ContainsKey("command") && Convert.ToString(hd["command"]).IndexOf("ClawdPet.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    static void Strip(Dictionary<string, object> hooks)
    {
        List<string> keys = new List<string>(hooks.Keys);
        foreach (string k in keys)
        {
            IEnumerable arr = hooks[k] as IEnumerable;
            if (arr == null || hooks[k] is string || hooks[k] is IDictionary) continue;
            ArrayList keep = new ArrayList();
            foreach (object g in arr) if (!IsOurs(g)) keep.Add(g);
            if (keep.Count == 0) hooks.Remove(k); else hooks[k] = keep;
        }
    }

    static void Save(Dictionary<string, object> settings, string raw)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Paths.ClaudeSettings));
        if (raw != "") File.WriteAllText(Paths.ClaudeSettings + ".bak-clawdpet", raw, new UTF8Encoding(false));
        StringBuilder sb = new StringBuilder();
        Json.Write(sb, settings, 0);
        sb.Append('\n');
        File.WriteAllText(Paths.ClaudeSettings, sb.ToString(), new UTF8Encoding(false));
    }

    static bool OursStatusLine(Dictionary<string, object> settings)
    {
        Dictionary<string, object> sl = settings.ContainsKey("statusLine") ? settings["statusLine"] as Dictionary<string, object> : null;
        return sl != null && sl.ContainsKey("command") &&
               Convert.ToString(sl["command"]).IndexOf("ClawdPet.exe", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static bool StatusLineInstalled()
    {
        try { string raw; return OursStatusLine(LoadSettings(out raw)); } catch { return false; }
    }

    public static bool Install(string exePath)
    {
        try
        {
            string raw;
            Dictionary<string, object> settings = LoadSettings(out raw);
            Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
            if (hooks == null) { hooks = new Dictionary<string, object>(); settings["hooks"] = hooks; }
            Strip(hooks);

            string command = "\"" + exePath.Replace('\\', '/') + "\" hook";
            foreach (string ev in Events)
            {
                Dictionary<string, object> h = new Dictionary<string, object>();
                h["type"] = "command";
                h["command"] = command;
                h["timeout"] = 10;
                Dictionary<string, object> group = new Dictionary<string, object>();
                if (ev == "PreToolUse" || ev == "PostToolUse") group["matcher"] = "*";
                group["hooks"] = new ArrayList { h };
                ArrayList arr = hooks.ContainsKey(ev) ? hooks[ev] as ArrayList : null;
                if (arr == null) { arr = new ArrayList(); hooks[ev] = arr; }
                arr.Add(group);
            }
            // status line: Claude Code hands it the plan limits; never replace someone else's status line
            if (!settings.ContainsKey("statusLine") || OursStatusLine(settings))
            {
                Dictionary<string, object> sl = new Dictionary<string, object>();
                sl["type"] = "command";
                sl["command"] = "\"" + exePath.Replace('\\', '/') + "\" statusline";
                sl["padding"] = 0;
                settings["statusLine"] = sl;
            }
            Save(settings, raw);
            return true;
        }
        catch (Exception ex) { MessageBox.Show("ClawdPet: could not update settings.json\n" + ex.Message); return false; }
    }

    public static bool Remove()
    {
        try
        {
            string raw;
            Dictionary<string, object> settings = LoadSettings(out raw);
            Dictionary<string, object> hooks = settings.ContainsKey("hooks") ? settings["hooks"] as Dictionary<string, object> : null;
            if (OursStatusLine(settings)) settings.Remove("statusLine");
            if (hooks != null)
            {
                Strip(hooks);
                if (hooks.Count == 0) settings.Remove("hooks");
            }
            Save(settings, raw);
            return true;
        }
        catch (Exception ex) { MessageBox.Show("ClawdPet: could not update settings.json\n" + ex.Message); return false; }
    }
}

static class Json
{
    static void Indent(StringBuilder sb, int n) { sb.Append(' ', n * 2); }

    static void Str(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    public static void Write(StringBuilder sb, object o, int depth)
    {
        if (o == null) { sb.Append("null"); return; }
        if (o is string) { Str(sb, (string)o); return; }
        if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
        if (o is int || o is long || o is decimal || o is double || o is float)
        { sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)); return; }
        IDictionary dict = o as IDictionary;
        if (dict != null)
        {
            if (dict.Count == 0) { sb.Append("{}"); return; }
            sb.Append("{\n");
            int i = 0;
            foreach (DictionaryEntry e in dict)
            {
                Indent(sb, depth + 1); Str(sb, e.Key.ToString()); sb.Append(": ");
                Write(sb, e.Value, depth + 1);
                if (++i < dict.Count) sb.Append(',');
                sb.Append('\n');
            }
            Indent(sb, depth); sb.Append('}');
            return;
        }
        IEnumerable list = o as IEnumerable;
        if (list != null)
        {
            List<object> items = new List<object>();
            foreach (object x in list) items.Add(x);
            if (items.Count == 0) { sb.Append("[]"); return; }
            sb.Append("[\n");
            for (int i = 0; i < items.Count; i++)
            {
                Indent(sb, depth + 1); Write(sb, items[i], depth + 1);
                if (i < items.Count - 1) sb.Append(',');
                sb.Append('\n');
            }
            Indent(sb, depth); sb.Append(']');
            return;
        }
        Str(sb, o.ToString());
    }
}


/// Finds the window that hosts this Claude Code session by walking up the process tree
/// (hook -> shell -> claude -> terminal / editor / Claude desktop).
static class WinFinder
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 pe);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 pe);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public static string HostWindow()
    {
        try
        {
            Dictionary<int, int> parent = new Dictionary<int, int>();
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            try
            {
                PROCESSENTRY32 pe = new PROCESSENTRY32();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32FirstW(snap, ref pe))
                    do { parent[(int)pe.th32ProcessID] = (int)pe.th32ParentProcessID; } while (Process32NextW(snap, ref pe));
            }
            finally { CloseHandle(snap); }

            int pid = Process.GetCurrentProcess().Id;
            for (int depth = 0; depth < 20; depth++)
            {
                int pp;
                if (!parent.TryGetValue(pid, out pp) || pp == 0 || pp == pid) break;
                pid = pp;
                try
                {
                    Process p = Process.GetProcessById(pid);
                    if (p.MainWindowHandle != IntPtr.Zero)
                        return p.MainWindowHandle.ToInt64() + "|" + p.ProcessName;
                }
                catch { }
            }
        }
        catch { }
        return "";
    }
}
