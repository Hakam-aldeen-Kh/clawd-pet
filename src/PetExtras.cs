// Extra features for the pet: levels/XP, streaks, greetings, night & break nudges,
// a pomodoro timer, pixel icons and the hover status card.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Media;
using System.Windows.Forms;

partial class PetForm
{
    int nudgeT, nudgeIcon, workSecs, restSecs, extrasT;
    DateTime warnedFive, warnedWeek;
    string[] nudgeLines;
    Color nudgeColor;

    // ================================================================ icons

    public const int IcoHeart = 1, IcoBolt = 2, IcoCookie = 3, IcoDrop = 4, IcoTomato = 5, IcoStar = 6, IcoMoon = 7, IcoCheck = 8, IcoFlame = 9, IcoSpark = 10, IcoQuestion = 11, IcoKey = 12;

    static readonly Dictionary<int, string[]> IconRows = new Dictionary<int, string[]>
    {
        { IcoHeart,  new[] { ".11.11.", "1311111", "1111111", ".11111.", "..111..", "...1..." } },
        { IcoBolt,   new[] { "...11", "..11.", ".111.", "11111", ".111.", ".11..", "11..." } },
        { IcoCookie, new[] { ".1111.", "112111", "111121", "121111", "111211", ".1111." } },
        { IcoDrop,   new[] { "..1..", ".111.", "13111", "13111", "11111", ".111." } },
        { IcoTomato, new[] { "..22..", ".1221.", "131111", "111111", "111111", ".1111." } },
        { IcoStar,   new[] { "...1...", "..111..", "1111111", ".11111.", ".11.11.", ".1...1." } },
        { IcoMoon,   new[] { "..111", ".11..", "11...", "11...", ".11..", "..111" } },
        { IcoCheck,  new[] { ".....1", "....11", "1..11.", "1111..", ".11..." } },
        { IcoFlame,  new[] { "..1...", ".11...", ".121..", "11211.", "12221.", ".111.." } },
        { IcoSpark,  new[] { "..1..", "1.1.1", ".111.", "1.1.1", "..1.." } },
        { IcoQuestion, new[] { ".111.", "1...1", "...1.", "..1..", ".....", "..1.." } },
        { IcoKey,    new[] { ".11....", "1..1111", "1..1.1.", ".11...." } },
    };

    static Color[] IconColors(int kind)
    {
        switch (kind)
        {
            case IcoHeart: return new[] { Color.FromArgb(232, 72, 100), Color.Empty, Color.FromArgb(255, 210, 220) };
            case IcoBolt: return new[] { Color.FromArgb(238, 178, 36), Color.Empty, Color.Empty };
            case IcoCookie: return new[] { Color.FromArgb(200, 144, 82), Color.FromArgb(92, 56, 30), Color.Empty };
            case IcoDrop: return new[] { Color.FromArgb(78, 148, 230), Color.Empty, Color.FromArgb(220, 238, 255) };
            case IcoTomato: return new[] { Color.FromArgb(226, 70, 60), Color.FromArgb(88, 168, 80), Color.FromArgb(255, 190, 180) };
            case IcoStar: return new[] { Color.FromArgb(245, 194, 56), Color.Empty, Color.Empty };
            case IcoMoon: return new[] { Color.FromArgb(236, 206, 110), Color.Empty, Color.Empty };
            case IcoCheck: return new[] { Color.FromArgb(70, 165, 85), Color.Empty, Color.Empty };
            case IcoSpark: return new[] { Color.FromArgb(217, 119, 87), Color.Empty, Color.Empty };
            case IcoQuestion: return new[] { Color.FromArgb(222, 72, 72), Color.Empty, Color.Empty };
            case IcoKey: return new[] { Color.FromArgb(214, 160, 40), Color.Empty, Color.Empty };
            default: return new[] { Color.FromArgb(240, 118, 40), Color.FromArgb(252, 204, 64), Color.Empty };
        }
    }

    static Size IconSize(int kind, int p)
    {
        string[] r = IconRows[kind];
        return new Size(r[0].Length * p, r.Length * p);
    }

