// Answering Claude Code's permission requests from the pet's bubble (opt-in).
//
// Claude Code runs the PermissionRequest hook before it shows its own permission dialog. The hook marks the
// session as waiting with a one-time nonce, then waits a few seconds for an answer file the pet writes when
// "allow" or "deny" is clicked on the bubble. Without an answer (timeout, "answer in terminal", the pet is not
// running, or the session moved on) it prints nothing, and Claude Code goes on with its normal dialog.
//
// AskUserQuestion works the same way through a PreToolUse hook: the pet shows each question with its options,
// and the hook returns permissionDecision "allow" with updatedInput = the original questions plus "answers"
// (question text -> chosen label; multi-select labels joined with ", "). Plan approvals stay in Claude Code.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

static class Approve
{
    public static string Answers { get { return Path.Combine(Paths.Data, "answers"); } }

    static bool PetRunning()
    {
        try { using (Mutex m = Mutex.OpenExisting("Local\\ClawdPet_Single_v1")) return true; }
        catch { return false; }
    }

    /// Hook side. Returns the JSON to print, or "" for no decision.
    public static string Run(Dictionary<string, object> d, string sid, string file, string tool, string summary, long started)
    {
        if (tool == "AskUserQuestion" || tool == "ExitPlanMode") return "";
        Config cfg = Config.Load();
        if (!cfg.ApproveFromPet || !PetRunning()) return "";

        string nonce = Guid.NewGuid().ToString("N");
        bool marked = false;
        Hook.Locked(sid, () =>
        {
            Sess s = File.Exists(file) ? Sess.Load(file) : null;
            if (s != null && s.Ticks > started) return;   // the session already moved on
            if (s == null) { s = new Sess(); s.Since = started; s.Cwd = Hook.Get(d, "cwd"); s.Transcript = Hook.Get(d, "transcript_path"); }
            if (s.State != "working" && s.State != "waiting") s.Since = started;
            s.State = "waiting";
            s.Detail = "permission";
            s.Tool = summary;
            s.Question = "";
            s.Perm = nonce + "|" + summary;
            s.Ticks = started;
            s.Save(file);
            marked = true;
        });
        if (!marked) return "";

        string answer = "";
        string ansFile = Path.Combine(Answers, nonce + ".txt");
        DateTime until = DateTime.UtcNow.AddSeconds(Config.ApproveSeconds[cfg.ApproveWait]);
        while (DateTime.UtcNow < until)
        {
            Thread.Sleep(150);
            try
            {
                if (File.Exists(ansFile)) { answer = File.ReadAllText(ansFile).Trim(); File.Delete(ansFile); break; }
            }
            catch { }
            // answered in the terminal, or the session went on: stop waiting
            Sess cur = File.Exists(file) ? Sess.Load(file) : null;
            if (cur == null || !cur.Perm.StartsWith(nonce)) return "";
        }

        bool decided = answer == "allow" || answer == "deny";
        Hook.Locked(sid, () =>
        {
            Sess s = File.Exists(file) ? Sess.Load(file) : null;
            if (s == null || !s.Perm.StartsWith(nonce)) return;
            s.Perm = "";
            if (decided) { s.State = "working"; s.Detail = tool; s.Ticks = DateTime.UtcNow.Ticks; }
            s.Save(file);
        });
        if (!decided) return "";
        return answer == "allow"
            ? "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"allow\"}}}"
            : "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"deny\",\"message\":\"The user denied this from the Clawd desktop pet.\"}}}";
    }

    // ------------------------------------------------------------ questions

    public class Question
    {
        public string Text = "";
        public bool Multi;
        public List<string> Options = new List<string>();
    }

    static string OneLine(string v) { return (v ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " "); }

    /// The questions of a pending AskUserQuestion, written by the hook for the pet ("<nonce>.q").
    public static List<Question> ReadQuestions(string nonce)
    {
        List<Question> qs = new List<Question>();
        try
        {
            foreach (string line in File.ReadAllLines(Path.Combine(Answers, nonce + ".q"), Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p[0] == "Q" && p.Length >= 3) qs.Add(new Question { Multi = p[1] == "1", Text = p[2] });
                else if (p[0] == "O" && p.Length >= 2 && qs.Count > 0) qs[qs.Count - 1].Options.Add(p[1]);
            }
        }
        catch { }
        return qs;
    }

