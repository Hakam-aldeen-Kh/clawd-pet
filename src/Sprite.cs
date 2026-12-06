// Pixel-art renderer for Clawd: body, faces, skins, accessories and props.
using System;
using System.Drawing;

class Skin
{
    public string Name;
    public Color Body, Shade, Eye, Glint;
    public Skin(string n, Color body, Color shade, Color eye, Color glint) { Name = n; Body = body; Shade = shade; Eye = eye; Glint = glint; }
}

static class Skins
{
    public static readonly Skin[] All = {
        new Skin("كلاسيك", Color.FromArgb(217,119,87),  Color.FromArgb(178,88,60),   Color.FromArgb(28,24,22),   Color.FromArgb(255,236,224)),
        new Skin("وردي",   Color.FromArgb(236,130,172), Color.FromArgb(196,90,134),  Color.FromArgb(48,22,36),   Color.FromArgb(255,235,245)),
        new Skin("أزرق",   Color.FromArgb(98,158,232),  Color.FromArgb(62,116,190),  Color.FromArgb(16,26,48),   Color.FromArgb(230,242,255)),
        new Skin("أخضر",   Color.FromArgb(112,190,112), Color.FromArgb(70,146,82),   Color.FromArgb(18,40,22),   Color.FromArgb(236,255,236)),
        new Skin("ذهبي",   Color.FromArgb(234,188,72),  Color.FromArgb(194,146,40),  Color.FromArgb(52,36,10),   Color.FromArgb(255,248,220)),
        new Skin("شبح",    Color.FromArgb(226,229,236), Color.FromArgb(182,188,200), Color.FromArgb(58,60,82),   Color.FromArgb(255,255,255)),
        new Skin("ليلي",   Color.FromArgb(124,98,206),  Color.FromArgb(86,66,160),   Color.FromArgb(250,238,190),Color.FromArgb(255,255,255)),
        new Skin("بطيخ",   Color.FromArgb(236,86,96),   Color.FromArgb(78,158,72),   Color.FromArgb(30,24,22),   Color.FromArgb(255,214,214)),
        new Skin("قوس قزح", Color.FromArgb(236,96,96),  Color.FromArgb(190,70,70),   Color.FromArgb(28,24,22),   Color.FromArgb(255,255,255)),
        new Skin("نيون",   Color.FromArgb(255,70,190),  Color.FromArgb(40,220,250),  Color.FromArgb(255,255,255),Color.FromArgb(40,220,250)),
    };

    public const int Rainbow = 8, Neon = 9;

    /// Level needed to wear each skin (the first ones are free).
    public static readonly int[] Level = { 1, 1, 1, 1, 1, 1, 1, 5, 9, 13 };

    /// The skin's colours at this frame: the rainbow one cycles through the hues, the neon one pulses.
    public static Skin At(int i, int frame)
    {
        if (i < 0 || i >= All.Length) i = 0;
        if (i == Rainbow)
        {
            double h = (frame * 4) % 360;
            Skin b = All[i];
            return new Skin(b.Name, Hsv(h, 0.55, 0.96), Hsv(h, 0.62, 0.74), b.Eye, b.Glint);
        }
        if (i == Neon)
        {
            double t = 0.78 + 0.22 * Math.Sin(frame * 0.16);
            Skin b = All[i];
            return new Skin(b.Name, Scale(b.Body, t), Scale(b.Shade, 1.2 - t * 0.4), b.Eye, b.Glint);
        }
        return All[i];
    }

    static Color Scale(Color c, double t)
    {
        Func<int, int> f = v => Math.Max(0, Math.Min(255, (int)(v * t)));
        return Color.FromArgb(f(c.R), f(c.G), f(c.B));
    }

    public static Color Hsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }
}

class Pose
{
    public int Leg, ArmL, ArmR, Eyes, EyeDx, EyeDy, Mouth, BodyDx, Prop, PropFrame;
    public int Kick;   // 0 none, 1 wind-up (leg drawn back), 2 kick straight out, 3 high kick; towards FaceLeft
    public bool Sit, Dangle, FaceLeft, FreeEyes, Moving;

