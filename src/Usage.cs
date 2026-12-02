// Token usage and models, read in the background from Claude Code transcripts
// (~/.claude/projects/**/*.jsonl). Each assistant reply carries its model and usage.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

class UsageTotals
{
    public long In, Out, CacheW, CacheR;
    public int Replies;
    public long Total { get { return In + Out + CacheW + CacheR; } }
    public long Fresh { get { return In + Out + CacheW; } }

    public void Add(UsageEntry e)
    {
        In += e.In; Out += e.Out; CacheW += e.CacheW; CacheR += e.CacheR; Replies++;
    }
}

class UsageEntry
{
    public string Model;
    public long In, Out, CacheW, CacheR;
    public DateTime Day;
}

class SessionUsage
{
    public string Model = "";
    public long Context;
    public UsageTotals Total = new UsageTotals();
}

class UsageSnapshot
{
    public bool Ready;
    public UsageTotals Today = new UsageTotals();
    public Dictionary<string, UsageTotals> ModelsToday = new Dictionary<string, UsageTotals>();
    public long[] Days = new long[7];                 // index 6 = today
    public Dictionary<string, SessionUsage> Sessions = new Dictionary<string, SessionUsage>();

    public SessionUsage For(string session)
    {
        SessionUsage s;
        return session != null && Sessions.TryGetValue(session, out s) ? s : null;
    }
}

static class Usage
{
    class FileUsage
    {
        public long Offset;
        public string Session;
        public bool Sub;
        public readonly Dictionary<string, UsageEntry> Msgs = new Dictionary<string, UsageEntry>();
        public string LastModel = "";
        public long Context;
    }

    static readonly Dictionary<string, FileUsage> files = new Dictionary<string, FileUsage>();
    static volatile UsageSnapshot snap = new UsageSnapshot();
    static Thread thread;

    public static UsageSnapshot Snap { get { return snap; } }

