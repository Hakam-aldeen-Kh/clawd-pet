// Dark theme + small custom-drawn controls used by the settings window and menus.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(24, 22, 21);
    public static readonly Color Side = Color.FromArgb(32, 30, 28);
    public static readonly Color Card = Color.FromArgb(40, 37, 35);
    public static readonly Color CardHover = Color.FromArgb(50, 46, 43);
    public static readonly Color Border = Color.FromArgb(64, 59, 55);
    public static readonly Color Fg = Color.FromArgb(240, 236, 230);
    public static readonly Color Sub = Color.FromArgb(160, 151, 142);
    public static readonly Color Accent = Color.FromArgb(217, 119, 87);
    public static readonly Color AccentHi = Color.FromArgb(232, 140, 108);
    public static readonly Color Green = Color.FromArgb(98, 192, 112);
    public static readonly Color Red = Color.FromArgb(234, 96, 96);
    public static readonly Color Yellow = Color.FromArgb(240, 192, 72);
    public static readonly Color Blue = Color.FromArgb(96, 160, 232);

    public static float K = 1f;
    public static int Px(float v) { return (int)Math.Round(v * K); }

    static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
    public static Font Font(float pt, bool bold)
    {
        string key = pt + (bold ? "b" : "r");
        Font f;
        if (!fonts.TryGetValue(key, out f)) { f = new Font("Segoe UI", pt, bold ? FontStyle.Bold : FontStyle.Regular); fonts[key] = f; }
        return f;
    }

    static Font mono;
    public static Font MonoFont() { if (mono == null) mono = new Font("Consolas", 8.5f); return mono; }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, Color c, RectangleF r, float rad)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Round(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        g.SmoothingMode = old;
    }

    public static void Stroke(Graphics g, Color c, RectangleF r, float rad, float w)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Round(r, rad)) using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p);
        g.SmoothingMode = old;
    }

    public static bool HasArabic(string s)
    {
        if (s == null) return false;
        foreach (char c in s) if (c >= 0x0600 && c <= 0x06FF) return true;
        return false;
    }

    /// align: 0 right, 1 center, 2 left
    public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, int align, bool wrap)
    {
        if (string.IsNullOrEmpty(s)) return;
        TextFormatFlags fl = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        fl |= wrap ? TextFormatFlags.WordBreak : (TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (HasArabic(s)) fl |= TextFormatFlags.RightToLeft;
        fl |= align == 0 ? TextFormatFlags.Right : align == 1 ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
        TextRenderer.DrawText(g, s, f, r, c, fl);
    }

    public static Size Measure(Graphics g, string s, Font f)
    {
        TextFormatFlags fl = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        if (HasArabic(s)) fl |= TextFormatFlags.RightToLeft;
        return TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), fl);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    public static void DarkTitle(IntPtr h)
    {
        try { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); } catch { }
        try { int corner = 2; DwmSetWindowAttribute(h, 33, ref corner, 4); } catch { }
    }
}

class UiControl : Control
{
    protected bool hover;
    protected Point mouse;

    public UiControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); mouse = e.Location; Invalidate(); }

    protected static void Prep(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
    }
}

/// A card row with a title (+ optional hint), an on/off switch and an optional "try" pill.
class ToggleRow : UiControl
{
    public string Title, Hint, TryText;
    bool on;
    Rectangle sw, tryR;
    public event EventHandler Changed, TryClicked;

    public ToggleRow(string title, string hint, bool value)
    {
        Title = title; Hint = hint; on = value;
        Height = Theme.Px(hint == null ? 46 : 60);
    }