    public void Reset()
    {
        Leg = ArmL = ArmR = Eyes = EyeDx = EyeDy = Mouth = BodyDx = Prop = PropFrame = Kick = 0;
        Sit = Dangle = FaceLeft = Moving = false;
        FreeEyes = true;
    }
}

static class Sprite
{
    public static readonly string[] AccessoryNames = { "بلا", "قبعة", "نظارات", "تاج", "سماعات", "فيونكة", "كاب", "طاقية نوم", "شنب", "سكارف", "عباية", "فانوس", "طاقية صوف" };
    /// Level needed to wear each accessory.
    public static readonly int[] AccessoryLevel = { 1, 1, 1, 1, 1, 1, 1, 1, 7, 11, 15, 1, 1 };
    /// How far each accessory reaches above the head, in cells.
    public static readonly int[] AccessoryTop = { 0, 4, 0, 2, 1, 2, 2, 4, 0, 0, 0, 4, 3 };
    public const int AccMustache = 8, AccScarf = 9, AccCape = 10, AccLantern = 11, AccBeanie = 12;

    public const int EyeOpen = 0, EyeClosed = 1, EyeHappy = 2, EyeDizzy = 3, EyeSad = 4, EyeHeart = 5, EyeWide = 6;
    public const int MouthNone = 0, MouthO = 1, MouthSmile = 2, MouthSmall = 3;
    public const int PropNone = 0, PropLaptop = 1, PropBook = 2, PropCookie = 3, PropBalls = 4, PropMug = 5, PropPlane = 6, PropUmbrella = 7, PropHookah = 8;

    static Graphics G;
    static float X0, Y0;
    static int S;

    static bool Mir;   // draw mirrored (a prop on the left side instead of the right)

    static void F(Color c, double cx, double cy, double w, double h)
    {
        if (Mir) cx = 12 - cx - w;
        int x = (int)Math.Round(X0 + cx * S), y = (int)Math.Round(Y0 + cy * S);
        int x2 = (int)Math.Round(X0 + (cx + w) * S), y2 = (int)Math.Round(Y0 + (cy + h) * S);
        if (x2 <= x) x2 = x + 1;
        if (y2 <= y) y2 = y + 1;
        using (SolidBrush b = new SolidBrush(c)) G.FillRectangle(b, x, y, x2 - x, y2 - y);
    }

    /// Draws the 12x8-cell pet with its top-left at (ox, oy); accessories go above, props in front.
    public static void Draw(Graphics g, int ox, int oy, int cell, Pose p, Skin sk, int acc, int frame)
    {
        G = g; S = cell;
        X0 = ox + p.BodyDx * cell;
        Y0 = oy + (p.Sit ? 2 * cell : 0) - (p.Dangle ? cell : 0);

        if (acc == AccCape) DrawCape(p, frame);

        // legs
        if (!p.Sit)
        {
            int[] legs = { 2, 4, 7, 9 };
            // the leg on the side it kicks to is drawn separately below
            int kickLeg = p.Kick > 0 ? (p.FaceLeft ? 0 : 3) : -1;
            for (int i = 0; i < 4; i++)
            {
                if (i == kickLeg) continue;
                double len = p.Dangle ? 3 : 2;
                if (p.Leg == 1 && (i == 0 || i == 2)) len = 1;
                if (p.Leg == 2 && (i == 1 || i == 3)) len = 1;
                if (p.Dangle && (frame / 4 + i) % 2 == 0) len = 2;
                F(sk.Body, legs[i], 6, 1, len);
            }
        }

        if (p.Kick > 0 && !p.Sit) DrawKickLeg(sk, p);

        // torso + arms
        F(sk.Body, 2, 0, 8, 6);
        F(sk.Shade, 2, 5, 8, 1);
        F(sk.Body, 0, 3 + p.ArmL, 2, 2);
        F(sk.Body, 10, 3 + p.ArmR, 2, 2);

        // face
        int e1 = 3 + p.EyeDx, e2 = 8 + p.EyeDx;
        double ey = 1 + p.EyeDy;
        foreach (int e in new int[] { e1, e2 }) DrawEye(sk, p.Eyes, e, ey, e == e1);
        switch (p.Mouth)
        {
            case MouthO: F(sk.Eye, 5, 3.5, 2, 1); break;
            case MouthSmile: F(sk.Eye, 5, 3.75, 2, 0.5); F(sk.Eye, 4.5, 3.25, 0.5, 0.5); F(sk.Eye, 7, 3.25, 0.5, 0.5); break;
            case MouthSmall: F(sk.Eye, 5.5, 3.5, 1, 0.75); break;
        }

        DrawAccessory(sk, acc, p, e1, e2, frame);
        DrawProp(sk, p, frame);
    }

