// Things that make the pet more fun: new actions (paper plane, sneeze, workout, whistling, pouncing on the mouse,
// slipping on a moving window), reactions to Claude (thinking, tool errors, big finishes, many sessions at once),
// holiday outfits, real weather, a collection of things it finds, a visiting friend, snowballs and hide & seek.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

/// Things the pet can find on its walks.
static class Collect
{
    public static readonly string[] Names = { "حجر", "ورقة شجر", "ريشة", "زر", "صدفة", "بلية", "زهرة", "فطر", "مفتاح قديم", "قطعة بازل", "نجمة", "كريستالة", "عملة ذهب", "بيضة ديناصور" };
    // 0 common .. 4 legendary
    public static readonly int[] Rarity = { 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 3, 3, 4 };
    public static readonly string[] RarityNames = { "عادي", "مش كتير", "نادر", "نادر كتير", "أسطوري" };
    static readonly double[] Weight = { 10, 5, 2, 1, 0.3 };
    static readonly int[] Xp = { 3, 5, 8, 12, 25 };
    public static int Count { get { return Names.Length; } }

    static readonly string[][] Rows = {
        new[] { "..111.", ".11121", "111111", "121111", ".1111." },
        new[] { "....11", "..1121", ".11211", "11211.", "121...", "2....." },
        new[] { ".....1", "....11", "...121", "..121.", ".121..", "2....." },
        new[] { ".1111.", "112211", "121121", "112211", ".1111." },
        new[] { "..11..", ".1221.", "121121", "121121", "112211", ".1111." },
        new[] { ".111.", "13221", "12211", "12221", ".111." },
        new[] { ".1.1.", "11211", ".1.1.", "..3..", ".33.." },
        new[] { ".1111.", "112121", "111111", "..33..", "..33.." },
        new[] { ".11....", "1..1111", "1..1.1.", ".11...." },
        new[] { "..11..", "111111", "11111.", "111111", "..11.." },
        new[] { "...1...", "..111..", "1111111", ".11111.", ".11.11.", ".1...1." },
        new[] { "..1..", ".122.", "12221", ".122.", "..1.." },
        new[] { ".111.", "12221", "12321", "12221", ".111." },
        new[] { "..11..", ".1211.", "111121", "121111", "111211", ".1111." },
    };

    static readonly Color[][] Pal = {
        new[] { Color.FromArgb(150, 146, 140), Color.FromArgb(196, 192, 186) },
        new[] { Color.FromArgb(96, 170, 80), Color.FromArgb(60, 120, 50) },
        new[] { Color.FromArgb(236, 232, 240), Color.FromArgb(160, 160, 176) },
        new[] { Color.FromArgb(214, 80, 90), Color.FromArgb(140, 40, 50) },
        new[] { Color.FromArgb(246, 196, 186), Color.FromArgb(222, 150, 140) },
        new[] { Color.FromArgb(70, 130, 220), Color.FromArgb(130, 190, 250), Color.White },
        new[] { Color.FromArgb(236, 120, 170), Color.FromArgb(250, 210, 70), Color.FromArgb(90, 160, 80) },
        new[] { Color.FromArgb(220, 64, 64), Color.White, Color.FromArgb(240, 226, 200) },
        new[] { Color.FromArgb(214, 160, 40) },
        new[] { Color.FromArgb(90, 170, 230) },
        new[] { Color.FromArgb(245, 194, 56) },
        new[] { Color.FromArgb(160, 110, 240), Color.FromArgb(210, 190, 255) },
        new[] { Color.FromArgb(200, 150, 40), Color.FromArgb(246, 200, 70), Color.FromArgb(255, 240, 170) },
        new[] { Color.FromArgb(200, 222, 170), Color.FromArgb(120, 160, 90) },
    };

    public static int XpFor(int item) { return Xp[Rarity[item]]; }

    public static int Pick(Random rnd)
    {
        double total = 0;
        for (int i = 0; i < Count; i++) total += Weight[Rarity[i]];
        double r = rnd.NextDouble() * total;
        for (int i = 0; i < Count; i++) { r -= Weight[Rarity[i]]; if (r <= 0) return i; }
        return 0;
    }

    public static Size SizeOf(int item, int p) { return new Size(Rows[item][0].Length * p, Rows[item].Length * p); }

    /// Draws an item with p-pixel cells; 'shadow' draws its silhouette (not found yet).
    public static void Draw(Graphics g, int item, int x, int y, int p, bool shadow)
    {
        string[] rows = Rows[item];
        for (int ry = 0; ry < rows.Length; ry++)
            for (int rx = 0; rx < rows[ry].Length; rx++)
            {
                char ch = rows[ry][rx];
                if (ch == '.') continue;
                int k = ch - '1';
                Color c = shadow ? Color.FromArgb(70, 66, 64) : Pal[item][Math.Min(k, Pal[item].Length - 1)];
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x + rx * p, y + ry * p, p, p);
            }
    }
}

partial class PetForm
{
    // slipping on a moving window
    int slipT, slipDir = 1;
    // pouncing on the mouse
    bool pounceArmed, pounceCaught;
    // paper plane
    bool planeOn;
    float plx, ply, plvx, plvy;
    int planeT, planeRest;
    // sneeze
    float sneezeV;
    // tool errors
    int errT, errCool;
    readonly Dictionary<string, string> seenErr = new Dictionary<string, string>();
    // many sessions: running between computers
    float busyAnchor = float.NaN;
    int busyIdx = 1, busyT;
    // a big finish ends in a dance
    bool partyAfter, bigParty;
    // friend
    bool friendOn;
    float fx, fHop, fHopV;
    int fPhase, fT, fSkin, fAcc, fDir;
    // found things
    int findItem = -1;
    float findX;
    // snowball
    bool snowOn, snowDrag, snowDecided, snowThrown;
    int snowRest;
    float snx, sny, snvx, snvy;
    int snowFate, snowHitT, snowCatchT, snowBackT;
    readonly List<KeyValuePair<PointF, int>> snowTrail = new List<KeyValuePair<PointF, int>>();
    // timers
    DateTime workoutAt, findAt, friendAt;
    // weather (filled by a background thread)
    volatile string weatherKind = "";
    volatile int weatherTemp = -100;
    volatile bool weatherNow;
    // shown on the weather card in the settings
    public volatile string WeatherPlace = "", WeatherErr = "";
    public volatile int WeatherFeels = -100, WeatherHumidity = -1;
    public volatile bool WeatherBusy;
    public DateTime WeatherAt = DateTime.MinValue;
    public string WeatherKind { get { return weatherKind; } }
    public int WeatherTemp { get { return weatherTemp; } }
    string weatherShown = "";
    // holiday, worked out once a minute
    string holidayCache;
    int holidayMinute = -1;

    void FunInit()
    {
        workoutAt = DateTime.Now;
        findAt = DateTime.Now.AddMinutes(60 + rnd.Next(90));
        friendAt = DateTime.Now.AddMinutes(90 + rnd.Next(150));
        StartWeather();
        // hooks installed by an older version miss PostToolUseFailure (tool errors): add it
        Thread t = new Thread(() =>
        {
            try
            {
                Thread.Sleep(5000);
                string exe = Application.ExecutablePath;
                string txt = File.Exists(Paths.ClaudeSettings) ? File.ReadAllText(Paths.ClaudeSettings) : "";
                bool ours = false;
                // settings.json may hold the path with forward slashes or with JSON-escaped backslashes
                foreach (string form in new[] { exe, exe.Replace('\\', '/'), exe.Replace("\\", "\\\\") })
                    if (txt.IndexOf(form, StringComparison.OrdinalIgnoreCase) >= 0) ours = true;
                if (ours && txt.IndexOf("PostToolUseFailure", StringComparison.Ordinal) < 0) HookInstaller.Install(exe);
            }
            catch { }
        });
        t.IsBackground = true;
        t.Start();
    }

    // ================================================================ choosing actions

    const int HookahCycle = 110;   // ticks of one puff on the hookah
    const int KickLen = 30;   // ticks of one kick
    int kickDir;              // which way the first kick of Act.Kick goes
    int hookahDir = 1;        // which side the hookah stands on (1 right, -1 left)
    int ballKickT;            // ticks left of the leg showing out after kicking the ball

    void FunWeights(Dictionary<Act, double> w)
    {
        Mood m = CurrentMood();
        w[Act.Sneeze] = 1;
        w[Act.Workout] = 1;
        w[Act.Kick] = m == Mood.Happy ? 3 : m == Mood.Sleepy ? 0 : 1.5;
        int hr = DateTime.Now.Hour;
        if (hr >= 14 || hr < 2) w[Act.Hookah] = 4;   // on its own only from 2 pm to 2 am (the menu and settings still start it any time)
        if (Cfg.Still) return;
        w[Act.Whistle] = m == Mood.Happy ? 6 : m == Mood.Bored || m == Mood.Sleepy ? 0 : 3;
        if (onPlatform) return;
        w[Act.Plane] = 2;
        Point c = Cursor.Position;
        if (CursorNear() && Math.Abs(c.X - (px + W / 2f)) < Theme.Px(260) && c.Y < py + H - 9 * S) w[Act.Pounce] = 5;
    }

