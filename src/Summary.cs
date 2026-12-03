// "What did Claude do?": a short summary of the last turn of a session, read from its transcript
// (files changed, commands run, tools, tokens, how long it took).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

class TurnSummary
{
    public string Project = "", Error = "";
    public readonly List<string> Files = new List<string>();
    public readonly List<string> Commands = new List<string>();
    public int Tools, Edits, Agents, CommandCount;
    public long InTokens, OutTokens;
    public TimeSpan Took;

    static object Get(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
    static string Str(Dictionary<string, object> d, string k) { object v = Get(d, k); return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }
    static long Num(Dictionary<string, object> d, string k) { object v = Get(d, k); try { return v == null ? 0 : Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return 0; } }

    /// A line that starts a turn: the user's own prompt (not a tool result or an injected meta message).
    static bool IsPrompt(Dictionary<string, object> e)
    {
        if (Str(e, "type") != "user") return false;
        if (Get(e, "isMeta") is bool && (bool)Get(e, "isMeta")) return false;
        Dictionary<string, object> msg = Get(e, "message") as Dictionary<string, object>;
        object content = Get(msg, "content");
        if (content is string) return IsPromptText((string)content);
        IEnumerable items = content as IEnumerable;
        if (items == null) return false;
        bool any = false;
        foreach (object it in items)
        {
            Dictionary<string, object> c = it as Dictionary<string, object>;
            if (c == null) continue;
            if (Str(c, "type") == "tool_result") return false;
            if (Str(c, "type") == "text" && !IsPromptText(Str(c, "text"))) return false;
            any = true;
        }
        return any;
    }

    // "<command-name>…" and "[Request interrupted by user]" are written by Claude Code, not typed
    static bool IsPromptText(string s)
    {
        s = (s ?? "").TrimStart();
        return s != "" && !s.StartsWith("<") && !s.StartsWith("[Request interrupted");
    }

    static string ShortCmd(string cmd)
    {
        cmd = (cmd ?? "").Replace("\r", " ").Trim();
        int nl = cmd.IndexOf('\n');
        if (nl >= 0) cmd = cmd.Substring(0, nl).Trim() + " …";
        return cmd.Length > 90 ? cmd.Substring(0, 89) + "…" : cmd;
    }

    public static TurnSummary Read(string transcript, string project)
    {
        TurnSummary t = new TurnSummary();
        t.Project = project;
        try
        {
            if (string.IsNullOrEmpty(transcript) || !File.Exists(transcript)) { t.Error = "ما لقيت سجل الجلسة"; return t; }
            List<string> lines = new List<string>();
            using (FileStream fs = new FileStream(transcript, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader r = new StreamReader(fs, Encoding.UTF8))
            {
                string l;
                while ((l = r.ReadLine()) != null) lines.Add(l);
            }
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };

            // the last prompt of the user starts the turn
            int start = -1;
            DateTime from = DateTime.MinValue;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (lines[i].IndexOf("\"type\":\"user\"", StringComparison.Ordinal) < 0) continue;
                Dictionary<string, object> e;
                try { e = js.Deserialize<Dictionary<string, object>>(lines[i]); } catch { continue; }
                if (!IsPrompt(e)) continue;
                start = i;
                DateTime.TryParse(Str(e, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out from);
                break;
            }
            if (start < 0) { t.Error = "ما لقيت آخر طلب بالسجل"; return t; }

            HashSet<string> seenMsg = new HashSet<string>();
            HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            DateTime to = from;
            for (int i = start + 1; i < lines.Count; i++)
            {
                Dictionary<string, object> e;
                try { e = js.Deserialize<Dictionary<string, object>>(lines[i]); } catch { continue; }
                DateTime ts;
                if (DateTime.TryParse(Str(e, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out ts) && ts > to) to = ts;
                if (Str(e, "type") != "assistant") continue;
                Dictionary<string, object> msg = Get(e, "message") as Dictionary<string, object>;
                if (msg == null) continue;
                // one API message is written as several lines that repeat its usage: count it once
                string mid = Str(msg, "id");
                Dictionary<string, object> u = Get(msg, "usage") as Dictionary<string, object>;
                if (u != null && (mid == "" || seenMsg.Add(mid)))
                {
                    t.InTokens += Num(u, "input_tokens") + Num(u, "cache_creation_input_tokens") + Num(u, "cache_read_input_tokens");
                    t.OutTokens += Num(u, "output_tokens");
                }
                IEnumerable content = Get(msg, "content") as IEnumerable;
                if (content == null || Get(msg, "content") is string) continue;
                foreach (object it in content)
                {
                    Dictionary<string, object> c = it as Dictionary<string, object>;
                    if (c == null || Str(c, "type") != "tool_use") continue;
                    t.Tools++;
                    string name = Str(c, "name");
                    Dictionary<string, object> input = Get(c, "input") as Dictionary<string, object>;
                    if (name == "Edit" || name == "Write" || name == "MultiEdit" || name == "NotebookEdit")
                    {
                        t.Edits++;
                        string fp = Str(input, "file_path");
                        if (fp == "") fp = Str(input, "notebook_path");
                        if (fp != "" && files.Add(fp)) t.Files.Add(Path.GetFileName(fp));
                    }
                    else if (name == "Bash" || name == "PowerShell")
                    {
                        t.CommandCount++;
                        string cmd = ShortCmd(Str(input, "command"));
                        if (cmd != "" && t.Commands.Count < 50 && !t.Commands.Contains(cmd)) t.Commands.Add(cmd);
                    }
                    else if (name == "Agent" || name == "Task") t.Agents++;
                }
            }
            if (from != DateTime.MinValue && to > from) t.Took = to - from;
        }
        catch (Exception ex) { t.Error = "ما قدرت اقرا السجل: " + ex.Message; }
        return t;
    }
}