    public bool Checked { get { return on; } set { on = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, hover ? Theme.CardHover : Theme.Card, r, Theme.Px(10));

        int pad = Theme.Px(14);
        int sh = Theme.Px(22), swW = Theme.Px(40);
        sw = new Rectangle(pad, (Height - sh) / 2, swW, sh);
        Theme.Fill(g, on ? Theme.Accent : Theme.Border, sw, sh / 2f);
        int k = sh - Theme.Px(6);
        Rectangle knob = new Rectangle(on ? sw.Right - k - Theme.Px(3) : sw.X + Theme.Px(3), sw.Y + Theme.Px(3), k, k);
        Theme.Fill(g, Color.White, knob, k / 2f);

        int textLeft = sw.Right + Theme.Px(12);
        tryR = Rectangle.Empty;
        if (TryText != null)
        {
            int tw = Theme.Px(58), th = Theme.Px(26);
            tryR = new Rectangle(textLeft, (Height - th) / 2, tw, th);
            bool hv = hover && tryR.Contains(mouse);
            Theme.Fill(g, hv ? Theme.AccentHi : Theme.Border, tryR, th / 2f);
            Theme.Text(g, TryText, Theme.Font(8.5f, true), tryR, hv ? Color.White : Theme.Fg, 1, false);
            textLeft = tryR.Right + Theme.Px(10);
        }

        Rectangle tr = new Rectangle(textLeft, 0, Width - pad - textLeft, Height);
        if (Hint == null) Theme.Text(g, Title, Theme.Font(10f, false), tr, Theme.Fg, 0, false);
        else
        {
            Theme.Text(g, Title, Theme.Font(10f, false), new Rectangle(tr.X, Theme.Px(8), tr.Width, Theme.Px(24)), Theme.Fg, 0, false);
            Theme.Text(g, Hint, Theme.Font(8.5f, false), new Rectangle(tr.X, Theme.Px(31), tr.Width, Theme.Px(20)), Theme.Sub, 0, false);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (tryR != Rectangle.Empty && tryR.Contains(e.Location)) { if (TryClicked != null) TryClicked(this, EventArgs.Empty); return; }
        on = !on;
        Invalidate();
        if (Changed != null) Changed(this, EventArgs.Empty);
    }
}

/// Title + a pill-shaped segmented selector (options laid out right-to-left).
class SegmentRow : UiControl
{
    public string Title;
    public string[] Options;
    int sel;
    Rectangle[] seg = new Rectangle[0];
    public event EventHandler Changed;

    public SegmentRow(string title, string[] options, int selected)
    {
        Title = title; Options = options; sel = selected;
        Height = Theme.Px(title == null ? 40 : 70);
    }