    static string FunKey(Act a)
    {
        switch (a)
        {
            case Act.Plane: return "plane";
            case Act.Sneeze: return "sneeze";
            case Act.Workout: return "workout";
            case Act.Kick: return "kick";
            case Act.Hookah: return "hookah";
            case Act.Whistle: return "whistle";
            case Act.Pounce: return "pounce";
            default: return null;
        }
    }

    void StartActFun(Act a)
    {
        switch (a)
        {
            case Act.Plane: actLen = 2000; break;
            case Act.Sneeze: actLen = 80; Think("آ… آآ…", 44); break;
            case Act.Workout: actLen = 300; Think("يلا نتمرّن!", 40); break;
            case Act.Kick: actLen = 3 * KickLen + 14; break;
            case Act.Hookah: actLen = 3 * HookahCycle + 10; Think("تفاحتين… ع مهلي", 60); break;
            case Act.Whistle: actLen = 2000; PickTarget(Theme.Px(320)); break;
            case Act.Pounce: actLen = 400; break;
            case Act.Sulk: actLen = 80; break;
            case Act.Hide: actLen = 100000; Think("غمّض عيونك… ١ ٢ ٣", 50); break;
            case Act.Friend: actLen = 100000; if (!friendOn) StartFriend(); break;
            case Act.Find:
                {
                    actLen = 2000;
                    findItem = Collect.Pick(rnd);
                    float minX, maxX;
                    Bounds(out minX, out maxX);
                    float tx = px + (rnd.Next(2) == 0 ? -1 : 1) * Theme.Px(150);
                    if (tx < minX || tx > maxX) tx = px - (tx - px);
                    findX = Math.Max(minX, Math.Min(maxX, tx)) + W / 2f;
                    break;
                }
            default: actLen = 60; break;
        }
    }

    // ================================================================ running actions

