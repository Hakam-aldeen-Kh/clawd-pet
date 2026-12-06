// Settings, needs (happiness / energy / fullness) and stats, persisted as key=value lines.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

enum Mode { Auto = 0, Playful = 1, Calm = 2, Sleepy = 3, Focus = 4, Party = 5 }

enum Mood { Normal, Happy, Bored, Sleepy, Hungry, Excited, Busy }

class Config
{
    // general
    public Mode Mode = Mode.Auto;
    public int Size = 1;          // 0..3
    public int Speed = 1;         // 0..2
    public bool Still, EyesFollow = true, Throwable = true, HideFullscreen = true, Hidden, LimitsHud;
    // look
    public int Skin, Accessory;
    public string Name = "Clawd";
    // behaviours that are switched off
    public HashSet<string> Disabled = new HashSet<string>();
    // Claude status
    public int WorkBubble;        // 0 full, 1 compact, 2 spinner only
    public int DoneHold = 1;      // 0 10s, 1 30s, 2 until clicked
    public bool SoundDone = true, SoundWaiting = true, NotifyWin = true, Laptop = true, ShowElapsed = true;
    public int SoundPack, Volume = 1;          // pack: 0 Clawd 8-bit, 1 Windows, 2 silent
    public bool SfxSmall = true, DayNight = true, Summary = true;
    public int SummaryHour = 18;
    public string SummaryDay = "";
    // needs (0..100)
    public double Happy = 75, Energy = 85, Full = 70;
    // stats
    public int TotalDone, DoneToday, Pets, Feeds;
    public string Today = "";
    // progress
    public int Xp, Streak;
    public string StreakDay = "", GreetDay = "", NightDay = "";
    // focus & wellbeing
    public bool BreakReminder = true, NightNudge = true, Greet = true;
    public int BreakEvery = 2, PomoLen = 1, PomoBreak = 0;
    public int PomoPhase;          // 0 off, 1 focus, 2 break
    public long PomoEnd;           // UTC ticks
    // where the pet lives: screen device name and x position across its working area (0..1)
    public string Screen = "";
    public double HomeX = 0.72;
    // plan limit warnings already shown, "5h:<reset>" / "7d:<reset>" so each window warns once
    public string LimitWarned = "";
    public bool LimitWarn = true;
    // answer Claude Code's permission requests from the bubble (opt-in)
    public bool ApproveFromPet;
    public int ApproveWait = 1;
    // which agent backend the settings page is showing (claude / cursor / deepseek / codex)
    public string HookProvider = "claude";
    public static readonly int[] ApproveSeconds = { 15, 30, 60 };
    // all sounds off at once (the sound pack is kept for when they come back)
    public bool Muted;
    // Ctrl+Alt+C / Ctrl+Alt+H
    public bool Hotkeys = true;
    // updates from GitHub releases
    public bool UpdateCheck = true;
    public string UpdateRepo = "Hakam-aldeen-Kh/clawd-pet", UpdateSeen = "";
    // holiday outfits and greetings; the pet's birthday is the day it was first run
    public bool Holidays = true;
    public string Born = "", HolidayDay = "";
    // real weather (opt-in): asks wttr.in, for the city typed in settings or by IP when empty
    public bool Weather;
    public string WeatherCity = "";
    // things it found: "item:count,..."
    public string Collection = "";

    public int Found(int item)
    {
        foreach (string part in (Collection ?? "").Split(','))
        {
            string[] kv = part.Split(':');
            int k, n;
            if (kv.Length == 2 && int.TryParse(kv[0], out k) && k == item && int.TryParse(kv[1], out n)) return n;
        }
        return 0;
    }

    public void AddFound(int item)
    {
        Dictionary<int, int> d = new Dictionary<int, int>();
        foreach (string part in (Collection ?? "").Split(','))
        {
            string[] kv = part.Split(':');
            int k, n;
            if (kv.Length == 2 && int.TryParse(kv[0], out k) && int.TryParse(kv[1], out n)) d[k] = n;
        }
        int c;
        d.TryGetValue(item, out c);
        d[item] = c + 1;
        List<string> parts = new List<string>();
        foreach (KeyValuePair<int, int> kv in d) parts.Add(kv.Key + ":" + kv.Value);
        Collection = string.Join(",", parts.ToArray());
    }