    static void DrawPixIcon(Graphics g, int kind, int x, int y, int p)
    {
        string[] rows = IconRows[kind];
        Color[] pal = IconColors(kind);
        for (int ry = 0; ry < rows.Length; ry++)
            for (int rx = 0; rx < rows[ry].Length; rx++)
            {
                char ch = rows[ry][rx];
                if (ch == '.') continue;
                Color c = pal[ch - '1'];
                if (c == Color.Empty) c = pal[0];
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x + rx * p, y + ry * p, p, p);
            }
    }

    /// Draws an icon centred in a size x size square (used by speech bubbles).
    void DrawIconFit(Graphics g, int kind, int x, int y, int size)
    {
        if (!IconRows.ContainsKey(kind)) return;
        string[] r = IconRows[kind];
        int p = Math.Max(1, size / Math.Max(r[0].Length, r.Length));
        Size s = IconSize(kind, p);
        DrawPixIcon(g, kind, x + (size - s.Width) / 2, y + (size - s.Height) / 2, p);
    }

    // ================================================================ progress

    void Nudge(string[] lines, int icon, Color c, int ticks)
    {
        nudgeLines = lines; nudgeIcon = icon; nudgeColor = c; nudgeT = ticks;
    }

    void Chime(string kind = "nudge") { if (Cfg.SoundDone) Sfx(kind); }

    void Balloon(string title, string text)
    {
        if (Cfg.NotifyWin && (Cfg.Hidden || autoHidden)) tray.ShowBalloonTip(5000, title, text, ToolTipIcon.Info);
    }

    void AddXp(int n)
    {
        int before = Cfg.Level();
        Cfg.Xp += n;
        int after = Cfg.Level();
        if (after > before)
        {
            Confetti(28);
            hopV = 1.6f * S;
            string opened = null;
            for (int l = before + 1; l <= after; l++) { string u = UnlockedAt(l); if (u != null) opened = opened == null ? u : opened + "، " + u; }
            Nudge(new[] { "ليفل " + after + "!", opened != null ? "فتحت: " + opened : "صرت أقوى بفضلك ♥" }, IcoStar, Theme.Yellow, opened != null ? 320 : 220);
            Chime("levelup");
            Balloon(Cfg.Name + " صار ليفل " + after, "صرت أقوى بفضلك ♥");
        }
    }

    static string Day(int offset) { return DateTime.Now.AddDays(offset).ToString("yyyy-MM-dd"); }

    void UpdateStreak()
    {
        if (Cfg.StreakDay == Day(0)) return;
        Cfg.Streak = Cfg.StreakDay == Day(-1) ? Cfg.Streak + 1 : 1;
        Cfg.StreakDay = Day(0);
    }

    public int StreakNow()
    {
        return Cfg.StreakDay == Day(0) || Cfg.StreakDay == Day(-1) ? Cfg.Streak : 0;
    }

    // ================================================================ pomodoro

    public bool PomoActive { get { return Cfg.PomoPhase != 0; } }

    public string PomoLeft()
    {
        TimeSpan t = TimeSpan.FromTicks(Math.Max(0, Cfg.PomoEnd - DateTime.UtcNow.Ticks));
        return string.Format("{0:00}:{1:00}", (int)t.TotalMinutes, t.Seconds);
    }

    public void TogglePomo() { if (PomoActive) StopPomo(); else StartPomo(); }

    public void StartPomo()
    {
        if (Cfg.Hidden) SetHidden(false, true);
        int m = Config.PomoMinutes[Cfg.PomoLen];
        Cfg.PomoPhase = 1;
        Cfg.PomoEnd = DateTime.UtcNow.AddMinutes(m).Ticks;
        Cfg.Touch();
        Nudge(new[] { "يلا نركّز!", m + " دقيقة تركيز" }, IcoTomato, Theme.Red, 110);
        hopV = 1.2f * S;
    }

    public void StopPomo()
    {
        Cfg.PomoPhase = 0;
        Cfg.Touch();
        Nudge(new[] { "وقّفنا المؤقت" }, IcoTomato, Theme.Border, 70);
    }

    // ================================================================ per-tick extras

    void ExtrasTick()
    {
        if (nudgeT > 0) nudgeT--;

        if (PomoActive && DateTime.UtcNow.Ticks >= Cfg.PomoEnd)
        {
            if (Cfg.PomoPhase == 1)
            {
                int br = Config.PomoBreakMinutes[Cfg.PomoBreak];
                Cfg.PomoPhase = 2;
                Cfg.PomoEnd = DateTime.UtcNow.AddMinutes(br).Ticks;
                Nudge(new[] { "خلص وقت التركيز!", "استراحة " + br + " دقايق، قوم تحرّك" }, IcoTomato, Theme.Green, 600);
                Confetti(18);
                hopV = 1.4f * S;
                Chime("bell");
                Balloon("خلص وقت التركيز 🍅", "استراحة " + br + " دقايق");
                AddXp(10);
            }
            else
            {
                Cfg.PomoPhase = 0;
                Nudge(new[] { "خلصت الاستراحة", "يلا نرجع نشتغل؟" }, IcoTomato, Theme.Accent, 500);
                Chime("bell");
                Balloon("خلصت الاستراحة", "يلا نرجع نشتغل؟");
            }
            Cfg.Save();
        }

        if (++extrasT % 25 != 0) return;   // the rest runs once a second

        // break reminder: continuous Claude work without a 5 minute pause
        if (Count("working") > 0) { workSecs++; restSecs = 0; }
        else if (++restSecs > 300) workSecs = 0;
        int every = Config.BreakMinutes[Cfg.BreakEvery];
        if (Cfg.BreakReminder && workSecs >= every * 60)
        {
            workSecs = 0;
            Nudge(new[] { "صرلنا " + every + " دقيقة عم نشتغل", "قوم اشرب مي وريّح عيونك" }, IcoDrop, Theme.Blue, 500);
            Chime();
            Balloon("وقت استراحة صغيرة", "قوم اشرب مي وريّح عيونك");
        }

        if (!Visible) return;
        string today = Day(0);
        int hour = DateTime.Now.Hour;

        // greeting, once a day
        if (Cfg.Greet && Cfg.GreetDay != today && nudgeT == 0 && !flying)
        {
            Cfg.GreetDay = today;
            string hi = hour < 12 ? "صباح الخير!" : hour < 18 ? "أهلين! نهارك سعيد" : "مسا الخير!";
            string sub = StreakNow() > 1 ? StreakNow() + " أيام ورا بعض، كمّل!" : "شو بدنا نعمل اليوم؟";
            Nudge(new[] { hi, sub }, IcoStar, Theme.Accent, 180);
            if (Count("working") == 0) StartAct(Act.Wave);
            Cfg.Save();
        }

        // plan limits getting close
        Limits.Info li = Limits.Get();
        if (li.FivePct >= 80 && li.FiveReset != warnedFive && nudgeT == 0)
        {
            warnedFive = li.FiveReset;
            Nudge(new[] { "قرّبنا نخلص حد الـ 5 ساعات", Math.Round(li.FivePct) + "%  ·  " + Limits.ResetText(li.FiveReset) }, 100 + IcoBolt, Theme.Yellow, 400);
            Chime();
            Balloon("حد الـ 5 ساعات " + Math.Round(li.FivePct) + "%", Limits.ResetText(li.FiveReset));
        }
        else if (li.WeekPct >= 80 && li.WeekReset != warnedWeek && nudgeT == 0)
        {
            warnedWeek = li.WeekReset;
            Nudge(new[] { "قرّبنا نخلص الحد الأسبوعي", Math.Round(li.WeekPct) + "%  ·  " + Limits.ResetText(li.WeekReset) }, 100 + IcoBolt, Theme.Yellow, 400);
            Chime();
        }

        // late-night nudge
        if (Cfg.NightNudge && hour >= 1 && hour < 5 && Cfg.NightDay != today && nudgeT == 0)
        {
            Cfg.NightDay = today;
            Nudge(new[] { "الوقت متأخر كتير…", "خلّيها لبكرا وروح نام" }, IcoMoon, Theme.Blue, 400);
            Cfg.Save();
        }
    }

    // ================================================================ text helpers

    static string Ago(long ticks)
    {
        TimeSpan t = TimeSpan.FromTicks(Math.Max(0, DateTime.UtcNow.Ticks - ticks));
        if (t.TotalMinutes < 1) return "هلق";
        if (t.TotalMinutes < 60) return "من " + (int)t.TotalMinutes + " د";
        return "من " + (int)t.TotalHours + " س";
    }

    static void Fill(Graphics g, Color c, Rectangle r) { using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r); }

    /// Pixel "pill": a rectangle with its four corner pixels cut.
    static void Pill(Graphics g, Color c, Rectangle r, int k)
    {
        Fill(g, c, new Rectangle(r.X + k, r.Y, r.Width - 2 * k, r.Height));
        Fill(g, c, new Rectangle(r.X, r.Y + k, r.Width, r.Height - 2 * k));
    }
}