    void RunActFun(bool blink, float minX, float maxX, ref bool allowOffscreen)
    {
        switch (act)
        {
            case Act.Plane:
                if (phase == 0)
                {
                    pose.Sit = true;
                    pose.Prop = Sprite.PropPlane;
                    pose.PropFrame = actT / 18;
                    pose.ArmL = (actT / 6) % 2 == 0 ? 0 : 1;
                    pose.ArmR = (actT / 6) % 2 == 0 ? 1 : 0;
                    pose.EyeDy = 1; pose.FreeEyes = false;
                    if (actT >= 54)
                    {
                        phase = 1; actT = 0;
                        planeOn = true; planeT = 0; planeRest = 0;
                        plx = px + W / 2f + dir * 5 * S;
                        ply = py + H - 8 * S - hop;
                        plvx = dir * (1.1f + (float)rnd.NextDouble() * 0.5f) * S;
                        plvy = -0.9f * S;
                        hopV = 0.6f * S;
                        Think("ويييي ✈", 50);
                        Sfx("pop");
                    }
                }
                else
                {
                    pose.FreeEyes = false;
                    pose.EyeDx = plx > px + W / 2f ? 1 : -1;
                    pose.EyeDy = ply < py + H - 10 * S ? -1 : 0;
                    if (actT < 10) pose.ArmR = -2;
                    else pose.Mouth = Sprite.MouthSmile;
                    if (!planeOn || actT > 260) { Think(rnd.Next(2) == 0 ? "طارت لبعيد!" : "طيارة حلوة", 45); ChooseNext(); }
                }
                break;

            case Act.Sneeze:
                pose.FreeEyes = false;
                if (actT < 44)
                {
                    pose.Eyes = actT > 20 ? Sprite.EyeClosed : Sprite.EyeHappy;
                    pose.Mouth = Sprite.MouthO;
                    pose.EyeDy = -1;
                    pose.BodyDx = actT > 28 ? -dir : 0;
                }
                else
                {
                    if (actT == 44)
                    {
                        Think("اتشو!", 35);
                        sneezeV = -dir * 1.1f * S;
                        hopV = 0.7f * S;
                        Sfx("pop");
                        for (int i = 0; i < 10; i++)
                            Spawn(7, W / 2f + dir * 6 * S, H - 5 * S - hop, dir * (0.3f + (float)rnd.NextDouble() * 0.6f) * S,
                                -(float)rnd.NextDouble() * 0.4f * S, 22, Color.FromArgb(170, 210, 240));
                    }
                    pose.Eyes = Sprite.EyeClosed;
                    pose.Mouth = Sprite.MouthSmall;
                }
                px += sneezeV;
                sneezeV *= 0.82f;
                if (actT >= actLen) { if (rnd.Next(2) == 0) Think("اعذروني…", 40); ChooseNext(); }
                break;

            case Act.Workout:
                pose.FreeEyes = false;
                if (actT < 150)
                {
                    // squats, counting out loud
                    int rep = actT / 25;
                    bool down = actT % 25 >= 12;
                    pose.Sit = down;
                    pose.ArmL = pose.ArmR = down ? -1 : 1;
                    pose.Mouth = down ? Sprite.MouthSmall : Sprite.MouthNone;
                    if (actT % 25 == 12) Think(((char)('١' + rep)).ToString(), 18);
                }
                else
                {
                    // jumping jacks
                    int t = actT - 150;
                    bool open = t % 16 < 8;
                    pose.ArmL = pose.ArmR = open ? -2 : 1;
                    pose.Leg = open ? 1 : 0;
                    pose.Eyes = Sprite.EyeHappy;
                    if (t % 16 == 0 && hop == 0) hopV = 0.8f * S;
                }
                if (actT % 30 == 0 && actT > 60) Spawn(7, W / 2f + 5 * S, H - 8 * S - hop, 0.1f * S, -0.2f * S, 20, Color.FromArgb(120, 180, 240));
                if (actT >= actLen)
                {
                    Think("فيو! هلق دورك", 60);
                    Cfg.Energy = Config.Clamp(Cfg.Energy - 3);
                    Cfg.Happy = Config.Clamp(Cfg.Happy + 4);
                    AddXp(2);
                    ChooseNext();
                }
                break;

            case Act.Kick:
                {
                    // three kicks in the air: right, left, then a high one; each is wind-up, strike, hold, recover
                    int k = Math.Min(2, actT / KickLen), t = actT - k * KickLen;
                    if (actT == 0) kickDir = dir;
                    int kd = k == 1 ? -kickDir : kickDir;
                    bool high = k == 2;
                    if (actT == 2) Think("هيّا!", 36);
                    pose.FreeEyes = false;
                    pose.FaceLeft = kd < 0; pose.EyeDx = kd;
                    if (t < 10)
                    {
                        pose.Kick = 1; pose.BodyDx = -kd;
                        pose.Eyes = Sprite.EyeWide; pose.Mouth = Sprite.MouthSmall;
                    }
                    else if (t < 22)
                    {
                        pose.Kick = high ? 3 : 2; pose.BodyDx = kd;
                        pose.Eyes = Sprite.EyeHappy; pose.Mouth = Sprite.MouthO;
                        if (t == 10)
                        {
                            hopV = (high ? 1.1f : 0.5f) * S;
                            Sfx("kick");
                            float fx0 = W / 2f + kd * 7.5f * S, fy0 = H - (high ? 4f : 1.5f) * S - hop;
                            for (int i = 0; i < 6; i++)
                                Spawn(5, fx0, fy0, kd * (0.4f + (float)rnd.NextDouble() * 0.8f) * S, ((float)rnd.NextDouble() - 0.6f) * 0.5f * S, 16, Color.FromArgb(200, 195, 185));
                            Spawn(3, fx0 + kd * 2 * S, fy0 - 2 * S, 0, -0.15f * S, 24, Color.FromArgb(246, 204, 72));
                        }
                    }
                    // an arm on the other side swings up for balance
                    if (t < 22)
                    {
                        if (kd > 0) { pose.ArmL = t < 10 ? -1 : -2; pose.ArmR = 1; }
                        else { pose.ArmR = t < 10 ? -1 : -2; pose.ArmL = 1; }
                    }
                    if (actT >= actLen)
                    {
                        Cfg.Energy = Config.Clamp(Cfg.Energy - 2);
                        Cfg.Happy = Config.Clamp(Cfg.Happy + 3);
                        AddXp(1);
                        if (rnd.Next(2) == 0) Think("ضربة قاضية!", 45);
                        ChooseNext();
                    }
                    break;
                }

            case Act.Hookah:
                {
                    // sits by a hookah and repeats: waits, breathes in (it bubbles), holds it, then blows the smoke out
                    int t = actT % HookahCycle, n = actT / HookahCycle;
                    // the hookah stands on the right, or on the left when the screen's edge is too close on the right
                    if (actT == 0) hookahDir = wa.Right - (px + W / 2f) > 13 * S + Theme.Px(40) ? 1 : -1;
                    int hd = hookahDir;
                    pose.Sit = true; pose.FreeEyes = false;
                    pose.Prop = Sprite.PropHookah;
                    pose.FaceLeft = hd < 0;
                    pose.ArmL = pose.ArmR = 1;
                    pose.EyeDx = hd;
                    float mx = W / 2f, my = H - 2.5f * S - hop;   // the mouth
                    if (t < 30) { pose.Eyes = Sprite.EyeOpen; }
                    else if (t < 58)
                    {
                        pose.PropFrame = 1;
                        pose.Eyes = Sprite.EyeClosed; pose.Mouth = Sprite.MouthSmall;
                        if (t == 32 || t == 40 || t == 48) Sfx("pop");
                    }
                    else if (t < 72) { pose.Eyes = Sprite.EyeHappy; }
                    else
                    {
                        pose.Eyes = Sprite.EyeHappy; pose.Mouth = Sprite.MouthO;
                        if (t < 96 && t % 3 == 0)
                            Spawn(11, mx - hd * 2 * S, my, -hd * (0.08f + (float)rnd.NextDouble() * 0.2f) * S, -(0.12f + (float)rnd.NextDouble() * 0.15f) * S, 55, Color.FromArgb(226, 228, 234));
                        if (t == 76 && n % 2 == 0)
                            Spawn(12, mx - hd * 2 * S, my - S, -hd * 0.14f * S, -0.1f * S, 70, Color.FromArgb(236, 238, 242));
                    }
                    // a thin wisp from the bowl all along
                    if (actT % 16 == 0) Spawn(8, mx + hd * 9.25f * S, H - 10.9f * S - hop, 0, -0.06f * S, 40, Color.FromArgb(200, 200, 205));
                    if (actT >= actLen)
                    {
                        Think("الله! صفا الدماغ", 50);
                        Cfg.Energy = Config.Clamp(Cfg.Energy + 2);
                        Cfg.Happy = Config.Clamp(Cfg.Happy + 6);
                        AddXp(2);
                        ChooseNext();
                    }
                    break;
                }

            case Act.Whistle:
                if (actT == 2) Think("♪ فيو فيو ♪", 50);
                Walk(Speed() * 0.5f, false);
                pose.ArmL = pose.ArmR = 1;
                pose.Mouth = Sprite.MouthSmall;
                pose.Moving = true;
                if (actT % 18 == 0) SpawnNote();
                break;

            case Act.Pounce:
                {
                    Point c = Cursor.Position;
                    float center = px + W / 2f;
                    dir = c.X > center ? 1 : -1;
                    pose.FaceLeft = dir < 0;
                    pose.Sit = true;
                    pose.Eyes = Sprite.EyeWide;
                    pose.FreeEyes = false;
                    pose.EyeDx = dir; pose.EyeDy = -1;
                    pose.BodyDx = (actT / 3) % 2 == 0 ? 0 : dir;
                    if (actT >= 16)
                    {
                        float g = 0.3f * S;
                        float top = py + H - 8 * S;
                        float h = Math.Max(3 * S, Math.Min(Theme.Px(320), top - c.Y + 3 * S));
                        float vy0 = (float)Math.Sqrt(2 * g * h);
                        float tUp = Math.Max(1, vy0 / g);
                        vx = Math.Max(-5 * S, Math.Min(5 * S, (c.X - center) / tUp));
                        vy = -vy0;
                        flying = true; thrown = false;
                        pounceArmed = true; pounceCaught = false;
                        Sfx("jump");
                        StartAct(Act.Idle);
                    }
                    else if (!CursorNear()) ChooseNext();
                    break;
                }

            case Act.Sulk:
                {
                    pose.Eyes = Sprite.EyeSad;
                    pose.FreeEyes = false;
                    pose.ArmL = pose.ArmR = 1;
                    pose.EyeDx = Cursor.Position.X > px + W / 2f ? -1 : 1;   // looks away
                    if (actT >= actLen) ChooseNext();
                    break;
                }

            case Act.Hide:
                hoverT = 0;
                if (phase == 0)
                {
                    pose.ArmL = pose.ArmR = -1;
                    pose.Eyes = Sprite.EyeClosed;
                    pose.FreeEyes = false;
                    if (actT >= 50)
                    {
                        for (int i = 0; i < 10; i++) Spawn(5, W / 2f + (i - 5) * S, H - 2 * S, (i - 5) * 0.12f * S, -0.3f * S, 16, Color.FromArgb(170, 160, 150));
                        float nx = px;
                        for (int i = 0; i < 12 && Math.Abs(nx - px) < Theme.Px(320); i++) nx = minX + (float)rnd.NextDouble() * (maxX - minX);
                        px = nx; prevPx = px;
                        phase = 1; actT = 0;
                        thoughtT = 0;
                        Sfx("pop");
                    }
                }
                else if (phase == 1)
                {
                    pose.FreeEyes = false;
                    pose.EyeDx = ((actT / 40) % 3) - 1;
                    thoughtT = 0;   // no bubbles while hiding
                    if (actT >= 25 * 60)
                    {
                        phase = 2; actT = 0;
                        hopV = 1.6f * S;
                        Think("ما لقيتني! ربحت", 70);
                        Sfx("chirp");
                    }
                }
                else
                {
                    pose.ArmL = pose.ArmR = -2;
                    pose.Eyes = Sprite.EyeHappy;
                    pose.Mouth = Sprite.MouthSmile;
                    pose.FreeEyes = false;
                    if (actT >= 60) ChooseNext();
                }
                break;

            case Act.Friend:
                {
                    if (!friendOn) { ChooseNext(); break; }
                    pose.FreeEyes = false;
                    dir = fx > px + W / 2f ? 1 : -1;
                    pose.FaceLeft = dir < 0;
                    pose.EyeDx = dir;
                    if (fPhase == 1) { pose.ArmR = (actT / 5) % 2 == 0 ? -2 : -1; pose.Mouth = Sprite.MouthSmile; pose.Eyes = Sprite.EyeHappy; }
                    else if (fPhase == 2)
                    {
                        int beat = (fT / 7) % 4;
                        pose.BodyDx = beat == 1 ? 1 : beat == 3 ? -1 : 0;
                        pose.ArmL = beat < 2 ? -2 : 0;
                        pose.ArmR = beat < 2 ? 0 : -2;
                        pose.Leg = beat % 2 == 0 ? 1 : 2;
                        pose.Eyes = Sprite.EyeHappy;
                        pose.Mouth = Sprite.MouthSmile;
                        if (hop == 0 && fT % 28 == 14) hopV = 0.9f * S;
                    }
                    else if (fPhase == 3) pose.ArmR = (actT / 5) % 2 == 0 ? -2 : -1;
                    else if (fPhase == 4 && fT > 20) ChooseNext();
                    break;
                }

            case Act.Find:
                if (findItem < 0) { ChooseNext(); break; }
                if (phase == 0)
                {
                    float tx = findX - W / 2f;
                    if (Math.Abs(tx - px) <= Speed() * 1.2f) { px = tx; phase = 1; actT = 0; walkV = 0; }
                    else { targetX = tx; Walk(Speed(), false); act = Act.Find; }
                    if (actT == 3) Think("شو هاد؟", 40);
                }
                else if (phase == 1)
                {
                    pose.Sit = true; pose.EyeDy = 1; pose.FreeEyes = false;
                    if (actT >= 24) { phase = 2; actT = 0; PickUp(); }
                }
                else
                {
                    pose.ArmL = pose.ArmR = -2;
                    pose.Eyes = Sprite.EyeHappy;
                    pose.Mouth = Sprite.MouthSmile;
                    pose.FreeEyes = false;
                    if (actT >= 90) { findItem = -1; ChooseNext(); }
                }
                break;

            default:
                if (actT >= actLen) ChooseNext();
                break;
        }
    }

    void PickUp()
    {
        Cfg.AddFound(findItem);
        bool first = Cfg.Found(findItem) == 1;
        Think("لقيت " + Collect.Names[findItem] + "!" + (first ? " جديدة ★" : ""), 80);
        Sfx(first ? "levelup" : "pop");
        hopV = 1.2f * S;
        if (first || Collect.Rarity[findItem] >= 2) Confetti(16);
        AddXp(Collect.XpFor(findItem));
        Cfg.Happy = Config.Clamp(Cfg.Happy + 4);
        Cfg.Save();
    }

    // ================================================================ reactions on top of any action