    public static readonly int[] BreakMinutes = { 30, 45, 60, 90 };
    public static readonly int[] PomoMinutes = { 15, 25, 45, 50 };
    public static readonly int[] PomoBreakMinutes = { 5, 10, 15 };

    /// Level from total XP; 'into' = XP inside the current level, 'need' = XP the level needs.
    public int Level(out int into, out int need)
    {
        int xp = Xp, level = 1;
        need = 100;
        while (xp >= need) { xp -= need; level++; need = 100 + (level - 1) * 50; }
        into = xp;
        return level;
    }

    public int Level() { int a, b; return Level(out a, out b); }

    public event Action Changed;

    public void Touch() { if (Changed != null) Changed(); Save(); }

    public bool On(string behaviour) { return !Disabled.Contains(behaviour); }

    public void Set(string behaviour, bool on)
    {
        if (on) Disabled.Remove(behaviour); else Disabled.Add(behaviour);
    }

    public void RollDay()
    {
        string d = DateTime.Now.ToString("yyyy-MM-dd");
        if (Today != d) { Today = d; DoneToday = 0; }
    }

    public static readonly string[] ModeNames = { "تلقائي", "مرح", "هادي", "نعسان", "تركيز", "حفلة" };
    public static readonly string[] ModeHints = {
        "المزاج بيتغيّر لحاله حسب إذا لعبت معه، أكلته، أو تعب.",
        "مبسوط دايماً: بيركض، بيرقص وبيلعب طابات أكتر.",
        "رايق: بيقعد، بيقرا كتاب وبيمشي على مهله.",
        "نص نايم: بينام كتير وبيتثاوب.",
        "ما بيلهيك: بيضل واقف وبيوريك حالة Claude بس.",
        "حفلة! رقص وموسيقى طول الوقت.",
    };

    public static string MoodName(Mood m)
    {
        switch (m)
        {
            case Mood.Happy: return "مبسوط";
            case Mood.Bored: return "زهقان";
            case Mood.Sleepy: return "نعسان";
            case Mood.Hungry: return "جوعان";
            case Mood.Excited: return "متحمّس";
            case Mood.Busy: return "مشغول";
            default: return "رايق";
        }
    }

    static bool B(string v) { return v == "1" || v == "true"; }
    static string B(bool v) { return v ? "1" : "0"; }