    /// Answers given so far on the pet, one line per question (labels separated by \x1f).
    public static List<string[]> ReadProgress(string nonce)
    {
        List<string[]> a = new List<string[]>();
        try
        {
            string f = Path.Combine(Answers, nonce + ".a");
            if (File.Exists(f))
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8)) if (line != "") a.Add(line.Split('\x1f'));
        }
        catch { }
        return a;
    }

    public static void AddProgress(string nonce, string[] labels)
    {
        try { File.AppendAllText(Path.Combine(Answers, nonce + ".a"), string.Join("\x1f", labels) + "\n", new UTF8Encoding(false)); }
        catch { }
    }

    /// Hook side of PreToolUse for AskUserQuestion. Returns the JSON to print, or "" to let Claude Code ask.
    public static string Ask(Dictionary<string, object> d, Dictionary<string, object> ti, string sid, string file, long started)
    {
        if (ti == null || !ti.ContainsKey("questions")) return "";
        Config cfg = Config.Load();
        if (!cfg.ApproveFromPet || !PetRunning()) return "";
        System.Collections.IEnumerable raw = ti["questions"] as System.Collections.IEnumerable;
        if (raw == null) return "";

        List<Question> qs = new List<Question>();
        foreach (object o in raw)
        {
            Dictionary<string, object> q = o as Dictionary<string, object>;
            if (q == null) return "";
            Question x = new Question { Text = Hook.Get(q, "question") };
            object ms; x.Multi = q.TryGetValue("multiSelect", out ms) && ms is bool && (bool)ms;
            object opts;
            if (q.TryGetValue("options", out opts) && opts is System.Collections.IEnumerable)
                foreach (object op in (System.Collections.IEnumerable)opts)
                {
                    Dictionary<string, object> od = op as Dictionary<string, object>;
                    string label = od != null ? Hook.Get(od, "label") : Convert.ToString(op);
                    if (label != "") x.Options.Add(label);
                }
            if (x.Text == "" || x.Options.Count == 0) return "";
            qs.Add(x);
        }
        if (qs.Count == 0) return "";

        string nonce = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Answers);
        StringBuilder sb = new StringBuilder();
        foreach (Question q in qs)
        {
            sb.Append("Q\t").Append(q.Multi ? "1" : "0").Append('\t').Append(OneLine(q.Text)).Append('\n');
            foreach (string o in q.Options) sb.Append("O\t").Append(OneLine(o)).Append('\n');
        }
        string qFile = Path.Combine(Answers, nonce + ".q"), aFile = Path.Combine(Answers, nonce + ".a"), ansFile = Path.Combine(Answers, nonce + ".txt");
        File.WriteAllText(qFile, sb.ToString(), new UTF8Encoding(false));

        bool marked = false;
        Hook.Locked(sid, () =>
        {
            Sess s = File.Exists(file) ? Sess.Load(file) : null;
            if (s != null && s.Ticks > started) return;
            if (s == null) { s = new Sess(); s.Since = started; s.Cwd = Hook.Get(d, "cwd"); s.Transcript = Hook.Get(d, "transcript_path"); }
            if (s.State != "working" && s.State != "waiting") s.Since = started;
            s.State = "waiting";
            s.Detail = "question";
            s.Question = qs.Count + "|" + OneLine(qs[0].Text);
            s.Tool = "AskUserQuestion";
            s.Perm = nonce + "|q";
            s.Ticks = started;
            s.Save(file);
            marked = true;
        });
        string answer = "";
        try
        {
            if (!marked) return "";
            // a question deserves more time than a permission
            DateTime until = DateTime.UtcNow.AddSeconds(Config.ApproveSeconds[cfg.ApproveWait] * 2);
            while (DateTime.UtcNow < until)
            {
                Thread.Sleep(150);
                try { if (File.Exists(ansFile)) { answer = File.ReadAllText(ansFile).Trim(); break; } } catch { }
                Sess cur = File.Exists(file) ? Sess.Load(file) : null;
                if (cur == null || !cur.Perm.StartsWith(nonce)) return "";
                // still answering: keep waiting a little after each click
                try { if (File.Exists(aFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(aFile) < TimeSpan.FromSeconds(10) && until - DateTime.UtcNow < TimeSpan.FromSeconds(10)) until = DateTime.UtcNow.AddSeconds(10); } catch { }
            }
            List<string[]> got = ReadProgress(nonce);
            bool done = answer == "answered" && got.Count >= qs.Count;
            Hook.Locked(sid, () =>
            {
                Sess s = File.Exists(file) ? Sess.Load(file) : null;
                if (s == null || !s.Perm.StartsWith(nonce)) return;
                s.Perm = "";
                if (done) { s.State = "working"; s.Detail = "AskUserQuestion"; s.Question = ""; s.Ticks = DateTime.UtcNow.Ticks; }
                s.Save(file);
            });
            if (!done) return "";

            Dictionary<string, object> answers = new Dictionary<string, object>();
            for (int i = 0; i < qs.Count; i++) answers[qs[i].Text] = string.Join(", ", got[i]);
            Dictionary<string, object> updated = new Dictionary<string, object>(ti);
            updated["answers"] = answers;
            Dictionary<string, object> hso = new Dictionary<string, object>();
            hso["hookEventName"] = "PreToolUse";
            hso["permissionDecision"] = "allow";
            hso["updatedInput"] = updated;
            Dictionary<string, object> outer = new Dictionary<string, object>();
            outer["hookSpecificOutput"] = hso;
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(outer);
        }
        finally
        {
            foreach (string f in new[] { qFile, aFile, ansFile }) try { File.Delete(f); } catch { }
        }
    }

    /// Pet side: hand the waiting hook its answer ("allow", "deny" or "terminal").
    public static void Send(string nonce, string answer)
    {
        try
        {
            if (string.IsNullOrEmpty(nonce)) return;
            foreach (char c in nonce) if (!Uri.IsHexDigit(c)) return;
            Directory.CreateDirectory(Answers);
            string f = Path.Combine(Answers, nonce + ".txt");
            File.WriteAllText(f + ".tmp", answer, new UTF8Encoding(false));
            File.Move(f + ".tmp", f);
        }
        catch { }
    }

    public static void Print(string json)
    {
        if (json == "") return;
        try
        {
            byte[] b = new UTF8Encoding(false).GetBytes(json + "\n");
            using (Stream o = Console.OpenStandardOutput()) o.Write(b, 0, b.Length);
        }
        catch { }
    }
}