    /// Called every step after the action set the pose.
    void FunOverlay(int wk, int wt)
    {
        // pounce: caught the mouse in the air?
        if (pounceArmed)
        {
            if (flying)
            {
                pose.ArmL = pose.ArmR = -2;
                Rectangle r = SpriteScreenRect();
                r.Inflate(2 * S, 2 * S);
                if (r.Contains(Cursor.Position)) pounceCaught = true;
            }
            else if (!dragging)
            {
                pounceArmed = false;
                if (pounceCaught)
                {
                    Think("مسكتك!", 50);
                    for (int i = 0; i < 3; i++) Spawn(1, W / 2f + (i - 1) * 3 * S, H - 11 * S, 0, -0.3f * S / 3f, 35, Color.FromArgb(232, 64, 92));
                    Cfg.Happy = Config.Clamp(Cfg.Happy + 5);
                    AddXp(2);
                    StartAct(Act.Jump);
                }
                else
                {
                    Think(rnd.Next(2) == 0 ? "هرب مني…" : "المرة الجاية!", 55);
                    Cfg.Happy = Config.Clamp(Cfg.Happy - 1);
                    StartAct(Act.Sulk);
                }
            }
        }

        if (slipT > 0)
        {
            slipT--;
            if (!flying && !dragging)
            {
                pose.ArmL = pose.ArmR = -2;
                pose.Eyes = Sprite.EyeWide;
                pose.Mouth = Sprite.MouthO;
                pose.BodyDx = slipDir;
                pose.FreeEyes = false;
            }
        }

        if (errCool > 0) errCool--;
        if (errT > 0)
        {
            errT--;
            if (!flying && !dragging)
            {
                pose.Eyes = errT > 45 ? Sprite.EyeWide : Sprite.EyeSad;
                pose.Mouth = errT > 45 ? Sprite.MouthO : Sprite.MouthSmall;
                pose.FreeEyes = false;
                if (errT > 60) pose.BodyDx = errT % 2 == 0 ? 1 : -1;
                if (errT % 3 == 0) Spawn(8, W / 2f + (rnd.Next(7) - 3) * S, H - 9 * S - hop, 0, -0.35f * S / 3f, 45, Color.FromArgb(196, 194, 202));
            }
        }

        if (snowCatchT > 0) { snowCatchT--; pose.ArmL = pose.ArmR = -2; pose.Eyes = Sprite.EyeHappy; pose.Mouth = Sprite.MouthSmile; pose.FreeEyes = false; }
        if (snowHitT > 0)
        {
            snowHitT--;
            pose.Eyes = Sprite.EyeClosed; pose.Mouth = Sprite.MouthO; pose.FreeEyes = false;
            if (snowHitT > 20) pose.BodyDx = snowHitT % 2 == 0 ? 1 : -1;
        }

        // a big finish: more confetti and music while celebrating
        if (bigParty && celebrateT > 0)
        {
            if (celebrateT % 18 == 0) { Confetti(14); SpawnNote(); }
        }

        // rain: an umbrella when it isn't holding anything else
        if (Cfg.Weather && weatherKind == "rain" && pose.Prop == Sprite.PropNone && !flying && !dragging && !pose.Sit && act != Act.Hide && wk == 0)
        {
            pose.Prop = Sprite.PropUmbrella;
            pose.ArmR = 0;
        }
    }

    /// While Claude works: a gear above the head and some head scratching when it is thinking, not running a tool.
    void ThinkPose()
    {
        if (!ThinkingNow()) return;
        if (frame % 90 < 22) { pose.ArmR = -2; pose.EyeDy = -1; pose.EyeDx = 1; pose.FreeEyes = false; }
    }

    bool ThinkingNow()
    {
        if (!Cfg.On("thinking")) return false;
        long now = DateTime.UtcNow.Ticks;
        foreach (Sess s in sessions)
            if (s.State == "working" && s.Detail == "" && TimeSpan.FromTicks(now - s.Ticks).TotalSeconds > 6) return true;
        return false;
    }

    // ================================================================ many sessions: run between computers

    float BusyStation(int i) { return busyAnchor + (i - 1) * 14 * S; }

    bool BusyWork()
    {
        if (!Cfg.On("busy") || Cfg.Still || onPlatform || Count("working") < 3) { busyAnchor = float.NaN; return false; }
        float minX, maxX;
        Bounds(out minX, out maxX);
        if (float.IsNaN(busyAnchor))
        {
            busyAnchor = Math.Max(minX + W / 2f + 14 * S, Math.Min(maxX + W / 2f - 14 * S, px + W / 2f));
            busyIdx = 1; busyT = 0;
        }
        float target = Math.Max(minX, Math.Min(maxX, BusyStation(busyIdx) - W / 2f));
        float d = target - px;
        if (Math.Abs(d) > Speed() * 2.4f)
        {
            dir = Math.Sign(d);
            px += dir * Speed() * 2.4f;
            pose.FaceLeft = dir < 0;
            pose.Moving = true;
            int ph = (frame / 2) % 4;
            pose.Leg = ph == 1 ? 1 : ph == 3 ? 2 : 0;
            pose.Eyes = Sprite.EyeWide;
            pose.EyeDx = dir; pose.FreeEyes = false;
            if (frame % 4 == 0) Spawn(5, W / 2f - dir * 5 * S, H - S, -dir * 0.2f * S / 3f, -0.15f * S / 3f, 14, Color.FromArgb(160, 150, 140));
            busyT = 0;
        }
        else
        {
            px = target;
            pose.Prop = Sprite.PropLaptop;
            pose.PropFrame = frame / 2;
            pose.ArmL = pose.ArmR = 1;
            pose.EyeDy = 1;
            pose.FreeEyes = false;
            if (++busyT > 55 + rnd.Next(40))
            {
                int n;
                do n = rnd.Next(3); while (n == busyIdx);
                busyIdx = n;
            }
        }
        return true;
    }

    // ================================================================ events from elsewhere

    void OnPlatformMoved(int dx, int dy)
    {
        if (!Cfg.On("slip") || dragging || flying) return;
        int m = Math.Abs(dx) + Math.Abs(dy);
        if (m < Theme.Px(6)) return;
        slipT = 18;
        if (dx != 0) slipDir = -Math.Sign(dx);
        px -= dx * 0.3f;   // it lags behind and slides along the title bar
        if (m > Theme.Px(220)) { LeavePlatform(-Math.Sign(dx) * 1.2f * S); Think("آآآه!", 40); return; }
        if (rnd.Next(20) == 0 && thoughtT == 0) Think("ويييي!", 30);
    }

    void CheckToolError(Sess s)
    {
        string pe;
        bool known = seenErr.TryGetValue(s.Id, out pe);
        seenErr[s.Id] = s.Err;
        if (!known || s.Err == "" || pe == s.Err || firstScan) return;
        if (!Cfg.On("errors") || errCool > 0) return;
        errT = 70;
        errCool = 25 * 20;
        string tool = s.Err.Contains("|") ? s.Err.Substring(s.Err.IndexOf('|') + 1) : "";
        Think("أوبس! " + (tool != "" ? tool + " فشل" : "صار خطأ"), 60);
    }

    /// How big a finish was decides how big the party is.
    void SizeParty(Sess s)
    {
        bigParty = false;
        if (!Cfg.On("bigparty")) return;
        double secs = TimeSpan.FromTicks(Math.Max(0, s.Ticks - s.Since)).TotalSeconds;
        if (secs >= 600)
        {
            bigParty = true;
            celebrateT = 150;
            Confetti(40);
            partyAfter = true;
        }
        else if (secs < 60)
        {
            celebrateT = 30;
        }
    }

    // ================================================================ friend

    void StartFriend()
    {
        friendOn = true;
        do fSkin = rnd.Next(7); while (fSkin == Cfg.Skin);
        int[] accs = { 0, 1, 2, 5, 6, Sprite.AccMustache, Sprite.AccScarf };
        fAcc = accs[rnd.Next(accs.Length)];
        float minX, maxX;
        Bounds(out minX, out maxX);
        fDir = px - minX > maxX - px ? -1 : 1;
        if (rnd.Next(4) == 0) fDir = -fDir;
        fx = px + W / 2f + fDir * (W / 2f - 3 * S);
        fPhase = 0; fT = 0; fHop = 0; fHopV = 0;
    }

    void FriendTick()
    {
        if (!friendOn) return;
        fT++;
        if (fHop > 0 || fHopV != 0) { fHop += fHopV; fHopV -= 0.22f * S; if (fHop <= 0) { fHop = 0; fHopV = 0; } }
        float home = px + W / 2f + fDir * 11 * S;
        if (act != Act.Friend && fPhase < 4) { fPhase = 4; fT = 0; }
        switch (fPhase)
        {
            case 0:
                if (Math.Abs(home - fx) <= 0.35f * S) { fx = home; fPhase = 1; fT = 0; Think("صاحبي!", 50); hopV = S; fHopV = S; Sfx("chirp"); }
                else fx += Math.Sign(home - fx) * Math.Min(0.7f * S, Math.Abs(home - fx));
                break;
            case 1:
                if (fT % 12 == 0) Spawn(1, W / 2f + fDir * 5 * S, H - 11 * S, 0, -0.3f * S / 3f, 35, Color.FromArgb(232, 64, 92));
                if (fT >= 50) { fPhase = 2; fT = 0; }
                break;
            case 2:
                if (fT % 28 == 0 && fHop == 0) fHopV = 0.9f * S;
                if (fT % 16 == 0) SpawnNote();
                if (fT >= 190) { fPhase = 3; fT = 0; Think("باي!", 40); }
                break;
            case 3:
                if (fT >= 40) { fPhase = 4; fT = 0; }
                break;
            default:
                fx += fDir * 0.4f * S;
                if (Math.Abs(fx - (px + W / 2f)) > W / 2f - 2 * S) friendOn = false;
                break;
        }
    }