    /// The kicking leg (cells are drawn for a kick to the right and mirrored for the left; the foot is the darker tip).
    static void DrawKickLeg(Skin sk, Pose p)
    {
        bool left = p.FaceLeft;
        Action<Color, double, double, double, double> K = (c, x, y, w, h) => F(c, left ? 12 - x - w : x, y, w, h);
        switch (p.Kick)
        {
            case 1:   // wind-up: knee pulled up, foot tucked behind
                K(sk.Body, 9, 6, 1, 1);
                K(sk.Body, 8, 7, 2, 1);
                K(sk.Shade, 8, 7, 1, 1);
                break;
            case 2:   // kick: the leg straight out at hip height
                K(sk.Body, 9, 6, 1, 1);
                K(sk.Body, 10, 6, 3, 1);
                K(sk.Shade, 13, 5.5, 1, 2);
                break;
            default:  // high kick: the leg swung up and out
                K(sk.Body, 9, 6, 1, 1);
                K(sk.Body, 10, 5.5, 2, 1);
                K(sk.Body, 12, 4, 1, 2.5);
                K(sk.Shade, 12, 3, 2, 1);
                break;
        }
    }

    static void DrawEye(Skin sk, int mode, int e, double ey, bool left)
    {
        switch (mode)
        {
            case EyeOpen:
            case EyeWide:
                F(sk.Eye, e, ey, 1, 2);
                F(sk.Glint, e, ey, 0.5, 0.5);
                if (mode == EyeWide) F(sk.Eye, e - 0.25, ey - 0.25, 1.5, 0.25);
                break;
            case EyeClosed:
                F(sk.Eye, e - 0.25, ey + 1.25, 1.5, 0.5);
                break;
            case EyeHappy:
                F(sk.Eye, e - 0.5, ey + 1, 0.5, 0.5);
                F(sk.Eye, e, ey + 0.5, 1, 0.5);
                F(sk.Eye, e + 1, ey + 1, 0.5, 0.5);
                break;
            case EyeDizzy:
                F(sk.Eye, e - 0.5, ey, 0.5, 0.5); F(sk.Eye, e + 1, ey, 0.5, 0.5);
                F(sk.Eye, e + 0.25, ey + 0.75, 0.5, 0.5);
                F(sk.Eye, e - 0.5, ey + 1.5, 0.5, 0.5); F(sk.Eye, e + 1, ey + 1.5, 0.5, 0.5);
                break;
            case EyeSad:
                F(sk.Eye, e, ey + 1, 1, 1);
                F(sk.Eye, left ? e + 0.75 : e - 0.25, ey + 0.25, 0.5, 0.5);
                break;
            case EyeHeart:
                {
                    Color r = Color.FromArgb(232, 64, 92);
                    F(r, e - 0.5, ey + 0.25, 0.75, 0.5); F(r, e + 0.75, ey + 0.25, 0.75, 0.5);
                    F(r, e - 0.5, ey + 0.75, 2, 0.5);
                    F(r, e, ey + 1.25, 1, 0.5);
                    break;
                }
        }
    }

