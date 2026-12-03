// Update check against the project's GitHub releases, and a one-click update.
//
// The pet asks GitHub for the latest release now and then. When its tag (vX.Y.Z) is newer than this build it
// says so; "update" downloads ClawdPet-Setup.exe from that release, checks it against the release's
// SHA256SUMS.txt, then starts it as "apply-update": it waits for this pet to exit, copies itself over the
// installed exe, refreshes the Claude Code hooks and starts the new pet.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Updater
{
    public class Release { public string Tag = "", SetupUrl = "", SumsUrl = "", Notes = ""; public Version Ver; }

    static WebClient Client()
    {
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2
        WebClient w = new WebClient();
        w.Headers[HttpRequestHeader.UserAgent] = "ClawdPet/" + Program.Version;
        w.Encoding = Encoding.UTF8;
        return w;
    }

    public static Version Parse(string tag)
    {
        tag = (tag ?? "").Trim().TrimStart('v', 'V');
        int dash = tag.IndexOfAny(new[] { '-', '+' });
        if (dash >= 0) tag = tag.Substring(0, dash);
        Version v;
        return Version.TryParse(tag, out v) ? v : null;
    }

    /// The latest release if it is newer than this build, else null. Throws on network errors.
    public static Release Check(string repo)
    {
        string json;
        using (WebClient w = Client())
        {
            w.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            json = w.DownloadString("https://api.github.com/repos/" + repo + "/releases/latest");
        }
        Dictionary<string, object> d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
        Release r = new Release();
        r.Tag = Convert.ToString(d.ContainsKey("tag_name") ? d["tag_name"] : "");
        r.Ver = Parse(r.Tag);
        string body = Convert.ToString(d.ContainsKey("body") ? d["body"] : "") ?? "";
        r.Notes = body.Split('\n')[0].Trim();
        IEnumerable assets = d.ContainsKey("assets") ? d["assets"] as IEnumerable : null;
        if (assets != null)
            foreach (object o in assets)
            {
                Dictionary<string, object> a = o as Dictionary<string, object>;
                if (a == null) continue;
                string name = Convert.ToString(a["name"]), url = Convert.ToString(a["browser_download_url"]);
                if (name.Equals("ClawdPet-Setup.exe", StringComparison.OrdinalIgnoreCase)) r.SetupUrl = url;
                if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) r.SumsUrl = url;
            }
        Version mine = Parse(Program.Version);
        if (r.Ver == null || mine == null || r.Ver <= mine || r.SetupUrl == "") return null;
        return r;
    }

    /// Downloads and verifies the new build, starts it in apply-update mode. Returns an error message or null.
    public static string Download(Release r)
    {
        try
        {
            if (r.SumsUrl == "") return "الإصدار ما فيه SHA256SUMS.txt، فما بقدر اتأكد من الملف";
            string dir = Path.Combine(Paths.Data, "update");
            Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, "ClawdPet-update.exe");
            string sums;
            using (WebClient w = Client())
            {
                sums = w.DownloadString(r.SumsUrl);
                w.DownloadFile(r.SetupUrl, exe);
            }
            string want = null;
            foreach (string line in sums.Split('\n'))
                if (line.Trim().EndsWith("ClawdPet-Setup.exe", StringComparison.OrdinalIgnoreCase)) want = line.Trim().Split(' ')[0].ToLowerInvariant();
            string got;
            using (SHA256 sha = SHA256.Create()) using (FileStream fs = File.OpenRead(exe))
                got = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            if (want == null || want != got) { try { File.Delete(exe); } catch { } return "الملف اللي نزل ما طابق الـ SHA-256 تبعه، ما حدّثت"; }

            ProcessStartInfo si = new ProcessStartInfo(exe, "apply-update " + Process.GetCurrentProcess().Id + " \"" + Application.ExecutablePath + "\"");
            si.UseShellExecute = false;
            Process.Start(si);
            return null;
        }
        catch (Exception ex) { return "ما زبط التحديث: " + ex.Message; }
    }

    /// Runs from the downloaded exe: replace the installed one and start it.
    public static int Apply(string[] args)
    {
        int pid; string dest = args.Length > 2 ? args[2] : Path.Combine(Paths.Data, "ClawdPet.exe");
        if (args.Length > 1 && int.TryParse(args[1], out pid))
            try { Process.GetProcessById(pid).WaitForExit(15000); } catch { }
        Exception last = null;
        for (int i = 0; i < 60; i++)   // hooks may be running the old exe for a moment
        {
            try { File.Copy(Application.ExecutablePath, dest, true); last = null; break; }
            catch (Exception ex) { last = ex; Thread.Sleep(250); }
        }
        if (last != null)
        {
            MessageBox.Show("ما قدرت حدّث Clawd:\n" + last.Message, "Clawd", MessageBoxButtons.OK, MessageBoxIcon.Error);
            try { Process.Start(dest); } catch { }
            return 1;
        }
        // a new version may listen to more hook events
        try
        {
            if (File.Exists(Paths.ClaudeSettings) && File.ReadAllText(Paths.ClaudeSettings).IndexOf("ClawdPet.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                HookInstaller.Install(dest);
        }
        catch { }
        ProcessStartInfo si = new ProcessStartInfo(dest, "updated");
        si.UseShellExecute = false;
        Process.Start(si);
        return 0;
    }
}