    void DrawFriend(Graphics g)
    {
        if (!friendOn) return;
        int fs = Math.Max(2, S * 2 / 3);
        Pose fp = new Pose();
        fp.Reset();
        fp.FreeEyes = false;
        int toPet = fx > px + W / 2f ? -1 : 1;
        fp.FaceLeft = toPet < 0;
        fp.EyeDx = toPet;
        if (fPhase == 0 || fPhase == 4)
        {
            int ph = (fT / 3) % 4;
            fp.Leg = ph == 1 ? 1 : ph == 3 ? 2 : 0;
            fp.Moving = true;
            if (fPhase == 4) { fp.FaceLeft = fDir < 0; fp.EyeDx = fDir; }
        }
        else if (fPhase == 1) { fp.ArmL = -2; fp.Eyes = Sprite.EyeHappy; fp.Mouth = Sprite.MouthSmile; }
        else if (fPhase == 2)
        {
            int beat = (fT / 7 + 2) % 4;
            fp.BodyDx = beat == 1 ? 1 : beat == 3 ? -1 : 0;
            fp.ArmL = beat < 2 ? -2 : 0; fp.ArmR = beat < 2 ? 0 : -2;
            fp.Leg = beat % 2 == 0 ? 1 : 2;
            fp.Eyes = Sprite.EyeHappy; fp.Mouth = Sprite.MouthSmile;
        }
        else if (fPhase == 3) { fp.ArmL = (fT / 5) % 2 == 0 ? -2 : -1; fp.Mouth = Sprite.MouthSmile; }
        int x = (int)(fx - px) - 6 * fs, y = H - 8 * fs - (int)fHop;
        Sprite.Draw(g, x, y, fs, fp, Skins.All[fSkin], fAcc, frame);
        Mark(new Rectangle(x - 3 * fs, y - 5 * fs, 18 * fs, 14 * fs));
    }

    // ================================================================ snowball

    public void StartSnowball()
    {
        if (Cfg.Hidden) SetHidden(false, true);
        int side = rnd.Next(2) == 0 ? -1 : 1;
        snx = px + W / 2f + side * Theme.Px(200);
        sny = FloorScreenY() - Theme.Px(170);
        snvx = snvy = 0;
        snowOn = true; snowDrag = false; snowDecided = false; snowFate = 0; snowThrown = false; snowRest = 0;
        Think("كرة ثلج؟! ارميها عليّ", 70);
        Sfx("pop");
    }

    RectangleF SnowRect() { float r = 1.2f * S; return new RectangleF(snx - px - r, sny - py - r, 2 * r, 2 * r); }

    void Splash(float x, float y)
    {
        for (int i = 0; i < 10; i++)
            Spawn(0, x - px, y - py, (float)(rnd.NextDouble() - 0.5) * 1.2f * S, -(float)rnd.NextDouble() * 1.0f * S, 22, Color.FromArgb(240, 246, 255));
    }

    void SnowTick()
    {
        if (snowBackT > 0 && --snowBackT == 0)
        {
            // throw it back towards the mouse
            int sd = Cursor.Position.X > px + W / 2f ? 1 : -1;
            snx = px + W / 2f + sd * 5 * S; sny = py + H - 9 * S - hop;
            snvx = sd * 1.4f * S; snvy = -2.2f * S;
            snowOn = true; snowDrag = false; snowDecided = true; snowFate = 1; snowThrown = true;
            Think("خود!", 30);
            Sfx("kick");
            hopV = 0.8f * S;
        }
        if (!snowOn) return;
        float winL = px + Theme.Px(24), winR = px + W - Theme.Px(24), r = 1.2f * S, floor = FloorScreenY() - r;
        if (snowDrag)
        {
            Point c = Cursor.Position;
            snx = Math.Max(winL, Math.Min(winR, c.X));
            sny = Math.Min(floor, c.Y);
            snvx = snvy = 0;
            snowTrail.Add(new KeyValuePair<PointF, int>(new PointF(snx, sny), frame));
            if (snowTrail.Count > 6) snowTrail.RemoveAt(0);
            return;
        }
        snvy += 0.25f * S;
        snx += snvx; sny += snvy;
        if (snx < winL || snx > winR) { snvx = -snvx * 0.5f; snx = Math.Max(winL, Math.Min(winR, snx)); }
        float mx = px + W / 2f, my = py + H - 4 * S - hop;
        float dx = mx - snx, dy = my - sny;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
        if (!snowDecided && Math.Abs(snvx) + Math.Abs(snvy) > 0.8f * S && dist < 24 * S && snvx * dx >= 0)
        {
            snowDecided = true;
            int roll = rnd.Next(100);
            snowFate = roll < 35 ? 1 : roll < 70 ? 2 : 3;
            if (act == Act.Sleep || flying || dragging) snowFate = 3;
            if (snowFate == 1) { hopV = 2.3f * S; Think("هاها! ما جبتني", 45); }
        }
        Rectangle pr = SpriteScreenRect();
        pr.Inflate(S, S);
        if (snowFate != 1 && pr.Contains((int)snx, (int)sny))
        {
            snowOn = false;
            if (snowFate == 2)
            {
                Think("مسكتها!", 45);
                snowCatchT = 30; snowBackT = 32;
                Cfg.Happy = Config.Clamp(Cfg.Happy + 3);
                AddXp(2);
                Sfx("pop");
            }
            else
            {
                Splash(snx, sny);
                snowHitT = 30;
                if (act == Act.Sleep) StartAct(Act.Idle);
                Think("هيييي!", 45);
                Cfg.Happy = Config.Clamp(Cfg.Happy + 4);
                Sfx("kick");
            }
            return;
        }
        if (sny >= floor)
        {
            // a thrown snowball bursts on the floor; one that was only dropped waits there to be picked up
            if (snowThrown) { snowOn = false; Splash(snx, floor); return; }
            sny = floor; snvx = snvy = 0;
            if (++snowRest > 25 * 30) { snowOn = false; Splash(snx, floor); Think("ذابت…", 40); }
        }
    }

    void DrawSnowball(Graphics g)
    {
        if (!snowOn) return;
        RectangleF r = SnowRect();
        float c = r.Width / 4f;
        string[] rows = { ".ww.", "wwwb", "wwbb", ".bb." };
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
            {
                char ch = rows[y][x];
                if (ch == '.') continue;
                using (SolidBrush b = new SolidBrush(ch == 'w' ? Color.FromArgb(250, 252, 255) : Color.FromArgb(190, 214, 240)))
                    g.FillRectangle(b, (int)(r.X + x * c), (int)(r.Y + y * c), (int)Math.Ceiling(c), (int)Math.Ceiling(c));
            }
        Mark(Rectangle.Inflate(Rectangle.Round(r), 4, 4));
    }

    // ================================================================ mouse

    bool FunMouseDown(Point fp)
    {
        if (snowOn && !snowDrag && RectangleF.Inflate(SnowRect(), S, S).Contains(fp))
        {
            snowDrag = true;
            snowTrail.Clear();
            Sfx("chirp");
            return true;
        }
        Rectangle peek = SpriteScreenRect();
        peek.Y += HideSink();
        peek.Height = Math.Max(1, (int)(py + H) - peek.Y);
        peek.Inflate(S, S);
        if (act == Act.Hide && phase == 1 && peek.Contains(Cursor.Position))
        {
            phase = 2; actT = 0;
            Think("لقيتني! ★", 60);
            Confetti(25);
            hopV = 1.8f * S;
            Cfg.Happy = Config.Clamp(Cfg.Happy + 10);
            AddXp(8);
            Sfx("levelup");
            return true;
        }
        return false;
    }

    bool FunMouseUp()
    {
        if (!snowDrag) return false;
        snowDrag = false;
        snowDecided = false; snowFate = 0; snowRest = 0;
        if (snowTrail.Count >= 2)
        {
            KeyValuePair<PointF, int> a = snowTrail[0], b = snowTrail[snowTrail.Count - 1];
            int dt = Math.Max(1, b.Value - a.Value);
            if (frame - b.Value < 4)
            {
                float cap = 5f * S;
                snvx = Math.Max(-cap, Math.Min(cap, (b.Key.X - a.Key.X) / dt));
                snvy = Math.Max(-cap, Math.Min(cap, (b.Key.Y - a.Key.Y) / dt));
            }
        snowThrown = Math.Abs(snvx) + Math.Abs(snvy) > 0.6f * S;
        }
        return true;
    }

    // ================================================================ holidays

    public string HolidayNow()
    {
        int minute = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
        if (minute == holidayMinute) return holidayCache;
        holidayMinute = minute;
        holidayCache = null;
        DateTime n = DateTime.Now;
        if ((n.Month == 12 && n.Day == 31) || (n.Month == 1 && n.Day == 1)) holidayCache = "newyear";
        DateTime born;
        if (holidayCache == null && DateTime.TryParseExact(Cfg.Born, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out born) &&
            born.Month == n.Month && born.Day == n.Day && born.Year < n.Year) holidayCache = "birthday";
        if (holidayCache == null)
            try
            {
                Calendar hc = new UmAlQuraCalendar();
                int m = hc.GetMonth(n), d = hc.GetDayOfMonth(n);
                if (m == 9) holidayCache = "ramadan";
                else if (m == 10 && d <= 3) holidayCache = "eid";
                else if (m == 12 && d >= 10 && d <= 13) holidayCache = "eid";
            }
            catch { }
        return holidayCache;
    }