    static void DrawAccessory(Skin sk, int acc, Pose p, int e1, int e2, int frame)
    {
        switch (acc)
        {
            case 1: // party hat
                {
                    Color a = Color.FromArgb(232, 82, 96), b = Color.FromArgb(246, 204, 72);
                    F(a, 4, -1, 4, 1); F(b, 4.5, -2, 3, 1); F(a, 5, -3, 2, 1);
                    F(Color.FromArgb(255, 246, 214), 5.5, -4, 1, 1);
                    break;
                }
            case 2: // sunglasses
                {
                    Color k = Color.FromArgb(22, 22, 28), w = Color.FromArgb(150, 170, 200);
                    F(k, e1 - 0.75, 0.75, 2.5, 1.75); F(k, e2 - 0.75, 0.75, 2.5, 1.75);
                    F(k, e1 + 1.75, 1, e2 - e1 - 2.5, 0.5);
                    F(w, e1 - 0.25, 1, 0.5, 0.5); F(w, e2 - 0.25, 1, 0.5, 0.5);
                    break;
                }
            case 3: // crown
                {
                    Color gd = Color.FromArgb(246, 198, 64), dk = Color.FromArgb(204, 150, 36);
                    F(gd, 3, -1, 6, 1); F(dk, 3, -0.25, 6, 0.25);
                    F(gd, 3, -2, 1, 1); F(gd, 5.5, -2, 1, 1); F(gd, 8, -2, 1, 1);
                    F(Color.FromArgb(220, 60, 80), 5.5, -0.75, 1, 0.5);
                    break;
                }
            case 4: // headphones
                {
                    Color band = Color.FromArgb(52, 52, 62), cup = Color.FromArgb(92, 164, 232);
                    F(band, 2.5, -1, 7, 0.75);
                    F(band, 1.75, -0.5, 0.75, 1.5); F(band, 9.5, -0.5, 0.75, 1.5);
                    F(cup, 1.25, 0.75, 1.25, 2); F(cup, 9.5, 0.75, 1.25, 2);
                    break;
                }
            case 5: // bow
                {
                    Color pk = Color.FromArgb(240, 112, 164), dk = Color.FromArgb(196, 70, 124);
                    F(pk, 6.5, -1.5, 1.25, 1.5); F(pk, 8.25, -1.5, 1.25, 1.5);
                    F(dk, 7.75, -1.25, 0.5, 1);
                    break;
                }
            case 6: // cap
                {
                    Color c = Color.FromArgb(70, 120, 212), d = Color.FromArgb(46, 86, 170);
                    F(c, 2.5, -1, 7, 1); F(c, 3.5, -1.75, 5, 0.75);
                    F(d, p.FaceLeft ? 0.5 : 9.5, -0.5, 2, 0.5);
                    F(Color.White, 5.75, -1.5, 0.5, 0.5);
                    break;
                }
            case AccMustache:
                {
                    Color m = Color.FromArgb(70, 44, 30);
                    // a thick handlebar under the eyes, curling up at both ends
                    F(m, 4.25, 3, 3.5, 0.75);
                    F(m, 5.5, 2.75, 1, 0.25);
                    F(m, 3.5, 2.75, 0.75, 0.75); F(m, 7.75, 2.75, 0.75, 0.75);
                    F(m, 3, 2.25, 0.5, 0.75); F(m, 8.5, 2.25, 0.5, 0.75);
                    break;
                }
            case AccScarf:
                {
                    Color a = Color.FromArgb(222, 70, 74), b = Color.FromArgb(250, 236, 220);
                    F(a, 2, 4.25, 8, 0.75);
                    for (int i = 0; i < 4; i++) F(b, 2.5 + i * 2, 4.25, 0.5, 0.75);
                    if (p.Moving || p.Dangle)
                    {
                        double fl = (frame / 3) % 2 * 0.5;
                        if (p.FaceLeft) { F(a, 10, 4 + fl, 2.25, 0.5); F(b, 11.5, 4 + fl, 0.5, 0.5); }
                        else { F(a, -0.25, 4 + fl, 2.25, 0.5); F(b, 0, 4 + fl, 0.5, 0.5); }
                    }
                    else { F(a, 8, 5, 0.75, 2); F(b, 8, 6.5, 0.75, 0.5); }
                    break;
                }
            case AccCape: // the cape itself is drawn behind the body; this is its golden clasp
                F(Color.FromArgb(246, 198, 64), 5.75, 4.5, 0.5, 0.5);
                break;
            case AccLantern: // Ramadan lantern floating by the head, with a flickering light
                {
                    Color gd = Color.FromArgb(214, 162, 46), dk = Color.FromArgb(150, 104, 30);
                    Color glow = (frame / 4) % 3 == 0 ? Color.FromArgb(255, 236, 150) : Color.FromArgb(255, 206, 90);
                    double lx = p.FaceLeft ? -2.5 : 10.5;
                    F(dk, lx + 0.85, -4.5, 0.3, 0.75);
                    F(gd, lx + 0.25, -3.75, 1.5, 0.5);
                    F(gd, lx, -3.25, 2, 0.5);
                    F(glow, lx, -2.75, 2, 2.25);
                    F(gd, lx + 0.85, -2.75, 0.3, 2.25);
                    F(gd, lx, -0.5, 2, 0.5);
                    F(dk, lx + 0.5, 0, 1, 0.5);
                    break;
                }
            case AccBeanie:
                {
                    Color c = Color.FromArgb(70, 140, 110), w = Color.FromArgb(246, 244, 236);
                    F(c, 3, -1.75, 6, 1); F(c, 4, -2.25, 4, 0.5);
                    F(w, 2.5, -0.75, 7, 0.75);
                    F(w, 3.5, -1.5, 0.5, 0.5); F(w, 5.5, -1.5, 0.5, 0.5); F(w, 7.5, -1.5, 0.5, 0.5);
                    F(w, 5.5, -3, 1, 0.75);
                    break;
                }
            case 7: // night cap, drooping to the side with a pom-pom
                {
                    Color c = Color.FromArgb(84, 104, 196), d = Color.FromArgb(62, 78, 160), w = Color.FromArgb(246, 246, 250);
                    F(w, 2.5, -0.75, 7, 0.75);
                    F(c, 3, -1.75, 6, 1); F(d, 3, -1.75, 6, 0.25);
                    F(c, 4.5, -2.75, 4.5, 1);
                    F(c, 7, -3.5, 3, 0.75);
                    F(c, 9.5, -3, 1, 1);
                    F(w, 10, -2.25, 1.25, 1.25);
                    break;
                }
        }
    }