    static string Root { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects"); } }

    public static void Start()
    {
        if (thread != null) return;
        thread = new Thread(() =>
        {
            while (true)
            {
                try { Scan(); } catch { }
                Thread.Sleep(4000);
            }
        });
        thread.IsBackground = true;
        thread.Priority = ThreadPriority.BelowNormal;
        thread.Start();
    }

    static void Scan()
    {
        if (!Directory.Exists(Root)) { snap = new UsageSnapshot { Ready = true }; return; }
        DateTime cutoff = DateTime.Now.Date.AddDays(-7);
        foreach (string f in Directory.EnumerateFiles(Root, "*.jsonl", SearchOption.AllDirectories))
        {
            FileInfo fi;
            try { fi = new FileInfo(f); if (fi.LastWriteTime < cutoff) continue; } catch { continue; }
            FileUsage fu;
            if (!files.TryGetValue(f, out fu))
            {
                fu = new FileUsage();
                string dir = Path.GetFileName(Path.GetDirectoryName(f));
                if (dir == "subagents") { fu.Sub = true; fu.Session = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(f))); }
                else fu.Session = Path.GetFileNameWithoutExtension(f);
                files[f] = fu;
            }
            if (fi.Length < fu.Offset) { fu.Offset = 0; fu.Msgs.Clear(); }
            if (fi.Length > fu.Offset) ReadNew(f, fu);
        }
        Build();
    }

    static void ReadNew(string path, FileUsage fu)
    {
        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            fs.Seek(fu.Offset, SeekOrigin.Begin);
            const int Chunk = 4 << 20;
            byte[] buf = new byte[Chunk];
            List<byte> pending = new List<byte>();
            int n;
            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
            {
                int start = 0;
                for (int i = 0; i < n; i++)
                {
                    if (buf[i] != (byte)'\n') continue;
                    byte[] lineBytes;
                    if (pending.Count > 0)
                    {
                        for (int k = start; k < i; k++) pending.Add(buf[k]);
                        lineBytes = pending.ToArray();
                        pending.Clear();
                    }
                    else
                    {
                        lineBytes = new byte[i - start];
                        Array.Copy(buf, start, lineBytes, 0, lineBytes.Length);
                    }
                    fu.Offset += lineBytes.Length + 1;
                    Parse(lineBytes, fu);
                    start = i + 1;
                }
                for (int k = start; k < n; k++) pending.Add(buf[k]);
            }
            // an unfinished last line stays unread until it is complete
        }
    }

    static readonly byte[] AssistantMark = Encoding.ASCII.GetBytes("\"type\":\"assistant\"");
    static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 1000 };

    static bool Has(byte[] hay, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= hay.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && hay[i + j] == needle[j]) j++;
            if (j == needle.Length) return true;
        }
        return false;
    }

    static string S(Dictionary<string, object> d, string k)
    {
        object v;
        return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
    }

    static long N(Dictionary<string, object> d, string k)
    {
        object v;
        if (d == null || !d.TryGetValue(k, out v) || v == null) return 0;
        try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return 0; }
    }

    static void Parse(byte[] line, FileUsage fu)
    {
        if (line.Length < 40 || !Has(line, AssistantMark)) return;
        Dictionary<string, object> d;
        try { d = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(line)); } catch { return; }
        if (S(d, "type") != "assistant") return;
        Dictionary<string, object> msg = d.ContainsKey("message") ? d["message"] as Dictionary<string, object> : null;
        if (msg == null) return;
        Dictionary<string, object> u = msg.ContainsKey("usage") ? msg["usage"] as Dictionary<string, object> : null;
        string model = S(msg, "model");
        if (u == null || model == "" || model.StartsWith("<")) return;
        string id = S(msg, "id");
        if (id == "") id = S(d, "requestId");
        if (id == "") id = S(d, "uuid");

        UsageEntry e = new UsageEntry();
        e.Model = model;
        e.In = N(u, "input_tokens");
        e.Out = N(u, "output_tokens");
        e.CacheW = N(u, "cache_creation_input_tokens");
        e.CacheR = N(u, "cache_read_input_tokens");
        DateTime ts;
        e.Day = DateTime.TryParse(S(d, "timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out ts)
            ? ts.ToLocalTime().Date : DateTime.Now.Date;
        fu.Msgs[id] = e;   // a reply can span several lines; the latest one wins
        if (!fu.Sub)
        {
            fu.LastModel = model;
            fu.Context = e.In + e.CacheR + e.CacheW;
        }
    }

    static void Build()
    {
        UsageSnapshot s = new UsageSnapshot { Ready = true };
        DateTime today = DateTime.Now.Date;
        foreach (FileUsage fu in files.Values)
        {
            SessionUsage su;
            if (!s.Sessions.TryGetValue(fu.Session, out su)) { su = new SessionUsage(); s.Sessions[fu.Session] = su; }
            if (!fu.Sub && fu.LastModel != "") { su.Model = fu.LastModel; su.Context = fu.Context; }
            foreach (UsageEntry e in fu.Msgs.Values)
            {
                su.Total.Add(e);
                int ago = (int)(today - e.Day).TotalDays;
                if (ago >= 0 && ago < 7) s.Days[6 - ago] += e.In + e.Out + e.CacheW + e.CacheR;
                if (ago != 0) continue;
                s.Today.Add(e);
                UsageTotals mt;
                if (!s.ModelsToday.TryGetValue(e.Model, out mt)) { mt = new UsageTotals(); s.ModelsToday[e.Model] = mt; }
                mt.Add(e);
            }
        }
        snap = s;
    }

    // ------------------------------------------------------------ formatting

    public static string Pretty(string model)
    {
        if (string.IsNullOrEmpty(model)) return "";
        Match m = Regex.Match(model, @"^claude-([a-z]+)-(\d+)(?:-(\d{1,2}))?(?:-\d{8})?$");
        if (m.Success)
        {
            string fam = char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value.Substring(1);
            return fam + " " + m.Groups[2].Value + (m.Groups[3].Success ? "." + m.Groups[3].Value : "");
        }
        m = Regex.Match(model, @"^claude-(\d+)(?:-(\d))?-([a-z]+)");
        if (m.Success)
        {
            string fam = char.ToUpperInvariant(m.Groups[3].Value[0]) + m.Groups[3].Value.Substring(1);
            return fam + " " + m.Groups[1].Value + (m.Groups[2].Success ? "." + m.Groups[2].Value : "");
        }
        return model.StartsWith("claude-") ? model.Substring(7) : model;
    }

    public static string Tokens(long n)
    {
        if (n >= 1000000000) return (n / 1e9).ToString("0.0#", CultureInfo.InvariantCulture) + "B";
        if (n >= 1000000) return (n / 1e6).ToString(n >= 10000000 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + "M";
        if (n >= 1000) return (n / 1e3).ToString(n >= 100000 ? "0" : "0.#", CultureInfo.InvariantCulture) + "k";
        return n.ToString(CultureInfo.InvariantCulture);
    }

    public static System.Drawing.Color ModelColor(string model)
    {
        string m = (model ?? "").ToLowerInvariant();
        if (m.Contains("opus")) return System.Drawing.Color.FromArgb(217, 119, 87);
        if (m.Contains("sonnet")) return System.Drawing.Color.FromArgb(96, 160, 232);
        if (m.Contains("haiku")) return System.Drawing.Color.FromArgb(98, 192, 112);
        if (m.Contains("fable")) return System.Drawing.Color.FromArgb(160, 120, 220);
        return System.Drawing.Color.FromArgb(160, 151, 142);
    }
}

/// Plan rate limits written by "ClawdPet.exe statusline" (Claude Code passes them to status line commands).
static class Limits
{
    public static string File_ { get { return Path.Combine(Paths.Data, "limits.txt"); } }

    public class Info
    {
        public double FivePct = -1, WeekPct = -1;
        public DateTime FiveReset, WeekReset, Updated;
        public bool Any { get { return FivePct >= 0 || WeekPct >= 0; } }
    }

    static Info cached = new Info();
    static DateTime cachedStamp;

    public static Info Get()
    {
        try
        {
            if (!File.Exists(File_)) { cached = new Info(); cachedStamp = DateTime.MinValue; return cached; }
            DateTime w = File.GetLastWriteTimeUtc(File_);
            if (w == cachedStamp) return cached;
            Info i = new Info();
            foreach (string line in File.ReadAllLines(File_))
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                double d; long l;
                double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
                long.TryParse(v, out l);
                switch (k)
                {
                    case "five": i.FivePct = d; break;
                    case "week": i.WeekPct = d; break;
                    case "fivereset": i.FiveReset = new DateTime(l, DateTimeKind.Utc).ToLocalTime(); break;
                    case "weekreset": i.WeekReset = new DateTime(l, DateTimeKind.Utc).ToLocalTime(); break;
                    case "updated": i.Updated = new DateTime(l, DateTimeKind.Utc).ToLocalTime(); break;
                }
            }
            // a window whose reset time passed starts again from zero
            if (i.FivePct >= 0 && i.FiveReset != DateTime.MinValue && i.FiveReset < DateTime.Now) i.FivePct = 0;
            if (i.WeekPct >= 0 && i.WeekReset != DateTime.MinValue && i.WeekReset < DateTime.Now) i.WeekPct = 0;
            cached = i; cachedStamp = w;
        }
        catch { }
        return cached;
    }

    static readonly string[] Days = { "الأحد", "الاثنين", "التلاتا", "الأربعا", "الخميس", "الجمعة", "السبت" };

    public static string ResetText(DateTime t)
    {
        if (t == DateTime.MinValue) return "";
        string time = t.ToString("h:mm", CultureInfo.InvariantCulture) + (t.Hour < 12 ? " ص" : " م");
        if (t.Date == DateTime.Now.Date) return "يتجدد " + time;
        if (t.Date == DateTime.Now.Date.AddDays(1)) return "يتجدد بكرا " + time;
        return "يتجدد " + Days[(int)t.DayOfWeek] + " " + time;
    }

    static object Get(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }

    static long ParseReset(object v)
    {
        if (v == null) return 0;
        try
        {
            if (v is string)
            {
                DateTime t;
                if (DateTime.TryParse((string)v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return t.Ticks;
                double sx;
                if (!double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out sx)) return 0;
                v = sx;
            }
            double n = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            if (n > 1e12) n /= 1000.0;                     // milliseconds
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(n).Ticks;
        }
        catch { return 0; }
    }

    /// Status line entry point: store the limits and print a short status line.
    public static int RunStatusLine(string input)
    {
        string model = "", five = "", week = "";
        try
        {
            Dictionary<string, object> d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(input);
            Dictionary<string, object> m = Get(d, "model") as Dictionary<string, object>;
            if (m != null) model = Convert.ToString(Get(m, "display_name") ?? Get(m, "id") ?? "");
            Dictionary<string, object> rl = Get(d, "rate_limits") as Dictionary<string, object>;
            if (rl != null)
            {
                Info cur = Get();
                StringBuilder sb = new StringBuilder();
                Dictionary<string, object> f = Get(rl, "five_hour") as Dictionary<string, object>;
                Dictionary<string, object> wk = Get(rl, "seven_day") as Dictionary<string, object>;
                double fp = f != null && Get(f, "used_percentage") != null ? Convert.ToDouble(Get(f, "used_percentage"), CultureInfo.InvariantCulture) : -1;
                double wp = wk != null && Get(wk, "used_percentage") != null ? Convert.ToDouble(Get(wk, "used_percentage"), CultureInfo.InvariantCulture) : -1;
                long fr = f != null ? ParseReset(Get(f, "resets_at")) : 0, wr = wk != null ? ParseReset(Get(wk, "resets_at")) : 0;
                if (fp < 0 && cur.FivePct >= 0) { fp = cur.FivePct; fr = cur.FiveReset.ToUniversalTime().Ticks; }
                if (wp < 0 && cur.WeekPct >= 0) { wp = cur.WeekPct; wr = cur.WeekReset.ToUniversalTime().Ticks; }
                sb.Append("five=").Append(fp.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("fivereset=").Append(fr).Append('\n');
                sb.Append("week=").Append(wp.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("weekreset=").Append(wr).Append('\n');
                sb.Append("updated=").Append(DateTime.UtcNow.Ticks).Append('\n');
                Directory.CreateDirectory(Paths.Data);
                File.WriteAllText(File_, sb.ToString());
                if (fp >= 0) five = "5h " + Math.Round(fp) + "%";
                if (wp >= 0) week = "7d " + Math.Round(wp) + "%";
            }
        }
        catch { }
        List<string> parts = new List<string>();
        if (model != "") parts.Add(model);
        if (five != "") parts.Add(five);
        if (week != "") parts.Add(week);
        string line = "✻ Clawd" + (parts.Count > 0 ? " · " + string.Join(" · ", parts.ToArray()) : "");
        try
        {
            using (Stream o = Console.OpenStandardOutput())
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(line + "\n");
                o.Write(bytes, 0, bytes.Length);
            }
        }
        catch { }
        return 0;
    }
}