    void HolidayGreeting()
    {
        if (!Cfg.Holidays || nudgeT > 0 || flying) return;
        string h = HolidayNow();
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (h == null || Cfg.HolidayDay == today) return;
        Cfg.HolidayDay = today;
        Cfg.Save();
        switch (h)
        {
            case "ramadan": Nudge(new[] { "رمضان كريم", "كل عام وانت بخير" }, IcoMoon, Theme.Yellow, 260); break;
            case "eid": Nudge(new[] { "عيد مبارك!", "ينعاد عليك بالخير" }, IcoStar, Theme.Accent, 260); Confetti(30); break;
            case "newyear": Nudge(new[] { "سنة جديدة سعيدة!", "يلا نعملها سنة حلوة" }, IcoSpark, Theme.Yellow, 260); Confetti(40); break;
            case "birthday":
                {
                    DateTime born;
                    int years = DateTime.TryParseExact(Cfg.Born, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out born) ? DateTime.Now.Year - born.Year : 1;
                    Nudge(new[] { "اليوم عيد ميلادي!", "صرلي " + (years == 1 ? "سنة" : years + " سنين") + " معك ♥" }, IcoHeart, Theme.Accent, 300);
                    Confetti(40);
                    StartAct(Act.Dance);
                    break;
                }
        }
        Chime();
    }

    // ================================================================ weather

    public void RefreshWeather() { weatherNow = true; }

    /// The city changed: forget the old reading and ask again now.
    public void ResetWeather()
    {
        weatherKind = ""; weatherTemp = -100; WeatherFeels = -100; WeatherHumidity = -1;
        WeatherPlace = ""; WeatherErr = ""; WeatherAt = DateTime.MinValue;
        weatherNow = true;
    }

    void StartWeather()
    {
        Thread t = new Thread(() =>
        {
            for (int i = 0; i < 15 && !weatherNow; i++) Thread.Sleep(1000);
            while (true)
            {
                weatherNow = false;
                if (Cfg.Weather)
                {
                    WeatherBusy = true;
                    try { FetchWeather(Cfg.WeatherCity); WeatherErr = ""; }
                    catch (Exception ex)
                    {
                        WebException we = ex as WebException;
                        HttpWebResponse r = we != null ? we.Response as HttpWebResponse : null;
                        string body = "";
                        try { if (r != null) using (StreamReader sr = new StreamReader(r.GetResponseStream())) body = sr.ReadToEnd(); } catch { }
                        WeatherErr = r != null && ((int)r.StatusCode == 404 || body.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0) ? "ما لقى هالمدينة. جرّب اسمها بالإنجليزي"
                            : we != null ? "ما قدر يوصل لـ wttr.in. بيرجع بيجرب بعد شوي" : "رد غريب من wttr.in";
                    }
                    WeatherBusy = false;
                }
                else weatherKind = "";
                for (int i = 0; i < 30 * 60 && !weatherNow; i++) Thread.Sleep(1000);
                weatherNow = false;
            }
        });
        t.IsBackground = true;
        t.Priority = ThreadPriority.BelowNormal;
        t.Start();
    }

    static readonly int[] SnowCodes = { 179, 227, 230, 323, 326, 329, 332, 335, 338, 368, 371, 392, 395 };
    static readonly int[] RainCodes = { 176, 182, 185, 200, 263, 266, 281, 284, 293, 296, 299, 302, 305, 308, 311, 314, 317, 320, 350, 353, 356, 359, 362, 365, 374, 377, 386, 389 };

    void FetchWeather(string city)
    {
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
        string json;
        using (WebClient w = new WebClient())
        {
            w.Headers[HttpRequestHeader.UserAgent] = "curl/8.0";
            w.Encoding = Encoding.UTF8;
            json = w.DownloadString("https://wttr.in/" + Uri.EscapeDataString((city ?? "").Trim()) + "?format=j1");
        }
        Dictionary<string, object> d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
        IList cur = d.ContainsKey("current_condition") ? d["current_condition"] as IList : null;
        Dictionary<string, object> cc = cur != null && cur.Count > 0 ? cur[0] as Dictionary<string, object> : null;
        if (cc == null) return;
        int code, temp;
        int.TryParse(Convert.ToString(cc["weatherCode"]), out code);
        if (int.TryParse(Convert.ToString(cc["temp_C"]), out temp)) weatherTemp = temp;
        int n;
        WeatherFeels = cc.ContainsKey("FeelsLikeC") && int.TryParse(Convert.ToString(cc["FeelsLikeC"]), out n) ? n : -100;
        WeatherHumidity = cc.ContainsKey("humidity") && int.TryParse(Convert.ToString(cc["humidity"]), out n) ? n : -1;
        IList near = d.ContainsKey("nearest_area") ? d["nearest_area"] as IList : null;
        Dictionary<string, object> na = near != null && near.Count > 0 ? near[0] as Dictionary<string, object> : null;
        Func<string, string> val = key =>
        {
            IList l = na != null && na.ContainsKey(key) ? na[key] as IList : null;
            Dictionary<string, object> v = l != null && l.Count > 0 ? l[0] as Dictionary<string, object> : null;
            return v != null && v.ContainsKey("value") ? Convert.ToString(v["value"]).Trim() : "";
        };
        string area = val("areaName"), country = val("country");
        WeatherPlace = area == "" ? country : country == "" || country == area ? area : area + "، " + country;
        WeatherAt = DateTime.Now;
        weatherKind = Array.IndexOf(SnowCodes, code) >= 0 ? "snow" : Array.IndexOf(RainCodes, code) >= 0 ? "rain" : code == 113 ? "sun" : "cloud";
    }

    public string WeatherText()
    {
        if (!Cfg.Weather) return "";
        string k = weatherKind;
        if (k == "") return "لسا عم يشيّك…";
        string name = k == "rain" ? "شتي" : k == "snow" ? "تلج" : k == "sun" ? "شمس" : "غيم";
        return name + (weatherTemp > -100 ? "  ·  " + weatherTemp + "°" : "");
    }

    void WeatherTick()
    {
        string k = Cfg.Weather ? weatherKind : "";
        if (k != weatherShown)
        {
            string was = weatherShown;
            weatherShown = k;
            if (was != "" || k != "")
            {
                if (k == "rain") Think("عم تشتي برا ☂", 60);
                else if (k == "snow") Think("عم تتلج برا!", 60);
                else if (k == "sun" && weatherTemp >= 30) Think("شوب كتير برا!", 60);
            }
        }
        if (k == "rain")
        {
            float x = W / 2f + (float)(rnd.NextDouble() * 2 - 1) * 22 * S, y0 = H - 24 * S;
            int life = 30;
            if (pose.Prop == Sprite.PropUmbrella && x > SpriteOx() - S && x < SpriteOx() + 13 * S)
                life = Math.Max(1, (int)((SpriteOy() - 4 * S - y0) / (0.9f * S)));
            Spawn(9, x, y0, 0, 0.9f * S, life, Color.FromArgb(130, 170, 230));
        }
        else if (k == "snow" && frame % 2 == 0)
            Spawn(10, W / 2f + (float)(rnd.NextDouble() * 2 - 1) * 22 * S, H - 24 * S, 0, 0.16f * S, 140, Color.FromArgb(246, 248, 255));
    }

    // ================================================================ per-step timers

    void FunTick()
    {
        if (planeOn)
        {
            planeT++;
            float floor = FloorScreenY() - S;
            if (ply < floor)
            {
                plvy = Math.Min(plvy + 0.035f * S, 0.35f * S);
                plx += plvx;
                ply += plvy + (float)Math.Sin(planeT * 0.18) * 0.25f * S;
                float l = px + 4 * S, rr = px + W - 4 * S;
                if (plx < l || plx > rr) { plvx = -plvx * 0.7f; plx = Math.Max(l, Math.Min(rr, plx)); }
                if (ply >= floor) ply = floor;
            }
            else if (++planeRest > 75) planeOn = false;
        }
        SnowTick();
        FriendTick();
        WeatherTick();
        if (Count("working") < 3) busyAnchor = float.NaN;
        if (partyAfter && celebrateT == 0)
        {
            partyAfter = false; bigParty = false;
            if (Count("working") == 0 && Count("waiting") == 0) StartAct(Act.Dance);
        }

        if (frame % 25 != 0) return;   // the rest once a second
        HolidayGreeting();
        bool free = Count("working") == 0 && Count("waiting") == 0 && Cfg.Mode != Mode.Focus && !flying && !dragging &&
                    (act == Act.Idle || act == Act.Look || act == Act.Sit || act == Act.Walk) && forcedAct == (Act)(-1);
        DateTime now = DateTime.Now;

        // once an hour: get up and move
        if (now - workoutAt >= TimeSpan.FromMinutes(60))
        {
            workoutAt = now;
            if (Cfg.On("workout") && Cfg.Mode != Mode.Focus && Count("waiting") == 0 && !flying && !dragging && act != Act.Sleep)
            {
                Nudge(new[] { "صرلك ساعة قاعد!", "قوم تحرّك معي شوي" }, IcoBolt, Theme.Green, 200);
                Chime();
                Try(Act.Workout);
            }
        }
        if (now >= findAt && free && !onPlatform)
        {
            findAt = now.AddMinutes(90 + rnd.Next(90));
            if (Cfg.On("collect")) StartAct(Act.Find);
        }
        else if (now >= friendAt && free && !onPlatform)
        {
            friendAt = now.AddMinutes(120 + rnd.Next(120));
            if (Cfg.On("friend")) StartAct(Act.Friend);
        }
    }