    public int Selected { get { return sel; } set { sel = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        int top = 0;
        if (Title != null)
        {
            Theme.Text(g, Title, Theme.Font(10f, true), new Rectangle(0, 0, Width - Theme.Px(4), Theme.Px(26)), Theme.Fg, 0, false);
            top = Theme.Px(30);
        }
        Rectangle box = new Rectangle(0, top, Width - 1, Height - top - 1);
        Theme.Fill(g, Theme.Card, box, Theme.Px(10));
        int n = Options.Length, inset = Theme.Px(4);
        float w = (box.Width - 2f * inset) / n;
        seg = new Rectangle[n];
        for (int i = 0; i < n; i++)
        {
            int x = (int)(box.Right - inset - (i + 1) * w);
            Rectangle r = new Rectangle(x, box.Y + inset, (int)w, box.Height - 2 * inset);
            seg[i] = r;
            bool hv = hover && r.Contains(mouse);
            if (i == sel) Theme.Fill(g, Theme.Accent, r, Theme.Px(7));
            else if (hv) Theme.Fill(g, Theme.CardHover, r, Theme.Px(7));
            Theme.Text(g, Options[i], Theme.Font(9f, i == sel), r, i == sel ? Color.White : (hv ? Theme.Fg : Theme.Sub), 1, false);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        for (int i = 0; i < seg.Length; i++)
            if (seg[i].Contains(e.Location) && i != sel)
            {
                sel = i; Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
    }
}

/// Skin colour picker with tiny pixel faces.
class SwatchRow : UiControl
{
    public string Title;
    int sel;
    Rectangle[] sw = new Rectangle[0];
    public event EventHandler Changed;

    public int Level = 999;
    public SwatchRow(string title, int selected) { Title = title; sel = selected; Height = Theme.Px(96); }
    bool Locked(int i) { return Skins.Level[i] > Level; }
    public int Selected { get { return sel; } set { sel = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Theme.Text(g, Title + "  ·  " + Skins.All[sel].Name, Theme.Font(10f, true), new Rectangle(0, 0, Width - Theme.Px(4), Theme.Px(26)), Theme.Fg, 0, false);
        int n = Skins.All.Length, gap = Theme.Px(8), top = Theme.Px(34);
        int size = Math.Min(Theme.Px(52), (Width - 1 - (n - 1) * gap) / n);
        sw = new Rectangle[n];
        for (int i = 0; i < n; i++)
        {
            Rectangle r = new Rectangle(Width - (i + 1) * size - i * gap - 1, top, size, size);
            sw[i] = r;
            bool hv = hover && r.Contains(mouse);
            Theme.Fill(g, i == sel ? Theme.CardHover : (hv ? Theme.CardHover : Theme.Card), r, Theme.Px(10));
            if (i == sel) Theme.Stroke(g, Theme.Accent, new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), Theme.Px(10), Theme.Px(2));
            // mini pixel face
            g.SmoothingMode = SmoothingMode.None;
            Skin s = Skins.All[i];
            int c = Math.Max(2, size / 14);
            int ox = r.X + (r.Width - 12 * c) / 2, oy = r.Y + (r.Height - 8 * c) / 2;
            Pose p = new Pose(); p.Reset();
            Sprite.Draw(g, ox, oy, c, p, Skins.At(i, 40), 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Locked(i))
            {
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(170, Theme.Card))) g.FillRectangle(dim, r);
                Theme.Text(g, "ليفل " + Skins.Level[i], Theme.Font(8f, true), r, Theme.Fg, 1, false);
            }
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        for (int i = 0; i < sw.Length; i++)
            if (sw[i].Contains(e.Location) && !Locked(i)) { sel = i; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
    }
}

class FlatButton : UiControl
{
    public bool Primary;
    public Color? Tint;
    public FlatButton(string text, bool primary) { Text = text; Primary = primary; Height = Theme.Px(36); }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Color c = Tint.HasValue ? Tint.Value : Primary ? (hover ? Theme.AccentHi : Theme.Accent) : (hover ? Theme.CardHover : Theme.Card);
        if (Tint.HasValue && hover) c = ControlPaint.Light(c, 0.2f);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, c, r, Theme.Px(9));
        if (!Primary && !Tint.HasValue) Theme.Stroke(g, Theme.Border, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Theme.Px(9), 1);
        Theme.Text(g, Text, Theme.Font(9.5f, true), r, Primary || Tint.HasValue ? Color.White : Theme.Fg, 1, false);
    }
}

class MeterRow : UiControl
{
    public string Title;
    public double Value;
    public Color Bar;
    public MeterRow(string title, Color bar) { Title = title; Bar = bar; Height = Theme.Px(46); Cursor = Cursors.Default; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Theme.Text(g, Title, Theme.Font(9.5f, false), new Rectangle(0, 0, Width, Theme.Px(22)), Theme.Fg, 0, false);
        Theme.Text(g, ((int)Math.Round(Value)) + "%", Theme.Font(9f, true), new Rectangle(0, 0, Width, Theme.Px(22)), Theme.Sub, 2, false);
        Rectangle track = new Rectangle(0, Theme.Px(28), Width - 1, Theme.Px(10));
        Theme.Fill(g, Theme.Card, track, track.Height / 2f);
        int w = (int)(track.Width * Math.Max(0, Math.Min(100, Value)) / 100.0);
        if (w > track.Height) Theme.Fill(g, Bar, new Rectangle(track.Right - w, track.Y, w, track.Height), track.Height / 2f);
    }
}

class StatTile : UiControl
{
    public string Label, Value;
    public Color Tint;
    public StatTile(string label, Color tint) { Label = label; Tint = tint; Value = "0"; Height = Theme.Px(78); Cursor = Cursors.Default; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Card, r, Theme.Px(12));
        Theme.Fill(g, Tint, new Rectangle(Width - Theme.Px(6), Theme.Px(14), Theme.Px(3), Height - Theme.Px(28)), 1.5f);
        int pad = Theme.Px(16);
        Theme.Text(g, Value, Theme.Font(18f, true), new Rectangle(pad, Theme.Px(6), Width - 2 * pad, Theme.Px(40)), Theme.Fg, 0, false);
        Theme.Text(g, Label, Theme.Font(9f, false), new Rectangle(pad, Theme.Px(46), Width - 2 * pad, Theme.Px(22)), Theme.Sub, 0, false);
    }
}

class NavButton : UiControl
{
    public bool Selected;
    public string Glyph;
    public NavButton(string text, string glyph) { Text = text; Glyph = glyph; Height = Theme.Px(42); BackColor = Theme.Side; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(Theme.Px(10), Theme.Px(3), Width - Theme.Px(20), Height - Theme.Px(6));
        if (Selected) Theme.Fill(g, Theme.Card, r, Theme.Px(9));
        else if (hover) Theme.Fill(g, Color.FromArgb(38, 35, 33), r, Theme.Px(9));
        if (Selected) Theme.Fill(g, Theme.Accent, new Rectangle(r.Right - Theme.Px(4), r.Y + Theme.Px(9), Theme.Px(3), r.Height - Theme.Px(18)), 1.5f);
        Rectangle gr = new Rectangle(r.Right - Theme.Px(38), r.Y, Theme.Px(26), r.Height);
        Theme.Text(g, Glyph, Theme.Font(11f, false), gr, Selected ? Theme.Accent : Theme.Sub, 1, false);
        Theme.Text(g, Text, Theme.Font(10f, Selected), new Rectangle(r.X + Theme.Px(8), r.Y, r.Width - Theme.Px(50), r.Height),
            Selected ? Theme.Fg : Theme.Sub, 0, false);
    }
}

/// Animated live preview of the pet with the chosen look.
class PetPreview : UiControl
{
    public int SkinIndex, Acc;
    public Color Floor = Theme.Card;
    readonly Timer t = new Timer();
    int frame;