    public static Config Load()
    {
        Config c = new Config();
        try
        {
            string file = Paths.Config, bak = Paths.Config + ".bak";
            if ((!File.Exists(file) || new FileInfo(file).Length == 0) && File.Exists(bak)) file = bak;
            if (!File.Exists(file)) return c;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                int i = line.IndexOf('=');
                if (i < 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                int n; double dd;
                int.TryParse(v, out n);
                double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out dd);
                switch (k)
                {
                    case "mode": if (n >= 0 && n <= 5) c.Mode = (Mode)n; break;
                    case "size": c.Size = Math.Max(0, Math.Min(3, n)); break;
                    case "speed": c.Speed = Math.Max(0, Math.Min(2, n)); break;
                    case "still": c.Still = B(v); break;
                    case "eyes": c.EyesFollow = B(v); break;
                    case "throw": c.Throwable = B(v); break;
                    case "fullscreen": c.HideFullscreen = B(v); break;
                    case "hidden": c.Hidden = B(v); break;
                    case "limitshud": c.LimitsHud = B(v); break;
                    case "soundpack": c.SoundPack = Math.Max(0, Math.Min(2, n)); break;
                    case "volume": c.Volume = Math.Max(0, Math.Min(2, n)); break;
                    case "sfxsmall": c.SfxSmall = B(v); break;
                    case "daynight": c.DayNight = B(v); break;
                    case "summary": c.Summary = B(v); break;
                    case "summaryhour": if (n >= 0 && n <= 23) c.SummaryHour = n; break;
                    case "summaryday": c.SummaryDay = v; break;
                    case "skin": c.Skin = Math.Max(0, Math.Min(Skins.All.Length - 1, n)); break;
                    case "accessory": c.Accessory = Math.Max(0, Math.Min(Sprite.AccessoryNames.Length - 1, n)); break;
                    case "name": if (v != "") c.Name = v; break;
                    case "disabled":
                        foreach (string s in v.Split(',')) if (s.Trim() != "") c.Disabled.Add(s.Trim());
                        break;
                    case "workbubble": c.WorkBubble = Math.Max(0, Math.Min(2, n)); break;
                    case "donehold": c.DoneHold = Math.Max(0, Math.Min(2, n)); break;
                    case "sound": c.SoundDone = B(v); break;
                    case "soundwait": c.SoundWaiting = B(v); break;
                    case "notify": c.NotifyWin = B(v); break;
                    case "laptop": c.Laptop = B(v); break;
                    case "elapsed": c.ShowElapsed = B(v); break;
                    case "happy": c.Happy = Clamp(dd); break;
                    case "energy": c.Energy = Clamp(dd); break;
                    case "full": c.Full = Clamp(dd); break;
                    case "total": c.TotalDone = n; break;
                    case "today": c.DoneToday = n; break;
                    case "day": c.Today = v; break;
                    case "pets": c.Pets = n; break;
                    case "feeds": c.Feeds = n; break;
                    case "xp": c.Xp = Math.Max(0, n); break;
                    case "streak": c.Streak = n; break;
                    case "streakday": c.StreakDay = v; break;
                    case "greetday": c.GreetDay = v; break;
                    case "nightday": c.NightDay = v; break;
                    case "breakrem": c.BreakReminder = B(v); break;
                    case "nightnudge": c.NightNudge = B(v); break;
                    case "greet": c.Greet = B(v); break;
                    case "breakevery": c.BreakEvery = Math.Max(0, Math.Min(BreakMinutes.Length - 1, n)); break;
                    case "pomolen": c.PomoLen = Math.Max(0, Math.Min(PomoMinutes.Length - 1, n)); break;
                    case "pomobreak": c.PomoBreak = Math.Max(0, Math.Min(PomoBreakMinutes.Length - 1, n)); break;
                    case "pomophase": c.PomoPhase = Math.Max(0, Math.Min(2, n)); break;
                    case "pomoend": { long l; if (long.TryParse(v, out l)) c.PomoEnd = l; break; }
                    case "screen": c.Screen = v; break;
                    case "homex": if (dd >= 0 && dd <= 1) c.HomeX = dd; break;
                    case "limitwarned": c.LimitWarned = v; break;
                    case "limitwarn": c.LimitWarn = B(v); break;
                    case "approve": c.ApproveFromPet = B(v); break;
                    case "muted": c.Muted = B(v); break;
                    case "hotkeys": c.Hotkeys = B(v); break;
                    case "updatecheck": c.UpdateCheck = B(v); break;
                    case "updaterepo": if (v.Contains("/")) c.UpdateRepo = v.Trim(); break;
                    case "updateseen": c.UpdateSeen = v; break;
                    case "holidays": c.Holidays = B(v); break;
                    case "born": c.Born = v; break;
                    case "holidayday": c.HolidayDay = v; break;
                    case "weather": c.Weather = B(v); break;
                    case "weathercity": c.WeatherCity = v; break;
                    case "collection": c.Collection = v; break;
                    case "approvewait": c.ApproveWait = Math.Max(0, Math.Min(ApproveSeconds.Length - 1, n)); break;
                    case "hookprovider": c.HookProvider = Providers.Id(Providers.Parse(v)); break;
                }
            }
        }
        catch { }
        if (c.Born == "")
        {
            // first seen now, or when its config was first written
            DateTime born = DateTime.Now;
            try { if (File.Exists(Paths.Config)) born = File.GetCreationTime(Paths.Config); } catch { }
            c.Born = born.ToString("yyyy-MM-dd");
        }
        c.RollDay();
        return c;
    }

    public static double Clamp(double v) { return Math.Max(0, Math.Min(100, v)); }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.Data);
            StringBuilder sb = new StringBuilder();
            Action<string, string> w = (k, v) => sb.Append(k).Append('=').Append(v).Append('\n');
            w("mode", ((int)Mode).ToString());
            w("size", Size.ToString());
            w("speed", Speed.ToString());
            w("still", B(Still));
            w("eyes", B(EyesFollow));
            w("throw", B(Throwable));
            w("fullscreen", B(HideFullscreen));
            w("hidden", B(Hidden));
            w("limitshud", B(LimitsHud));
            w("soundpack", SoundPack.ToString());
            w("volume", Volume.ToString());
            w("sfxsmall", B(SfxSmall));
            w("daynight", B(DayNight));
            w("summary", B(Summary));
            w("summaryhour", SummaryHour.ToString());
            w("summaryday", SummaryDay);
            w("skin", Skin.ToString());
            w("accessory", Accessory.ToString());
            w("name", (Name ?? "Clawd").Replace("\n", " "));
            w("disabled", string.Join(",", new List<string>(Disabled).ToArray()));
            w("workbubble", WorkBubble.ToString());
            w("donehold", DoneHold.ToString());
            w("sound", B(SoundDone));
            w("soundwait", B(SoundWaiting));
            w("notify", B(NotifyWin));
            w("laptop", B(Laptop));
            w("elapsed", B(ShowElapsed));
            w("happy", Happy.ToString("0.0", CultureInfo.InvariantCulture));
            w("energy", Energy.ToString("0.0", CultureInfo.InvariantCulture));
            w("full", Full.ToString("0.0", CultureInfo.InvariantCulture));
            w("total", TotalDone.ToString());
            w("today", DoneToday.ToString());
            w("day", Today);
            w("pets", Pets.ToString());
            w("feeds", Feeds.ToString());
            w("xp", Xp.ToString());
            w("streak", Streak.ToString());
            w("streakday", StreakDay);
            w("greetday", GreetDay);
            w("nightday", NightDay);
            w("breakrem", B(BreakReminder));
            w("nightnudge", B(NightNudge));
            w("greet", B(Greet));
            w("breakevery", BreakEvery.ToString());
            w("pomolen", PomoLen.ToString());
            w("pomobreak", PomoBreak.ToString());
            w("pomophase", PomoPhase.ToString());
            w("pomoend", PomoEnd.ToString());
            w("screen", Screen ?? "");
            w("homex", HomeX.ToString("0.000", CultureInfo.InvariantCulture));
            w("limitwarned", LimitWarned ?? "");
            w("limitwarn", B(LimitWarn));
            w("approve", B(ApproveFromPet));
            w("muted", B(Muted));
            w("hotkeys", B(Hotkeys));
            w("updatecheck", B(UpdateCheck));
            w("updaterepo", UpdateRepo ?? "");
            w("updateseen", UpdateSeen ?? "");
            w("approvewait", ApproveWait.ToString());
            w("hookprovider", Providers.Id(Providers.Parse(HookProvider)));
            w("holidays", B(Holidays));
            w("born", Born ?? "");
            w("holidayday", HolidayDay ?? "");
            w("weather", B(Weather));
            w("weathercity", (WeatherCity ?? "").Replace("\n", " "));
            w("collection", Collection ?? "");
            // write a temp file and swap it in, keeping the previous one as config.bak: a crash or a full
            // disk mid-write never loses the pet's level and collection
            string tmp = Paths.Config + ".tmp", bak = Paths.Config + ".bak";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(Paths.Config))
            {
                try { File.Replace(tmp, Paths.Config, bak, true); }
                catch { File.Copy(tmp, Paths.Config, true); File.Delete(tmp); }
            }
            else File.Move(tmp, Paths.Config);
        }
        catch { }
    }
}