    // ================================================================ drawing

    /// Drawn behind the pet: the computers it runs between.
    void DrawFunBack(Graphics g)
    {
        if (float.IsNaN(busyAnchor)) return;
        for (int i = 0; i < 3; i++)
        {
            float st = BusyStation(i);
            if (Math.Abs(st - (px + W / 2f)) < 3 * S) continue;   // its laptop is there
            int c = Math.Max(2, S * 2 / 3);
            int x = (int)(st - px) - 4 * c, y = H - 8 * c;
            using (SolidBrush frameB = new SolidBrush(Color.FromArgb(62, 64, 76)))
            using (SolidBrush screen = new SolidBrush(Color.FromArgb(24, 32, 52)))
            using (SolidBrush code = new SolidBrush((frame / 6 + i) % 2 == 0 ? Theme.Green : Theme.Accent))
            {
                g.FillRectangle(frameB, x, y, 8 * c, 5 * c);
                g.FillRectangle(screen, x + c, y + c, 6 * c, 3 * c);
                for (int l = 0; l < 3; l++)
                {
                    int w = 2 + (frame / 4 + l * 3 + i) % 4;
                    g.FillRectangle(code, x + c + c / 2, y + c + l * c, Math.Max(1, w * c / 2), Math.Max(1, c / 2));
                }
                g.FillRectangle(frameB, x + 3 * c, y + 5 * c, 2 * c, 2 * c);
                g.FillRectangle(frameB, x + 2 * c, y + 7 * c, 4 * c, c);
            }
            Mark(new Rectangle(x - 2, y - 2, 8 * c + 4, 8 * c + 4));
        }
    }

    /// Drawn in front of the pet.
    void DrawFun(Graphics g, int cx, int headTop)
    {
        DrawFriend(g);
        DrawSnowball(g);

        if (planeOn)
        {
            int c = Math.Max(3, S * 3 / 4);
            string[] rows = { "11.....", ".1111..", "..11111", ".2222.." };
            bool left = plvx < 0;
            int x = (int)(plx - px) - 3 * c, y = (int)(ply - py) - 2 * c;
            for (int ry = 0; ry < rows.Length; ry++)
                for (int rx = 0; rx < 7; rx++)
                {
                    char ch = rows[ry][left ? 6 - rx : rx];
                    if (ch == '.') continue;
                    using (SolidBrush b = new SolidBrush(ch == '1' ? Color.FromArgb(250, 250, 246) : Color.FromArgb(190, 196, 208)))
                        g.FillRectangle(b, x + rx * c, y + ry * c, c, c);
                }
            Mark(new Rectangle(x - 2, y - 2, 7 * c + 4, 4 * c + 4));
        }

        // something to find: a twinkle on the floor, then held up high
        if (act == Act.Find && findItem >= 0)
        {
            int p = Math.Max(2, S / 2);
            if (phase < 2)
            {
                int x = (int)(findX - px), y = H - 3 * p;
                using (SolidBrush b = new SolidBrush((frame / 5) % 2 == 0 ? Theme.Yellow : Color.White))
                {
                    g.FillRectangle(b, x - p / 2, y - 2 * p, p, 4 * p);
                    g.FillRectangle(b, x - 2 * p, y - p / 2, 4 * p, p);
                }
                Mark(new Rectangle(x - 3 * p, y - 3 * p, 6 * p, 6 * p));
            }
            else
            {
                Size sz = Collect.SizeOf(findItem, p);
                int x = cx - sz.Width / 2, y = headTop - sz.Height - S;
                Collect.Draw(g, findItem, x, y, p, false);
                Mark(new Rectangle(x - 2, y - 2, sz.Width + 4, sz.Height + 4));
            }
        }

        // thinking: a turning gear by the head
        if (Count("working") > 0 && Count("waiting") == 0 && celebrateT == 0 && !dragging && !flying && ThinkingNow() && act != forcedAct)
        {
            int c = Math.Max(2, S / 2);
            string[] a = { "..1.1..", ".11111.", "1112111", ".12.21.", "1112111", ".11111.", "..1.1.." };
            string[] b = { ".1...1.", "1111111", ".12221.", ".12.21.", ".12221.", "1111111", ".1...1." };
            string[] rows = (frame / 6) % 2 == 0 ? a : b;
            int x = cx + 6 * S, y = headTop - 3 * c;
            for (int ry = 0; ry < 7; ry++)
                for (int rx = 0; rx < 7; rx++)
                {
                    char ch = rows[ry][rx];
                    if (ch == '.') continue;
                    using (SolidBrush br = new SolidBrush(ch == '1' ? Color.FromArgb(170, 174, 186) : Color.FromArgb(96, 100, 114)))
                        g.FillRectangle(br, x + rx * c, y + ry * c, c, c);
                }
            Mark(new Rectangle(x - 2, y - 2, 7 * c + 4, 7 * c + 4));
        }
    }

    /// While hiding, only its eyes peek out above the floor.
    int HideSink()
    {
        if (act != Act.Hide || phase != 1) return 0;
        return (actT % 140) < 22 ? 4 * S : 5 * S + S / 2;
    }

    /// Names of the looks unlocked at a level.
    static string UnlockedAt(int level)
    {
        List<string> n = new List<string>();
        for (int i = 0; i < Skins.All.Length; i++) if (Skins.Level[i] == level) n.Add(Skins.All[i].Name);
        for (int i = 0; i < Sprite.AccessoryNames.Length; i++) if (Sprite.AccessoryLevel[i] == level) n.Add(Sprite.AccessoryNames[i]);
        return n.Count == 0 ? null : string.Join("، ", n.ToArray());
    }
}

// ---------------------------------------------------------------- settings controls

/// A wrapping grid of choices; some can be locked until a level.
class ChoiceGrid : UiControl
{
    public string Title;
    public string[] Options;
    public int[] Levels;
    public int Level = 999;
    int sel;
    Rectangle[] cells = new Rectangle[0];
    public event EventHandler Changed;
    const int Cols = 5;

    public ChoiceGrid(string title, string[] options, int[] levels, int selected)
    {
        Title = title; Options = options; Levels = levels; sel = selected;
        int rows = (options.Length + Cols - 1) / Cols;
        Height = Theme.Px(32) + rows * Theme.Px(40) + (rows - 1) * Theme.Px(6);
    }

    public int Selected { get { return sel; } set { sel = value; Invalidate(); } }