    public PetPreview()
    {
        Cursor = Cursors.Default;
        t.Interval = 50;
        t.Tick += (s, e) => { frame++; Invalidate(); };
        t.Start();
    }

    protected override void Dispose(bool disposing) { if (disposing) t.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        Prep(g);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Floor, r, Theme.Px(14));
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.None;
        // dotted floor pattern
        using (SolidBrush dot = new SolidBrush(Color.FromArgb(Floor.R + 10, Floor.G + 9, Floor.B + 8)))
            for (int y = Theme.Px(12); y < Height - Theme.Px(8); y += Theme.Px(14))
                for (int x = Theme.Px(12); x < Width - Theme.Px(8); x += Theme.Px(14))
                    g.FillRectangle(dot, x, y, Math.Max(1, Theme.Px(2)), Math.Max(1, Theme.Px(2)));

        int S = Math.Max(2, (Height - Theme.Px(20)) / 14);
        int floorY = Height - Theme.Px(18);
        using (SolidBrush fl = new SolidBrush(Theme.Border)) g.FillRectangle(fl, Theme.Px(18), floorY, Width - Theme.Px(36), Math.Max(2, S / 2));

        Pose p = new Pose(); p.Reset();
        int phase = (frame / 60) % 4;
        float hop = 0;
        switch (phase)
        {
            case 0: p.Eyes = (frame % 50) < 3 ? Sprite.EyeClosed : Sprite.EyeOpen; p.EyeDx = ((frame / 20) % 3) - 1; break;
            case 1: p.ArmL = p.ArmR = -2; p.Eyes = Sprite.EyeHappy; p.Mouth = Sprite.MouthSmile; hop = (float)Math.Abs(Math.Sin(frame * 0.25)) * 3 * S; break;
            case 2: { int ph = (frame / 4) % 4; p.Leg = ph == 1 ? 1 : ph == 3 ? 2 : 0; p.EyeDx = 1; p.BodyDx = 0; p.Moving = true; break; }
            case 3: p.Prop = Sprite.PropBalls; p.ArmL = (frame / 5) % 2 == 0 ? -1 : 0; p.ArmR = (frame / 5) % 2 == 0 ? 0 : -1; p.EyeDy = -1; break;
        }
        int ox = (Width - 12 * S) / 2, oy = floorY - 8 * S - (int)hop;
        Sprite.Draw(g, ox, oy, S, p, Skins.At(SkinIndex, frame), Acc, frame);
    }
}