    /// A red cape behind the body; it streams out behind while walking.
    static void DrawCape(Pose p, int frame)
    {
        Color c = Color.FromArgb(214, 52, 64), d = Color.FromArgb(160, 32, 46);
        if (p.Moving || p.Dangle)
        {
            double fl = (frame / 3) % 2 * 0.5;
            if (p.FaceLeft) { F(c, 9.5, 0.75, 2.5 + fl, 4.5); F(d, 11.5 + fl, 1.25, 0.75, 3.75); }
            else { F(c, 0 - fl, 0.75, 2.5 + fl, 4.5); F(d, -0.25 - fl, 1.25, 0.75, 3.75); }
        }
        else if (!p.Sit)
        {
            F(c, 1.75, 1, 8.5, 6.5);
            F(d, 1.75, 7.25, 8.5, 0.25);
        }
    }

    static void DrawProp(Skin sk, Pose p, int frame)
    {
        switch (p.Prop)
        {
            case PropLaptop:
                {
                    F(Color.FromArgb(72, 74, 86), 3, 3, 6, 3.5);
                    F(Color.FromArgb(96, 98, 112), 3, 3, 6, 0.5);
                    F(Color.FromArgb(217, 119, 87), 5.5, 4.25, 1, 1);
                    F(Color.FromArgb(160, 162, 172), 2, 6.5, 8, 0.75);
                    bool a = p.PropFrame % 2 == 0;
                    F(sk.Body, a ? 2.5 : 3.25, 6, 1, 0.5);
                    F(sk.Body, a ? 8.25 : 7.5, 6, 1, 0.5);
                    break;
                }
            case PropBook:
                {
                    Color cover = Color.FromArgb(150, 84, 52), page = Color.FromArgb(246, 240, 226), line = Color.FromArgb(186, 174, 150);
                    F(cover, 2.5, 3, 7, 3);
                    F(page, 3, 3.25, 2.75, 2.5); F(page, 6.25, 3.25, 2.75, 2.5);
                    for (int i = 0; i < 3; i++) { F(line, 3.4, 3.75 + 0.6 * i, 2, 0.25); F(line, 6.6, 3.75 + 0.6 * i, 2, 0.25); }
                    if (p.PropFrame % 40 < 6) F(page, 5.5, 2.75, 0.75, 3);
                    break;
                }
            case PropCookie:
                {
                    Color c = Color.FromArgb(200, 144, 82), chip = Color.FromArgb(92, 56, 30);
                    double cx = 9.5, cy = 2;
                    int bite = p.PropFrame;
                    if (bite == 0) { F(c, cx, cy, 2, 2); F(chip, cx + 0.5, cy + 0.5, 0.5, 0.5); F(chip, cx + 1.25, cy + 1.25, 0.5, 0.5); }
                    else if (bite == 1) { F(c, cx + 0.75, cy, 1.25, 2); F(c, cx, cy + 0.75, 0.75, 1.25); F(chip, cx + 1.25, cy + 1.25, 0.5, 0.5); }
                    else if (bite == 2) { F(c, cx + 0.75, cy + 0.75, 1.25, 1.25); F(chip, cx + 1.25, cy + 1.25, 0.5, 0.5); }
                    break;
                }
            case PropMug:
                {
                    Color mug = Color.FromArgb(244, 242, 236), shade = Color.FromArgb(206, 202, 194), coffee = Color.FromArgb(110, 66, 40);
                    double mx = 9.75, my = 1.5;
                    F(mug, mx, my, 2, 2.25);
                    F(shade, mx, my + 1.75, 2, 0.5);
                    F(coffee, mx + 0.25, my, 1.5, 0.5);
                    F(mug, mx + 2, my + 0.5, 0.5, 1.25);
                    F(Color.FromArgb(217, 119, 87), mx + 0.75, my + 0.9, 0.5, 0.5);
                    break;
                }
            case PropPlane: // folding a paper plane
                {
                    Color w = Color.FromArgb(250, 250, 246), sh = Color.FromArgb(196, 200, 210);
                    int st = Math.Min(2, p.PropFrame);
                    if (st == 0) { F(w, 3.5, 3, 5, 3); F(sh, 3.5, 5.75, 5, 0.25); }
                    else if (st == 1) { F(w, 4, 3, 4, 2.5); F(sh, 5.75, 3, 0.5, 2.5); }
                    else { F(w, 3.5, 3.75, 5, 1); F(w, 4.5, 3.25, 3, 0.5); F(sh, 3.5, 4.5, 5, 0.25); }
                    break;
                }
            case PropUmbrella:
                {
                    Color a = Color.FromArgb(66, 128, 220), b = Color.FromArgb(250, 210, 70), pole = Color.FromArgb(70, 66, 70);
                    F(pole, 10.75, -3, 0.35, 7);
                    F(pole, 10.25, 3.75, 0.5, 0.35);
                    for (int i = 0; i < 6; i++) F(i % 2 == 0 ? a : b, 0.5 + i * 2, -3.25, 2, 1);
                    F(a, 1.5, -4, 9, 0.75);
                    F(b, 4, -4.5, 4, 0.5);
                    F(pole, 5.75, -5, 0.5, 0.5);
                    break;
                }
            case PropHookah: // a hookah on the floor to the right, its hose running to the pet's mouth (PropFrame 1 = bubbling)
                {
                    Mir = p.FaceLeft;            // FaceLeft puts the hookah on the left
                    double gy = p.Sit ? 6 : 8;   // the floor, in this pose's cells
                    Color glass = Color.FromArgb(168, 214, 232), water = Color.FromArgb(104, 170, 208), metal = Color.FromArgb(120, 122, 134);
                    Color gold = Color.FromArgb(226, 176, 64), clay = Color.FromArgb(188, 98, 62);
                    Color hoseA = Color.FromArgb(176, 44, 66), hoseB = Color.FromArgb(232, 190, 90);
                    // glass base with water, and a gold collar
                    F(glass, 13, gy - 4, 4, 4);
                    F(water, 13, gy - 2.25, 4, 2.25);
                    F(Color.FromArgb(240, 248, 252), 13.5, gy - 3.5, 0.5, 1.5);
                    F(gold, 13.5, gy - 4.5, 3, 0.5);
                    if (p.PropFrame == 1)
                        for (int i = 0; i < 3; i++)
                        {
                            double ph = ((frame * 2 + i * 7) % 20) / 20.0;
                            F(Color.FromArgb(226, 242, 250), 13.75 + i, gy - 0.75 - ph * 3, 0.5, 0.5);
                        }
                    // stem, tray, clay bowl, foil and glowing coal
                    F(metal, 14.5, gy - 7.5, 1, 3);
                    F(gold, 14.25, gy - 6, 1.5, 0.5);
                    F(gold, 13.25, gy - 8, 3.5, 0.5);
                    F(clay, 14, gy - 9.25, 2, 1.25);
                    F(clay, 13.5, gy - 9.75, 3, 0.5);
                    F(Color.FromArgb(190, 192, 198), 13.75, gy - 10.25, 2.5, 0.5);
                    bool fl = (frame / 6) % 2 == 0;
                    F(fl ? Color.FromArgb(255, 150, 48) : Color.FromArgb(226, 84, 40), 14.25, gy - 10.5, 1, 0.5);
                    F(fl ? Color.FromArgb(226, 84, 40) : Color.FromArgb(255, 150, 48), 15.25, gy - 10.5, 1, 0.5);
                    // striped hose: out of the base, over to the cheek, a gold mouthpiece at the mouth
                    double hy = gy - 3.25, my = 4;
                    int n = 0;
                    for (double hx = 11.5; hx < 13; hx += 0.5, n++) F(n % 2 == 0 ? hoseA : hoseB, hx, hy, 0.5, 0.5);
                    for (double vy = Math.Min(hy, my); vy <= Math.Max(hy, my); vy += 0.5, n++) F(n % 2 == 0 ? hoseA : hoseB, 11.5, vy, 0.5, 0.5);
                    for (double hx = 11; hx >= 7.5; hx -= 0.5, n++) F(n % 2 == 0 ? hoseA : hoseB, hx, my, 0.5, 0.5);
                    F(gold, 7, 3.75, 0.75, 1);
                    Mir = false;
                    break;
                }
            case PropBalls:
                {
                    Color[] cs = { Color.FromArgb(232, 82, 96), Color.FromArgb(92, 164, 232), Color.FromArgb(120, 200, 110) };
                    for (int i = 0; i < 3; i++)
                    {
                        double t = ((frame + i * 9) % 27) / 27.0 * Math.PI * 2;
                        F(cs[i], 5.5 + 5 * Math.Cos(t), -2.5 - 2.5 * Math.Sin(t), 1, 1);
                    }
                    break;
                }
        }
    }

    /// Small icon (tray / window) with an optional status dot.
    public static Icon MakeIcon(Skin sk, int acc, Color dot)
    {
        using (Bitmap b = new Bitmap(32, 32))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                Pose p = new Pose(); p.Reset();
                Draw(g, 4, acc == 0 ? 10 : 13, 2, p, sk, acc, 0);
                if (dot != Color.Empty)
                    using (SolidBrush db = new SolidBrush(dot))
                    using (SolidBrush ob = new SolidBrush(Color.FromArgb(24, 22, 20)))
                    {
                        g.FillRectangle(ob, 20, 0, 12, 12);
                        g.FillRectangle(db, 22, 2, 8, 8);
                    }
            }
            return Icon.FromHandle(b.GetHicon());
        }
    }
}