    bool Locked(int i) { return Levels != null && i < Levels.Length && Levels[i] > Level; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Theme.Text(g, Title, Theme.Font(10f, true), new Rectangle(0, 0, Width - Theme.Px(4), Theme.Px(26)), Theme.Fg, 0, false);
        int gap = Theme.Px(6), top = Theme.Px(32), h = Theme.Px(40);
        float w = (Width - 1 - (Cols - 1) * gap) / (float)Cols;
        cells = new Rectangle[Options.Length];
        for (int i = 0; i < Options.Length; i++)
        {
            int col = i % Cols, row = i / Cols;
            Rectangle r = new Rectangle((int)(Width - 1 - (col + 1) * w - col * gap), top + row * (h + gap), (int)w, h);
            cells[i] = r;
            bool lk = Locked(i), hv = hover && r.Contains(mouse) && !lk;
            Theme.Fill(g, i == sel ? Theme.Accent : hv ? Theme.CardHover : Theme.Card, r, Theme.Px(8));
            string text = lk ? Options[i] + " · ليفل " + Levels[i] : Options[i];
            Color fg = i == sel ? Color.White : lk ? Color.FromArgb(128, 120, 114) : hv ? Theme.Fg : Theme.Sub;
            Theme.Text(g, text, Theme.Font(lk ? 8.5f : 9f, i == sel), r, fg, 1, false);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        for (int i = 0; i < cells.Length; i++)
            if (cells[i].Contains(e.Location) && i != sel && !Locked(i))
            {
                sel = i; Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
    }
}

/// The things the pet found, with the ones still missing as dark shapes.
class CollectionGrid : UiControl
{
    public Config Cfg;
    const int Cols = 4;

    public CollectionGrid(Config cfg)
    {
        Cfg = cfg;
        Cursor = Cursors.Default;
        int rows = (Collect.Count + Cols - 1) / Cols;
        Height = rows * Theme.Px(108) + (rows - 1) * Theme.Px(10);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        int gap = Theme.Px(10), h = Theme.Px(108);
        float w = (Width - 1 - (Cols - 1) * gap) / (float)Cols;
        for (int i = 0; i < Collect.Count; i++)
        {
            int col = i % Cols, row = i / Cols;
            Rectangle r = new Rectangle((int)(Width - 1 - (col + 1) * w - col * gap), row * (h + gap), (int)w, h);
            int n = Cfg.Found(i);
            Theme.Fill(g, Theme.Card, r, Theme.Px(12));
            int p = Theme.Px(6);
            Size sz = Collect.SizeOf(i, p);
            g.SmoothingMode = SmoothingMode.None;
            Collect.Draw(g, i, r.X + (r.Width - sz.Width) / 2, r.Y + Theme.Px(12) + (Theme.Px(42) - sz.Height) / 2, p, n == 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string name = n > 0 ? Collect.Names[i] + (n > 1 ? "  ×" + n : "") : "؟؟؟";
            Theme.Text(g, name, Theme.Font(9.5f, n > 0), new Rectangle(r.X, r.Y + Theme.Px(60), r.Width, Theme.Px(22)), n > 0 ? Theme.Fg : Theme.Sub, 1, false);
            Color rc = Collect.Rarity[i] >= 3 ? Theme.Yellow : Collect.Rarity[i] == 2 ? Theme.Accent : Theme.Sub;
            Theme.Text(g, Collect.RarityNames[Collect.Rarity[i]], Theme.Font(8.5f, false), new Rectangle(r.X, r.Y + Theme.Px(82), r.Width, Theme.Px(18)), rc, 1, false);
        }
    }
}

/// Weather status card on the Look page: a pixel icon, the temperature, where and when, and a refresh pill.
class WeatherCard : UiControl
{
    readonly PetForm pet;
    Rectangle btn;
    public event Action RefreshClicked;
    string stamp = "";
    int frame;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
    /// Grey placeholder text in an empty TextBox.
    public static void Cue(TextBox b, string text)
    {
        b.HandleCreated += (s, e) => { try { SendMessage(b.Handle, 0x1501, new IntPtr(1), text); } catch { } };
    }

    public WeatherCard(PetForm pet) { this.pet = pet; Height = Theme.Px(96); Cursor = Cursors.Default; }

    public void Tick()
    {
        frame++;
        string k = pet.Cfg.Weather + pet.WeatherKind + pet.WeatherTemp + pet.WeatherPlace + pet.WeatherErr + pet.WeatherBusy + (int)Ago().TotalMinutes;
        if (k != stamp || (pet.Cfg.Weather && (pet.WeatherKind == "rain" || pet.WeatherKind == "snow"))) { stamp = k; Invalidate(); }
    }

    /// keeps "5°" and "86%" in reading order inside right-to-left text
    static string Ltr(string s) { return "‭" + s + "‬"; }

    TimeSpan Ago() { return pet.WeatherAt == DateTime.MinValue ? TimeSpan.Zero : DateTime.Now - pet.WeatherAt; }

    static readonly string[] Sun = {
        "............", ".....YY.....", ".Y...YY...Y.", "..Y......Y..", "....YYYY....", "YY.YYYYYY.YY",
        "YY.YYYYYY.YY", "....YYYY....", "..Y......Y..", ".Y...YY...Y.", ".....YY.....", "............" };
    static readonly string[] Cloud = {
        "............", "............", "......Y.....", "...Y.YYY....", "....WWW.YY..", "...WWWWWY...",
        "..WWWWWWWW..", ".WWWWWWWWWW.", "WWWWWWWWWWWW", "WWWWWWWWWWWW", ".GGGGGGGGGG.", "............" };
    static readonly string[] Wet = {
        "....WWW.....", "...WWWWW....", "..WWWWWWWW..", ".WWWWWWWWWW.", "WWWWWWWWWWWW", ".GGGGGGGGGG.",
        "............", "............", "............", "............", "............", "............" };

    void DrawIcon(Graphics g, int ox, int oy, int c, string kind, bool dim)
    {
        string[] rows = kind == "sun" ? Sun : kind == "rain" || kind == "snow" ? Wet : Cloud;
        Func<char, Color> col = ch =>
        {
            Color k = ch == 'Y' ? Theme.Yellow : ch == 'W' ? Color.FromArgb(222, 226, 232) : ch == 'G' ? Color.FromArgb(146, 152, 164)
                : ch == 'B' ? Theme.Blue : Color.White;
            return dim ? Color.FromArgb(90, k) : k;
        };
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (rows[y][x] != '.') using (SolidBrush b = new SolidBrush(col(rows[y][x]))) g.FillRectangle(b, ox + x * c, oy + y * c, c, c);
        if (kind == "rain" || kind == "snow")
        {
            // falling drops / flakes under the cloud
            int[] xs = { 2, 5, 8, 10, 3, 7 };
            for (int i = 0; i < xs.Length; i++)
            {
                int yy = 6 + (frame + i * 3) % 6;
                using (SolidBrush b = new SolidBrush(col(kind == "rain" ? 'B' : 'S')))
                {
                    g.FillRectangle(b, ox + xs[i] * c, oy + yy * c, c, c);
                    if (kind == "snow") { g.FillRectangle(b, ox + (xs[i] - 1) * c + c / 2, oy + yy * c, c, c / 2); }
                }
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        bool on = pet.Cfg.Weather;
        string kind = pet.WeatherKind;
        Color tint = !on ? Theme.Card : kind == "sun" ? Color.FromArgb(58, 48, 30) : kind == "rain" ? Color.FromArgb(34, 42, 56)
            : kind == "snow" ? Color.FromArgb(44, 48, 56) : Color.FromArgb(44, 42, 42);
        Theme.Fill(g, tint, r, Theme.Px(12));

        int pad = Theme.Px(16), c = Math.Max(2, Theme.Px(5)), icon = 12 * c;
        g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.None;
        DrawIcon(g, Width - pad - icon, (Height - icon) / 2, c, on && kind != "" ? kind : "cloud", !on || kind == "");
        Prep(g);

        // refresh pill on the left
        int bw = Theme.Px(76), bh = Theme.Px(30);
        btn = Rectangle.Empty;
        if (on)
        {
            btn = new Rectangle(pad, (Height - bh) / 2, bw, bh);
            bool hv = hover && btn.Contains(mouse) && !pet.WeatherBusy;
            Theme.Fill(g, hv ? Theme.AccentHi : Theme.Border, btn, bh / 2f);
            Theme.Text(g, pet.WeatherBusy ? "عم يشيّك…" : "حدّث", Theme.Font(8.5f, true), btn, hv ? Color.White : Theme.Fg, 1, false);
        }

        int tx = (on ? btn.Right : pad) + Theme.Px(12);
        int tw = Width - pad - icon - Theme.Px(16) - tx;
        string big, line2, line3;
        Color c2 = Theme.Sub;
        if (!on) { big = "مطفي"; line2 = "شغّله من فوق ليعرف شو الطقس عندك"; line3 = "بيسأل wttr.in كل نص ساعة، وما بيبعت شي غير اسم المدينة"; }
        else if (kind == "")
        {
            big = pet.WeatherErr != "" ? "ما زبط" : "عم يشيّك…";
            line2 = pet.WeatherErr != "" ? pet.WeatherErr : "عم يسأل wttr.in";
            if (pet.WeatherErr != "") c2 = Theme.Red;
            line3 = pet.Cfg.WeatherCity != "" ? pet.Cfg.WeatherCity : "حسب الإنترنت";
        }
        else
        {
            string name = kind == "rain" ? "شتي" : kind == "snow" ? "تلج" : kind == "sun" ? "شمس" : "غيم";
            big = (pet.WeatherTemp > -100 ? Ltr(pet.WeatherTemp + "°") + "  " : "") + name;
            List<string> bits = new List<string>();
            if (pet.WeatherFeels > -100 && pet.WeatherFeels != pet.WeatherTemp) bits.Add("بتحس كأنها " + Ltr(pet.WeatherFeels + "°"));
            if (pet.WeatherHumidity >= 0) bits.Add("رطوبة " + Ltr(pet.WeatherHumidity + "%"));
            string wear = kind == "rain" ? "معه شمسية" : kind == "snow" ? "لابس طاقية صوف" : kind == "sun" && pet.WeatherTemp >= 30 ? "لابس نضارة" : "";
            if (wear != "") bits.Add(wear);
            line2 = string.Join("  ·  ", bits.ToArray());
            if (pet.WeatherErr != "") { line2 = pet.WeatherErr; c2 = Theme.Red; }
            TimeSpan a = Ago();
            string when = a.TotalMinutes < 1 ? "هلق" : a.TotalMinutes < 60 ? "قبل " + (int)a.TotalMinutes + " دقيقة" : "قبل " + (int)a.TotalHours + " ساعة";
            line3 = (pet.WeatherPlace != "" ? pet.WeatherPlace : pet.Cfg.WeatherCity != "" ? pet.Cfg.WeatherCity : "حسب الإنترنت") + "  ·  " + when;
        }
        Theme.Text(g, big, Theme.Font(14f, true), new Rectangle(tx, Theme.Px(10), tw, Theme.Px(30)), on ? Theme.Fg : Theme.Sub, 0, false);
        Theme.Text(g, line2, Theme.Font(9f, false), new Rectangle(tx, Theme.Px(42), tw, Theme.Px(20)), c2, 0, false);
        Theme.Text(g, line3, Theme.Font(8.5f, false), new Rectangle(tx, Theme.Px(64), tw, Theme.Px(20)), Theme.Sub, 0, false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = btn != Rectangle.Empty && btn.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || btn == Rectangle.Empty || !btn.Contains(e.Location) || pet.WeatherBusy) return;
        pet.WeatherBusy = true;   // shows "checking" until the fetch is done
        Invalidate();
        if (RefreshClicked != null) RefreshClicked();
    }
}