/// Live list of Claude Code sessions.
class SessionList : UiControl
{
    public Func<List<Sess>> Source;
    public SessionList() { Cursor = Cursors.Default; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Card, r, Theme.Px(12));
        List<Sess> list = Source != null ? Source() : new List<Sess>();
        int pad = Theme.Px(14), row = Theme.Px(30), y = Theme.Px(10);
        if (list.Count == 0)
        {
            Theme.Text(g, "ما في جلسات لهلق. افتح Claude Code وابعت شي.", Theme.Font(9.5f, false), r, Theme.Sub, 1, false);
            return;
        }
        foreach (Sess s in list)
        {
            if (y + row > Height - Theme.Px(6)) break;
            Color c; string st;
            Describe(s, out c, out st);
            Theme.Fill(g, c, new Rectangle(Width - pad - Theme.Px(10), y + row / 2 - Theme.Px(5), Theme.Px(10), Theme.Px(10)), Theme.Px(5));
            SessionUsage su = Usage.Snap.For(s.Id);
            string proj = s.Project + (su != null && su.Model != "" ? "  ·  " + Usage.Pretty(su.Model) : "");
            Theme.Text(g, proj, Theme.Font(9.5f, true), new Rectangle(Width / 2, y, Width / 2 - pad - Theme.Px(20), row), Theme.Fg, 0, false);
            if (su != null && su.Total.Total > 0) st += "  ·  " + Usage.Tokens(su.Total.Total);
            Theme.Text(g, st, Theme.Font(9f, false), new Rectangle(pad, y, Width / 2 - pad, row), Theme.Sub, 2, false);
            y += row;
        }
    }

    public static void Describe(Sess s, out Color c, out string st)
    {
        switch (s.State)
        {
            case "working": c = Theme.Yellow; st = "عم يشتغل · " + PetForm.Elapsed(s.Since); break;
            case "waiting": c = Theme.Red; st = s.Detail == "question" ? "عنده سؤال" : "ناطر موافقتك"; break;
            case "done": c = Theme.Green; st = "خلص"; break;
            case "idle": c = Theme.Sub; st = "جاهز"; break;
            default: c = Theme.Border; st = "واقف"; break;
        }
        if (s.AgentCount > 0) st += " · " + s.AgentCount + " وكيل";
    }
}



/// Plan limits (5-hour and weekly), like Claude's own usage screen.
class LimitsCard : UiControl
{
    public LimitsCard() { Cursor = Cursors.Default; Height = Theme.Px(132); }

    static readonly Color Blue = Color.FromArgb(64, 132, 246);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Card, r, Theme.Px(12));
        Limits.Info li = Limits.Get();
        int pad = Theme.Px(18);
        Theme.Text(g, "حدود الخطة", Theme.Font(10f, true), new Rectangle(pad, Theme.Px(10), Width - 2 * pad, Theme.Px(22)), Theme.Fg, 0, false);
        if (!li.Any)
        {
            Theme.Text(g, "بتطلع هون بعد أول رد من Claude Code بجلسة جديدة (لازم يكون مربوط من صفحة «حالة Claude»)",
                Theme.Font(9f, false), new Rectangle(pad, Theme.Px(40), Width - 2 * pad, Height - Theme.Px(50)), Theme.Sub, 0, true);
            return;
        }
        if (li.Updated != DateTime.MinValue)
            Theme.Text(g, "آخر تحديث " + li.Updated.ToString("h:mm") + (li.Updated.Hour < 12 ? " ص" : " م"), Theme.Font(8f, false),
                new Rectangle(pad, Theme.Px(10), Width - 2 * pad, Theme.Px(22)), Theme.Sub, 2, false);
        int y = Theme.Px(40);
        Row(g, pad, ref y, "حد الـ 5 ساعات", li.FivePct, li.FiveReset);
        Row(g, pad, ref y, "الحد الأسبوعي", li.WeekPct, li.WeekReset);
    }

    void Row(Graphics g, int pad, ref int y, string name, double pct, DateTime reset)
    {
        if (pct < 0) return;
        int w = Width - 2 * pad;
        Theme.Text(g, name, Theme.Font(9.5f, false), new Rectangle(pad, y, w, Theme.Px(22)), Theme.Fg, 0, false);
        string p = Math.Round(pct) + "%";
        Theme.Text(g, p, Theme.Font(9.5f, true), new Rectangle(pad, y, Theme.Px(50), Theme.Px(22)), Theme.Fg, 2, false);
        Theme.Text(g, Limits.ResetText(reset), Theme.Font(8.5f, false), new Rectangle(pad + Theme.Px(52), y, w / 2, Theme.Px(22)), Theme.Sub, 2, false);
        Rectangle track = new Rectangle(pad, y + Theme.Px(26), w, Theme.Px(6));
        Theme.Fill(g, Theme.CardHover, track, track.Height / 2f);
        int fw = (int)(w * Math.Max(0, Math.Min(100, pct)) / 100.0);
        Color c = pct >= 90 ? Theme.Red : pct >= 75 ? Color.FromArgb(240, 150, 60) : Blue;
        if (fw > 0) Theme.Fill(g, c, new Rectangle(track.Right - Math.Max(fw, track.Height), track.Y, Math.Max(fw, track.Height), track.Height), track.Height / 2f);
        y += Theme.Px(44);
    }
}

/// Bar chart of total tokens for the last 7 days (today on the left, RTL time flow).
class DayBars : UiControl
{
    public Func<long[]> Source;
    public Func<long, string> Format = Usage.Tokens;
    public DayBars() { Cursor = Cursors.Default; Height = Theme.Px(150); }

    static readonly string[] DayNames = { "أحد", "اثنين", "تلاتا", "أربعا", "خميس", "جمعة", "سبت" };

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Card, r, Theme.Px(12));
        long[] d = Source != null ? Source() : new long[7];
        long max = 1;
        foreach (long v in d) max = Math.Max(max, v);
        int pad = Theme.Px(16), top = Theme.Px(26), bottom = Height - Theme.Px(26);
        float slot = (Width - 2f * pad) / 7f;
        for (int i = 0; i < 7; i++)
        {
            // i = 6 is today; draw right-to-left so the oldest day is on the right
            int col = 6 - i;
            float cx = pad + col * slot + slot / 2f;
            int bw = (int)(slot * 0.5f);
            int bh = (int)((bottom - top) * (d[i] / (double)max));
            if (d[i] > 0) bh = Math.Max(bh, Theme.Px(4));
            Rectangle bar = new Rectangle((int)(cx - bw / 2f), bottom - bh, bw, bh);
            Theme.Fill(g, Theme.CardHover, new Rectangle(bar.X, top, bw, bottom - top), Theme.Px(5));
            if (bh > 0) Theme.Fill(g, i == 6 ? Theme.Accent : Color.FromArgb(150, 96, 76), bar, Theme.Px(5));
            DateTime day = DateTime.Now.Date.AddDays(i - 6);
            string lbl = i == 6 ? "اليوم" : DayNames[(int)day.DayOfWeek];
            Theme.Text(g, lbl, Theme.Font(8f, i == 6), new Rectangle((int)(cx - slot / 2), bottom + Theme.Px(4), (int)slot, Theme.Px(18)), i == 6 ? Theme.Fg : Theme.Sub, 1, false);
            if (d[i] > 0)
                Theme.Text(g, Format(d[i]), Theme.Font(7.5f, false), new Rectangle((int)(cx - slot / 2), Math.Max(Theme.Px(4), bar.Y - Theme.Px(18)), (int)slot, Theme.Px(16)), Theme.Sub, 1, false);
        }
    }
}

/// Today's tokens per model.
class ModelList : UiControl
{
    public Func<Dictionary<string, UsageTotals>> Source;
    public ModelList() { Cursor = Cursors.Default; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Card, r, Theme.Px(12));
        Dictionary<string, UsageTotals> d = Source != null ? Source() : null;
        if (d == null || d.Count == 0)
        {
            Theme.Text(g, Usage.Snap.Ready ? "ما في استهلاك اليوم لهلق" : "عم اقرا ملفات المحادثات…", Theme.Font(9.5f, false), r, Theme.Sub, 1, false);
            return;
        }
        List<KeyValuePair<string, UsageTotals>> items = new List<KeyValuePair<string, UsageTotals>>(d);
        items.Sort((a, b) => b.Value.Total.CompareTo(a.Value.Total));
        long max = Math.Max(1, items[0].Value.Total);
        int pad = Theme.Px(16), row = Theme.Px(34), y = Theme.Px(10);
        foreach (KeyValuePair<string, UsageTotals> it in items)
        {
            if (y + row > Height - Theme.Px(4)) break;
            Color c = Usage.ModelColor(it.Key);
            Theme.Fill(g, c, new Rectangle(Width - pad - Theme.Px(10), y + Theme.Px(7), Theme.Px(10), Theme.Px(10)), Theme.Px(5));
            Theme.Text(g, Usage.Pretty(it.Key), Theme.Font(9.5f, true), new Rectangle(Width - pad - Theme.Px(150), y, Theme.Px(132), Theme.Px(24)), Theme.Fg, 0, false);
            string info = Usage.Tokens(it.Value.Total) + "  ·  " + it.Value.Replies + " رد";
            Theme.Text(g, info, Theme.Font(8.5f, false), new Rectangle(pad, y, Theme.Px(150), Theme.Px(24)), Theme.Sub, 2, false);
            int bl = pad + Theme.Px(160), br = Width - pad - Theme.Px(160);
            Rectangle track = new Rectangle(bl, y + Theme.Px(9), Math.Max(10, br - bl), Theme.Px(7));
            Theme.Fill(g, Theme.CardHover, track, 3);
            int fw = (int)(track.Width * (it.Value.Total / (double)max));
            if (fw > 4) Theme.Fill(g, c, new Rectangle(track.Right - fw, track.Y, fw, track.Height), 3);
            y += row;
        }
    }
}


/// Time spent per project (name, seconds, task count), longest first.
class ProjectList : UiControl
{
    public Func<List<KeyValuePair<string, int[]>>> Source;
    public ProjectList() { Cursor = Cursors.Default; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Theme.Card, r, Theme.Px(12));
        List<KeyValuePair<string, int[]>> items = Source != null ? Source() : null;
        if (items == null || items.Count == 0)
        {
            Theme.Text(g, "لسا ما في مهام مسجّلة. بتنحسب كل ما Claude يخلص مهمة.", Theme.Font(9.5f, false), r, Theme.Sub, 1, false);
            return;
        }
        int max = Math.Max(1, items[0].Value[0]);
        int pad = Theme.Px(16), row = Theme.Px(32), y = Theme.Px(10);
        foreach (KeyValuePair<string, int[]> it in items)
        {
            if (y + row > Height - Theme.Px(4)) break;
            Theme.Text(g, it.Key, Theme.Font(9.5f, true), new Rectangle(Width - pad - Theme.Px(170), y, Theme.Px(170), Theme.Px(24)), Theme.Fg, 0, false);
            Theme.Text(g, PetForm.Dur(it.Value[0]) + "  ·  " + it.Value[1] + " مهام", Theme.Font(8.5f, false), new Rectangle(pad, y, Theme.Px(140), Theme.Px(24)), Theme.Sub, 2, false);
            int bl = pad + Theme.Px(150), br = Width - pad - Theme.Px(180);
            Rectangle track = new Rectangle(bl, y + Theme.Px(9), Math.Max(10, br - bl), Theme.Px(7));
            Theme.Fill(g, Theme.CardHover, track, 3);
            int fw = (int)(track.Width * (it.Value[0] / (double)max));
            if (fw > 4) Theme.Fill(g, Theme.Accent, new Rectangle(track.Right - fw, track.Y, fw, track.Height), 3);
            y += row;
        }
    }
}

/// Dark renderer for the tray context menu.
class DarkMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Theme.Side; } }
    public override Color ImageMarginGradientBegin { get { return Theme.Side; } }
    public override Color ImageMarginGradientMiddle { get { return Theme.Side; } }
    public override Color ImageMarginGradientEnd { get { return Theme.Side; } }
    public override Color MenuBorder { get { return Theme.Border; } }
    public override Color MenuItemBorder { get { return Theme.Card; } }
    public override Color MenuItemSelected { get { return Theme.Card; } }
    public override Color MenuItemSelectedGradientBegin { get { return Theme.Card; } }
    public override Color MenuItemSelectedGradientEnd { get { return Theme.Card; } }
    public override Color MenuItemPressedGradientBegin { get { return Theme.Card; } }
    public override Color MenuItemPressedGradientEnd { get { return Theme.Card; } }
    public override Color SeparatorDark { get { return Theme.Border; } }
    public override Color SeparatorLight { get { return Theme.Side; } }
    public override Color CheckBackground { get { return Theme.Accent; } }
    public override Color CheckSelectedBackground { get { return Theme.AccentHi; } }
    public override Color CheckPressedBackground { get { return Theme.Accent; } }
}

class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkMenuColors()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Fg : Theme.Sub;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Theme.Sub;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        Rectangle r = new Rectangle(e.ImageRectangle.X - 2, e.ImageRectangle.Y - 2, e.ImageRectangle.Width + 4, e.ImageRectangle.Height + 4);
        Theme.Fill(e.Graphics, Theme.Accent, r, 4);
        using (Pen p = new Pen(Color.White, 2))
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int x = r.X, y = r.Y, w = r.Width, h = r.Height;
            e.Graphics.DrawLines(p, new Point[] { new Point(x + w / 4, y + h / 2), new Point(x + w / 2 - 1, y + h * 3 / 4 - 1), new Point(x + w * 3 / 4 + 1, y + h / 4 + 1) });
        }
    }
}

/// A settings page that scrolls: its controls live in Content, which moves up and down inside this viewport.
/// Mouse wheel (routed by the settings form) and a slim draggable bar on the left, in the window's dark theme.
class ScrollPage : Panel
{
    public readonly Panel Content = new Panel();
    readonly Panel thumb = new Panel();
    int offset, dragY, dragOffset;
    bool drag;

    public ScrollPage(int w, int h)
    {
        BackColor = Theme.Bg;
        SetBounds(0, 0, w, h);
        Content.BackColor = Theme.Bg;
        Content.SetBounds(0, 0, w, h);
        Controls.Add(Content);
        thumb.BackColor = Theme.Border;
        thumb.Cursor = Cursors.Hand;
        thumb.Visible = false;
        Controls.Add(thumb);
        thumb.BringToFront();
        thumb.MouseDown += (s, e) => { drag = true; dragY = Cursor.Position.Y; dragOffset = offset; thumb.BackColor = Theme.Sub; };
        thumb.MouseMove += (s, e) =>
        {
            if (!drag) return;
            int track = Height - thumb.Height;
            if (track > 0) ScrollTo(dragOffset + (int)((long)(Cursor.Position.Y - dragY) * Max / track));
        };
        thumb.MouseUp += (s, e) => { drag = false; thumb.BackColor = Theme.Border; };
    }

    int Max { get { return Math.Max(0, Content.Height - Height); } }

    /// Sizes the content to its controls; call after building the page or when it grows.
    public void Fit()
    {
        int bottom = 0;
        foreach (Control c in Content.Controls) bottom = Math.Max(bottom, c.Bottom);
        Content.Height = Math.Max(Height, bottom + Theme.Px(24));
        ScrollTo(offset);
    }

    public void ScrollBy(int d) { ScrollTo(offset + d); }

    void ScrollTo(int v)
    {
        offset = Math.Max(0, Math.Min(Max, v));
        Content.Top = -offset;
        if (Max == 0) { thumb.Visible = false; return; }
        int w = Theme.Px(6);
        int h = Math.Max(Theme.Px(36), (int)((long)Height * Height / Content.Height));
        int y = (int)((long)(Height - h) * offset / Max);
        thumb.SetBounds(Theme.Px(5), y, w, h);
        using (System.Drawing.Drawing2D.GraphicsPath gp = new System.Drawing.Drawing2D.GraphicsPath())
        {
            gp.AddArc(0, 0, w, w, 180, 180);
            gp.AddArc(0, h - w, w, w, 0, 180);
            gp.CloseFigure();
            Region old = thumb.Region;
            thumb.Region = new Region(gp);
            if (old != null) old.Dispose();
        }
        thumb.Visible = true;
        thumb.BringToFront();
    }
}
