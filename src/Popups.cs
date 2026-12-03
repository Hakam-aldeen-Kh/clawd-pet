// Smooth popups for the pet: the window is a per-pixel-alpha layered window, so bubbles
// get real rounded corners, soft shadows and anti-aliased text. The pet stays pixel art.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class PetForm
{
    // ================================================================ layered window rendering

    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; public SZ(int w, int h) { W = w; H = h; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pprSrc, int crKey, ref BLEND pblend, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

    Bitmap frameBmp;
    Rectangle lastHud;
    float walkV, stepDist;
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    double lastMs, acc;
    float prevPx, prevPy, prevHop;

    /// Runs the 25 Hz behaviour steps and renders at the display rate, interpolating movement in between.
    void FrameLoop()
    {
        Heartbeat();
        double now = clock.Elapsed.TotalMilliseconds;
        double dt = Math.Min(250, now - lastMs);
        lastMs = now;
        acc += dt;
        int steps = 0;
        while (acc >= 40 && steps < 6)
        {
            prevPx = px; prevPy = py; prevHop = hop;
            Tick();
            acc -= 40;
            steps++;
        }
        if (acc >= 40) acc = 0;
        if (!Visible) return;

        // between behaviour steps, only redraw when something is actually moving
        bool moving = dragging || Math.Abs(px - prevPx) > 0.05f || Math.Abs(py - prevPy) > 0.05f || Math.Abs(hop - prevHop) > 0.05f;
        if (steps == 0 && !moving) return;

        float a = (float)(acc / 40.0);
        if (dragging || Math.Abs(px - prevPx) > Theme.Px(150) || Math.Abs(py - prevPy) > Theme.Px(500)) { prevPx = px; prevPy = py; }
        float sx = px, sy = py, sh = hop;
        px = prevPx + (px - prevPx) * a;
        py = prevPy + (py - prevPy) * a;
        hop = Math.Max(0, prevHop + (hop - prevHop) * a);
        try { Render(); }
        finally { px = sx; py = sy; hop = sh; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    // a DIB section shared by GDI+ (drawing) and UpdateLayeredWindow, so no per-frame copies
    IntPtr dibDC, dib, dibOld;

    void EnsureSurface()
    {
        if (frameBmp != null && frameBmp.Width == W && frameBmp.Height == H) return;
        if (frameBmp != null) { frameBmp.Dispose(); SelectObject(dibDC, dibOld); DeleteObject(dib); DeleteDC(dibDC); }
        BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
        bi.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
        bi.biWidth = W; bi.biHeight = -H; bi.biPlanes = 1; bi.biBitCount = 32;
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr bits;
        dib = CreateDIBSection(screen, ref bi, 0, out bits, IntPtr.Zero, 0);
        dibDC = CreateCompatibleDC(screen);
        dibOld = SelectObject(dibDC, dib);
        ReleaseDC(IntPtr.Zero, screen);
        frameBmp = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, bits);
    }

    Rectangle drawn, shown;

    /// Records an area that holds pixels this frame; only that part of the window is pushed to the screen.
    void Mark(Rectangle r) { drawn = drawn.IsEmpty ? r : Rectangle.Union(drawn, r); }

    /// Window-local position of the mouse (the visible window can be a sub-rectangle of the frame).
    Point FramePoint(Point screen) { return new Point(screen.X - (int)Math.Round(px), screen.Y - (int)Math.Round(py)); }

    class Layer { public Bitmap Bmp; public Rectangle Rect; public long At = -100000; public int Anchor; public string Sig; }
    readonly Layer hudLayer = new Layer(), popLayer = new Layer();

    /// Draws a layer from cache; re-renders it when it is older than maxAge ms or its signature changed.
    /// 'anchor' lets a cached popup follow the pet's head (hops) without being redrawn.
    void Cached(Graphics g, Layer l, int maxAge, int anchor, string sig, Action<Graphics> draw)
    {
        long now = clock.ElapsedMilliseconds;
        if (l.Bmp == null || l.Bmp.Width != W || l.Bmp.Height != H || now - l.At >= maxAge || sig != l.Sig)
        {
            if (l.Bmp == null || l.Bmp.Width != W || l.Bmp.Height != H)
            {
                if (l.Bmp != null) l.Bmp.Dispose();
                l.Bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            }
            Rectangle saved = drawn;
            drawn = Rectangle.Empty;
            using (Graphics pg = Graphics.FromImage(l.Bmp))
            {
                pg.Clear(Color.Transparent);
                draw(pg);
            }
            l.Rect = Rectangle.Intersect(drawn, new Rectangle(0, 0, W, H));
            drawn = saved;
            l.At = now; l.Anchor = anchor; l.Sig = sig;
        }
        if (l.Rect.IsEmpty) return;
        Rectangle dst = l.Rect;
        dst.Offset(0, anchor - l.Anchor);
        g.DrawImage(l.Bmp, dst, l.Rect.X, l.Rect.Y, l.Rect.Width, l.Rect.Height, GraphicsUnit.Pixel);
        Mark(dst);
    }

    void Render()
    {
        if (!IsHandleCreated || !Visible) return;
        EnsureSurface();
        drawn = Rectangle.Empty;
        using (Graphics g = Graphics.FromImage(frameBmp))
        {
            // clear what was on screen last time plus anything new
            g.SetClip(shown.IsEmpty ? new Rectangle(0, 0, W, H) : Rectangle.Inflate(shown, 2, 2));
            g.Clear(Color.Transparent);
            g.ResetClip();
            g.CompositingQuality = CompositingQuality.HighSpeed;
            Mark(new Rectangle(SpriteOx() - 8 * S, H - 24 * S - (int)hop, 28 * S, 24 * S + (int)hop));
            foreach (Particle pt in particles) Mark(new Rectangle((int)pt.X - 2 * S, (int)pt.Y - 2 * S, 8 * S, 8 * S));
            PaintAll(g);
        }
        Rectangle area = Rectangle.Intersect(drawn, new Rectangle(0, 0, W, H));
        if (area.IsEmpty) area = new Rectangle(0, 0, 1, 1);
        shown = area;
        IntPtr screen = GetDC(IntPtr.Zero);
        try
        {
            PT dst = new PT((int)Math.Round(px) + area.X, (int)Math.Round(py) + area.Y), src = new PT(area.X, area.Y);
            SZ size = new SZ(area.Width, area.Height);
            BLEND bl = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref dst, ref size, dibDC, ref src, 0, ref bl, 2);
        }
        finally { ReleaseDC(IntPtr.Zero, screen); }
    }

    // ================================================================ popup palette & helpers

    static readonly Color PopBg = Color.FromArgb(255, 34, 32, 30);
    static readonly Color PopLine = Color.FromArgb(30, 255, 255, 255);
    static readonly Color PopFg = Color.FromArgb(242, 238, 232);
    static readonly Color PopSub = Color.FromArgb(156, 148, 140);
    static readonly Color PopTrack = Color.FromArgb(58, 54, 51);
    static readonly Color PopRaised = Color.FromArgb(46, 43, 40);
    static readonly Color LimitBlue = Color.FromArgb(64, 132, 246);

    static Color Alpha(Color c, int a) { return Color.FromArgb(a, c.R, c.G, c.B); }

    static StringFormat Fmt(string s, int align, bool wrap)
    {
        bool rtl = Theme.HasArabic(s);
        StringFormat f = new StringFormat(wrap ? 0 : StringFormatFlags.NoWrap);
        if (rtl) f.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        f.Trimming = wrap ? StringTrimming.EllipsisWord : StringTrimming.EllipsisCharacter;
        f.LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center;
        StringAlignment right = rtl ? StringAlignment.Near : StringAlignment.Far;
        StringAlignment left = rtl ? StringAlignment.Far : StringAlignment.Near;
        f.Alignment = align == 0 ? right : align == 1 ? StringAlignment.Center : left;
        return f;
    }

    /// align: 0 right, 1 center, 2 left
    static void Txt(Graphics g, string s, Font f, RectangleF r, Color c, int align)
    {
        if (string.IsNullOrEmpty(s)) return;
        using (SolidBrush b = new SolidBrush(c))
        using (StringFormat sf = Fmt(s, align, false))
            g.DrawString(s, f, b, r, sf);
    }

    static void TxtWrap(Graphics g, string s, Font f, RectangleF r, Color c)
    {
        if (string.IsNullOrEmpty(s)) return;
        using (SolidBrush b = new SolidBrush(c))
        using (StringFormat sf = Fmt(s, 0, true))
        {
            if (!Theme.HasArabic(s)) sf.Alignment = StringAlignment.Near;
            g.DrawString(s, f, b, r, sf);
        }
    }

    static SizeF Meas(Graphics g, string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return SizeF.Empty;
        using (StringFormat sf = Fmt(s, 2, false)) return g.MeasureString(s, f, 10000, sf);
    }

    static SizeF MeasWrap(Graphics g, string s, Font f, int width)
    {
        using (StringFormat sf = Fmt(s, 0, true)) return g.MeasureString(s, f, width, sf);
    }

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void FillRound(Graphics g, Color c, RectangleF r, float rad)
    {
        using (GraphicsPath p = RoundRect(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
    }

    /// Rounded box with a pointer at the bottom, plus a soft shadow.
    static GraphicsPath BubblePath(RectangleF r, float rad, float tipX, float tipW, float tipH)
    {
        float d = rad * 2;
        tipX = Math.Max(r.X + rad + tipW, Math.Min(r.Right - rad - tipW, tipX));
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddLine(tipX + tipW, r.Bottom, tipX + 1.5f, r.Bottom + tipH - 1.5f);
        p.AddLine(tipX - 1.5f, r.Bottom + tipH - 1.5f, tipX - tipW, r.Bottom);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// Draws the popup frame (shadow, body, border, pointer) and returns the body rectangle.
    Rectangle Frame(Graphics g, int w, int h, int centerX, int bottomY, bool thoughtTail)
    {
        int tipH = thoughtTail ? Theme.Px(12) : Theme.Px(8);
        int x = ClampBubbleX(centerX - w / 2, w);
        int y = bottomY - h - tipH;
        RectangleF r = new RectangleF(x + 0.5f, y + 0.5f, w - 1, h - 1);
        float rad = Theme.Px(12);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // shadow
        for (int i = 6; i >= 1; i--)
        {
            RectangleF sr = new RectangleF(r.X - i, r.Y - i + Theme.Px(3), r.Width + 2 * i, r.Height + 2 * i);
            FillRound(g, Color.FromArgb(10 + (6 - i) * 4, 0, 0, 0), sr, rad + i);
        }

        if (thoughtTail)
        {
            FillRound(g, PopBg, r, rad);
            using (Pen pen = new Pen(PopLine, 1)) using (GraphicsPath p = RoundRect(r, rad)) g.DrawPath(pen, p);
            float tx = Math.Max(r.X + rad + 10, Math.Min(r.Right - rad - 10, centerX + 2 * S));
            float c1 = Theme.Px(7), c2 = Theme.Px(4);
            using (SolidBrush b = new SolidBrush(PopBg))
            {
                g.FillEllipse(b, tx - c1 / 2, r.Bottom + Theme.Px(2), c1, c1);
                g.FillEllipse(b, tx - Theme.Px(4) - c2 / 2, r.Bottom + Theme.Px(2) + c1 + 1, c2, c2);
            }
        }
        else
        {
            using (GraphicsPath p = BubblePath(r, rad, centerX, Theme.Px(7), tipH))
            {
                using (SolidBrush b = new SolidBrush(PopBg)) g.FillPath(b, p);
                using (Pen pen = new Pen(PopLine, 1)) g.DrawPath(pen, p);
            }
        }
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        Mark(new Rectangle(x - Theme.Px(10), y - Theme.Px(10), w + Theme.Px(20), h + tipH + Theme.Px(20)));
        lastPopup = new Rectangle(x, y, w, h);
        return new Rectangle(x, y, w, h);
    }

    /// Round tinted badge with a pixel icon (or spinner / check) inside.
    void Badge(Graphics g, int kind, Color tint, int x, int y, int size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (SolidBrush b = new SolidBrush(Alpha(tint, 48))) g.FillEllipse(b, x, y, size, size);
        g.SmoothingMode = SmoothingMode.None;
        PixelOffsetMode pom = g.PixelOffsetMode;
        g.PixelOffsetMode = PixelOffsetMode.None;
        int inner = size * 3 / 5;
        int ix = x + (size - inner) / 2, iy = y + (size - inner) / 2;
        if (kind == 1) { int c = Math.Max(2, inner / 5); DrawSpinner(g, x + (size - 5 * c) / 2, y + (size - 5 * c) / 2, c); }
        else if (kind == 2) { int c = Math.Max(2, inner / 5); DrawCheck(g, x + (size - 5 * c) / 2, y + (size - 4 * c) / 2, c, Theme.Green); }
        else if (kind == 3) { DrawIconFit(g, IcoQuestion, ix, iy, inner); }
        else if (kind >= 100) DrawIconFit(g, kind - 100, ix, iy, inner);
        else DrawIconFit(g, kind, ix, iy, inner);
        g.PixelOffsetMode = pom;
        g.SmoothingMode = SmoothingMode.AntiAlias;
    }

    static void Bar(Graphics g, RectangleF r, double pct, Color fill, bool rtl)
    {
        float rad = r.Height / 2f;
        FillRound(g, PopTrack, r, rad);
        float fw = (float)(r.Width * Math.Max(0, Math.Min(100, pct)) / 100.0);
        if (fw < 0.5f) return;
        fw = Math.Max(fw, r.Height);
        RectangleF f = rtl ? new RectangleF(r.Right - fw, r.Y, fw, r.Height) : new RectangleF(r.X, r.Y, fw, r.Height);
        FillRound(g, fill, f, rad);
    }

    static Color LimitColor(double pct)
    {
        return pct >= 90 ? Color.FromArgb(236, 92, 92) : pct >= 75 ? Color.FromArgb(240, 150, 60) : LimitBlue;
    }

    Font F(float pt, bool bold) { return Theme.Font(pt, bold); }

    // ================================================================ speech bubble

    /// icon: 0 none, 1 spinner, 2 check, 3 bang/question, >=4 pixel icon kind
    void DrawBubble(Graphics g, string[] lines, int centerX, int bottomY, int icon, Color accent, int badge)
    {
        Font f1 = F(10f, true), f2 = F(8.5f, false), fm = Theme.MonoFont();
        int pad = Theme.Px(12), gap = Theme.Px(3);
        int badgeSize = icon != 0 ? Theme.Px(30) : 0;
        float tw = 0, th = 0;
        SizeF[] sz = new SizeF[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            Font f = i == 0 ? f1 : (i == 2 ? fm : f2);
            sz[i] = Meas(g, lines[i], f);
            tw = Math.Max(tw, sz[i].Width);
            th += sz[i].Height + (i > 0 ? gap : 0);
        }
        string count = badge > 1 ? "×" + badge : null;
        float countW = count != null ? Meas(g, count, F(8f, true)).Width + Theme.Px(14) : 0;
        int w = (int)Math.Ceiling(tw + 2 * pad + (badgeSize > 0 ? badgeSize + Theme.Px(10) : 0) + (countW > 0 ? countW + Theme.Px(8) : 0));
        w = Math.Min(w, Theme.Px(400));
        int h = (int)Math.Ceiling(Math.Max(th, badgeSize) + 2 * pad);
        Rectangle r = Frame(g, w, h, centerX, bottomY, false);

        int right = r.Right - pad;
        if (badgeSize > 0)
        {
            Badge(g, icon, accent, right - badgeSize, r.Y + (h - badgeSize) / 2, badgeSize);
            right -= badgeSize + Theme.Px(10);
        }
        int left = r.X + pad;
        if (count != null)
        {
            RectangleF cr = new RectangleF(left, r.Y + (h - Theme.Px(20)) / 2f, countW, Theme.Px(20));
            FillRound(g, Alpha(accent, 60), cr, cr.Height / 2);
            Txt(g, count, F(8f, true), cr, PopFg, 1);
            left = (int)cr.Right + Theme.Px(8);
        }
        float ty = r.Y + (h - th) / 2f;
        for (int i = 0; i < lines.Length; i++)
        {
            Font f = i == 0 ? f1 : (i == 2 ? fm : f2);
            Txt(g, lines[i], f, new RectangleF(left, ty, right - left, sz[i].Height), i == 0 ? PopFg : PopSub, 0);
            ty += sz[i].Height + gap;
        }
    }

    // ================================================================ working bubble

    /// "Bash: npm test" -> ("Bash", "npm test")
    static void SplitTool(string tool, out string name, out string arg)
    {
        tool = tool ?? "";
        int i = tool.IndexOf(": ");
        if (i > 0 && i < 40) { name = tool.Substring(0, i); arg = tool.Substring(i + 2); }
        else { name = tool; arg = ""; }
    }

    /// A small rounded label, drawn right-aligned at 'right'; returns its left edge.
    float Chip(Graphics g, string text, Font f, float right, float y, float h, Color tint)
    {
        SizeF ts = Meas(g, text, f);
        RectangleF r = new RectangleF(right - ts.Width - Theme.Px(14), y, ts.Width + Theme.Px(14), h);
        FillRound(g, Alpha(tint, 46), r, h / 2);
        Txt(g, text, f, r, Color.FromArgb(255, Math.Min(255, tint.R + 25), Math.Min(255, tint.G + 25), Math.Min(255, tint.B + 25)), 1);
        return r.X;
    }

    /// What Claude is doing: one session in detail (project, model, tool and its argument, time),
    /// or a compact row per session when several are working.
    void DrawWork(Graphics g, List<Sess> work, int centerX, int bottomY)
    {
        if (work.Count == 0) return;
        Font fT = F(10f, true), fS = F(8.5f, false), fChip = F(7.5f, true), fMono = Theme.MonoFont(), fTime = F(8.5f, true);
        int pad = Theme.Px(12), badge = Theme.Px(30), chipH = Theme.Px(18);
        int rows = Math.Min(3, work.Count);
        bool multi = work.Count > 1;
        Sess s0 = work[0];
        string toolName, toolArg;
        SplitTool(s0.Tool, out toolName, out toolArg);
        SessionUsage su = Usage.Snap.For(s0.Id);

        string title = multi ? "عم اشتغل على " + work.Count + " جلسات" : "عم اشتغل";
        List<string> meta = new List<string>();
        if (!multi)
        {
            meta.Add(s0.Project);
            if (su != null && su.Model != "") meta.Add(Usage.Pretty(su.Model));
            if (s0.AgentCount > 0) meta.Add(s0.AgentCount + " وكيل");
        }
        string metaText = string.Join("  ·  ", meta.ToArray());

        int w = multi ? Theme.Px(330) : Theme.Px(300);
        if (!multi)
        {
            float need = Math.Max(Meas(g, metaText, fS).Width, Meas(g, toolArg, fMono).Width + Meas(g, toolName, fChip).Width + Theme.Px(24));
            w = (int)Math.Max(Theme.Px(250), Math.Min(Theme.Px(400), need + badge + 2 * pad + Theme.Px(12)));
        }
        int rowH = Theme.Px(24);
        int bodyH = multi ? Theme.Px(24) + rows * rowH : Theme.Px(22) + Theme.Px(18) + (toolName != "" ? chipH + Theme.Px(8) : 0);
        int h = pad * 2 + Math.Max(badge, bodyH);
        Rectangle r = Frame(g, w, h, centerX, bottomY, false);
        int R = r.Right - pad, L = r.X + pad;
        float cy = r.Y + pad;

        Badge(g, 1, Theme.Accent, R - badge, (int)cy, badge);
        int tr = R - badge - Theme.Px(10);
        Txt(g, title, fT, new RectangleF(L, cy - 1, tr - L, Theme.Px(22)), PopFg, 0);
        if (!multi && Cfg.ShowElapsed)
        {
            string t = Elapsed(s0.Since);
            SizeF tsz = Meas(g, t, fTime);
            RectangleF tp = new RectangleF(L, cy, tsz.Width + Theme.Px(14), Theme.Px(20));
            FillRound(g, Alpha(Theme.Yellow, 36), tp, tp.Height / 2);
            Txt(g, t, fTime, tp, Theme.Yellow, 1);
        }
        cy += Theme.Px(22);

        if (!multi)
        {
            Txt(g, metaText, fS, new RectangleF(L, cy, tr - L, Theme.Px(18)), PopSub, 0);
            cy += Theme.Px(18) + Theme.Px(8);
            if (toolName != "")
            {
                float cl = Chip(g, toolName, fChip, tr, cy, chipH, Theme.Accent);
                if (toolArg != "")
                    Txt(g, toolArg, fMono, new RectangleF(L, cy, cl - Theme.Px(8) - L, chipH), Color.FromArgb(232, 214, 196), 0);
            }
            return;
        }

        cy += Theme.Px(4);
        for (int i = 0; i < rows; i++)
        {
            Sess s = work[i];
            string tn, ta;
            SplitTool(s.Tool, out tn, out ta);
            float d = Theme.Px(7);
            using (SolidBrush db = new SolidBrush(Theme.Yellow)) g.FillEllipse(db, tr - d, cy + (rowH - d) / 2f, d, d);
            float nameR = tr - d - Theme.Px(8);
            float left = L;
            if (Cfg.ShowElapsed)
            {
                string t = Elapsed(s.Since);
                SizeF ts = Meas(g, t, fTime);
                Txt(g, t, fTime, new RectangleF(L, cy, ts.Width + 2, rowH), PopSub, 2);
                left = L + ts.Width + Theme.Px(10);
            }
            float chipL = nameR;
            if (tn != "") chipL = Chip(g, tn, fChip, left + Theme.Px(90), cy + (rowH - chipH) / 2f, chipH, Theme.Accent);
            string name = s.Project;
            Txt(g, name, F(9f, true), new RectangleF(left + Theme.Px(96), cy, nameR - left - Theme.Px(96), rowH), PopFg, 0);
            cy += rowH;
        }
        if (work.Count > rows)
            Txt(g, "+" + (work.Count - rows), fS, new RectangleF(L, r.Bottom - pad - Theme.Px(14), Theme.Px(40), Theme.Px(16)), PopSub, 2);
    }

    void DrawThought(Graphics g, string text, int centerX, int bottomY)
    {
        Font f = F(9.5f, false);
        SizeF s = Meas(g, text, f);
        int pad = Theme.Px(11);
        int w = (int)Math.Ceiling(s.Width + 2 * pad), h = (int)Math.Ceiling(s.Height + pad * 1.4f);
        Rectangle r = Frame(g, w, h, centerX, bottomY, true);
        Txt(g, text, f, new RectangleF(r.X, r.Y, r.Width, r.Height), PopFg, 1);
    }

    void DrawPomoChip(Graphics g, int centerX, int bottomY)
    {
        Font f = F(9.5f, true);
        string t = PomoLeft();
        SizeF ts = Meas(g, t, f);
        int ip = Math.Max(2, Theme.Px(2));
        Size isz = IconSize(IcoTomato, ip);
        int pad = Theme.Px(10);
        int w = (int)Math.Ceiling(ts.Width + isz.Width + Theme.Px(8) + 2 * pad), h = Theme.Px(32);
        Rectangle r = Frame(g, w, h, centerX, bottomY, false);
        g.SmoothingMode = SmoothingMode.None;
        DrawPixIcon(g, IcoTomato, r.Right - pad - isz.Width, r.Y + (h - isz.Height) / 2, ip);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Txt(g, t, f, new RectangleF(r.X + pad, r.Y, ts.Width + 2, h), Cfg.PomoPhase == 2 ? Theme.Green : PopFg, 2);
    }

    // ================================================================ question / approval

    void DrawAsk(Graphics g, Sess s, int centerX, int bottomY, int waiting)
    {
        bool isQ = s.Detail == "question" && s.Question != "";
        bool plan = isQ && s.QuestionText.StartsWith("خطة");
        string title = plan ? "خطة جاهزة" : isQ ? "عندي سؤال إلك" : "بدي موافقتك";
        string body = plan ? "Claude جهّز خطة وبدو توافق عليها" : isQ ? s.QuestionText
                    : (s.Tool != "" ? s.Tool : (s.Detail != "" ? s.Detail : "بدو إذن ليكمّل"));
        string[] opts = isQ && !plan ? s.QuestionOptions : new string[0];
        // a permission request the hook is holding for us: answer it right here
        bool perm = !isQ && s.Perm != "";
        string[] permAnswers = { "allow", "deny", "terminal" };
        if (perm) { opts = new[] { "اسمح", "ارفض", "بالترمينال" }; permNonce = s.Perm.Split('|')[0]; }
        // an AskUserQuestion the hook is holding for us: one question at a time, options are buttons
        Approve.Question aq = AskQuestion(s);
        int askN = askList != null ? askList.Count : 0;
        List<string> askValues = new List<string>();
        if (aq != null)
        {
            isQ = true; plan = false;
            permNonce = askNonce;
            title = askN > 1 ? "سؤال " + (askDone + 1) + " من " + askN : "عندي سؤال إلك";
            body = aq.Text;
            List<string> o = new List<string>();
            for (int i = 0; i < aq.Options.Count; i++) { o.Add((aq.Multi && askSel.Contains(i) ? "✓ " : "") + aq.Options[i]); askValues.Add("opt:" + i); }
            if (aq.Multi) { o.Add("تم"); askValues.Add("done"); }
            o.Add("بالترمينال"); askValues.Add("terminal");
            opts = o.ToArray();
        }
        string extra = "";
        if (aq != null && aq.Multi) extra = "فيك تختار أكتر من وحدة";
        else if (aq == null && isQ && s.QuestionCount > 1) extra = "السؤال 1 من " + s.QuestionCount;
        if (waiting > 1) extra += (extra != "" ? " · " : "") + "+" + (waiting - 1) + " جلسة ناطرة";

        Font fT = F(10.5f, true), fP = F(8f, false), fBody = isQ ? F(10f, false) : Theme.MonoFont(), fOpt = F(8.5f, true), fX = F(8f, false);
        int pad = Theme.Px(14), maxW = Theme.Px(380), minW = Theme.Px(250), badge = Theme.Px(30);
        int innerMax = maxW - 2 * pad;
        int boxPad = isQ ? 0 : Theme.Px(9);
        SizeF bs = MeasWrap(g, body, fBody, innerMax - 2 * boxPad);
        float bodyH = Math.Min(bs.Height, fBody.GetHeight(g) * 3 + 2);

        int pillH = Theme.Px(26), gap = Theme.Px(6);
        List<RectangleF> pr = new List<RectangleF>();
        List<string> shown = new List<string>();
        float rowX = 0, widest = 0;
        int rows = opts.Length > 0 ? 1 : 0;
        foreach (string o in opts)
        {
            float pw = Math.Min(innerMax, Meas(g, o, fOpt).Width + Theme.Px(22));
            if (rowX > 0 && rowX + pw > innerMax) { rows++; rowX = 0; }
            if (rows > (aq != null ? 4 : 2)) { rows = aq != null ? 4 : 2; break; }
            pr.Add(new RectangleF(rowX, (rows - 1) * (pillH + gap), pw, pillH));
            shown.Add(o);
            rowX += pw + gap;
            widest = Math.Max(widest, rowX - gap);
        }

        SizeF ts = Meas(g, title, fT), ps = Meas(g, s.Project, fP);
        float headW = badge + Theme.Px(10) + Math.Max(ts.Width, ps.Width);
        float contentW = Math.Max(headW, Math.Max(Math.Min(bs.Width + 2 * boxPad, innerMax), widest));
        int w = (int)Math.Max(minW, Math.Min(maxW, contentW + 2 * pad));
        int inner = w - 2 * pad;
        int h = (int)Math.Ceiling(pad + badge + Theme.Px(10) + bodyH + 2 * boxPad
              + (shown.Count > 0 ? Theme.Px(12) + rows * pillH + (rows - 1) * gap : 0)
              + (extra != "" ? Theme.Px(8) + fX.GetHeight(g) : 0)
              + (s.Perm != "" ? Theme.Px(10) + Theme.Px(4) + Theme.Px(4) + fX.GetHeight(g) : 0) + pad);
        Rectangle r = Frame(g, w, h, centerX, bottomY, false);

        int R = r.Right - pad, L = r.X + pad;
        float cy = r.Y + pad;
        Badge(g, isQ ? 3 : IcoKey, Theme.Red, R - badge, (int)cy, badge);
        Txt(g, title, fT, new RectangleF(L, cy - 1, R - badge - Theme.Px(10) - L, badge * 0.58f), PopFg, 0);
        Txt(g, s.Project, fP, new RectangleF(L, cy + badge * 0.55f, R - badge - Theme.Px(10) - L, badge * 0.45f), PopSub, 0);
        cy += badge + Theme.Px(10);

        if (!isQ)
        {
            RectangleF cb = new RectangleF(L, cy, inner, bodyH + 2 * boxPad);
            FillRound(g, Color.FromArgb(22, 21, 20), cb, Theme.Px(8));
            TxtWrap(g, body, fBody, new RectangleF(cb.X + boxPad, cb.Y + boxPad, cb.Width - 2 * boxPad, bodyH), Color.FromArgb(232, 214, 196));
        }
        else TxtWrap(g, body, fBody, new RectangleF(L, cy, inner, bodyH), PopFg);
        cy += bodyH + 2 * boxPad;

        if (shown.Count > 0)
        {
            cy += Theme.Px(12);
            for (int i = 0; i < shown.Count; i++)
            {
                RectangleF o = new RectangleF(R - pr[i].X - pr[i].Width, cy + pr[i].Y, pr[i].Width, pr[i].Height);
                Color edge = Theme.Red;
                bool lit = false;
                if (perm)
                {
                    permButtons.Add(new KeyValuePair<RectangleF, string>(o, permAnswers[i]));
                    edge = i == 0 ? Theme.Green : i == 1 ? Theme.Red : PopSub;
                    lit = i == 0;
                }
                else if (aq != null && i < askValues.Count)
                {
                    string v = askValues[i];
                    permButtons.Add(new KeyValuePair<RectangleF, string>(o, v));
                    edge = v == "terminal" ? PopSub : Theme.Green;
                    lit = v == "done" || (v.StartsWith("opt:") && askSel.Contains(int.Parse(v.Substring(4))));
                }
                string val = perm ? permAnswers[i] : (aq != null && i < askValues.Count ? askValues[i] : null);
                bool hot = val != null && val == hoverBtn;
                FillRound(g, hot ? Color.FromArgb(255, PopRaised.R + 18, PopRaised.G + 18, PopRaised.B + 18) : PopRaised, o, o.Height / 2);
                if (lit) FillRound(g, Alpha(Theme.Green, hot ? 110 : 70), o, o.Height / 2);
                if (hot) edge = Color.FromArgb(255, Math.Min(255, edge.R + 40), Math.Min(255, edge.G + 40), Math.Min(255, edge.B + 40));
                using (Pen pen = new Pen(Alpha(edge, 130), 1))
                using (GraphicsPath gp = RoundRect(new RectangleF(o.X + 0.5f, o.Y + 0.5f, o.Width - 1, o.Height - 1), o.Height / 2))
                    g.DrawPath(pen, gp);
                Txt(g, shown[i], fOpt, o, PopFg, 1);
            }
            cy += rows * pillH + (rows - 1) * gap;
        }
        if (extra != "")
        {
            cy += Theme.Px(8);
            Txt(g, extra, fX, new RectangleF(L, cy, inner, fX.GetHeight(g)), PopSub, 0);
            cy += fX.GetHeight(g);
        }
        // how long the hook keeps waiting before Claude Code asks in the terminal instead
        if (s.Perm != "")
        {
            double total = Config.ApproveSeconds[Cfg.ApproveWait] * (s.Perm.EndsWith("|q") ? 2 : 1);
            double left = Math.Max(0, total - TimeSpan.FromTicks(DateTime.UtcNow.Ticks - s.Ticks).TotalSeconds);
            cy += Theme.Px(10);
            Bar(g, new RectangleF(L, cy, inner, Theme.Px(4)), left * 100 / total, left < 6 ? Theme.Red : Alpha(Theme.Accent, 200), true);
            cy += Theme.Px(8);
            Txt(g, left > 0 ? "بيرجع يسألك بالترمينال بعد " + (int)Math.Ceiling(left) + " ث" : "عم يرجع للترمينال…",
                fX, new RectangleF(L, cy, inner, fX.GetHeight(g)), Alpha(PopSub, 200), 0);
        }
    }

    // ================================================================ status card

    void Divider(Graphics g, int L, int R, float y)
    {
        using (Pen p = new Pen(PopLine, 1)) g.DrawLine(p, L, y, R, y);
    }

    void DrawCard(Graphics g, int centerX, int bottomY)
    {
        int w = Theme.Px(330), pad = Theme.Px(16);
        Limits.Info lim = Limits.Get();
        List<Sess> live = LiveSessions();
        int rows = Math.Min(3, live.Count);
        int headH = Theme.Px(52), secGap = Theme.Px(12);
        int limH = lim.Any ? Theme.Px(22) + Theme.Px(44) * ((lim.FivePct >= 0 ? 1 : 0) + (lim.WeekPct >= 0 ? 1 : 0)) : Theme.Px(46);
        int needH = Theme.Px(44);
        int sessH = Theme.Px(40);
        int footH = Theme.Px(22);
        int h = pad + headH + secGap + (limH > 0 ? limH + secGap : 0) + needH + secGap
              + Theme.Px(20) + Math.Max(1, rows) * sessH + secGap + footH + pad - Theme.Px(4);
        Rectangle r = Frame(g, w, h, centerX, bottomY, false);
        lastCard = new Rectangle(r.X, r.Y, r.Width, r.Height + Theme.Px(10));
        int L = r.X + pad, R = r.Right - pad;
        float cy = r.Y + pad;
        Mood m = CurrentMood();
        Color mc = m == Mood.Happy || m == Mood.Excited ? Theme.Green : m == Mood.Bored || m == Mood.Hungry ? Theme.Red :
                   m == Mood.Sleepy ? Theme.Blue : m == Mood.Busy ? Theme.Yellow : Theme.Accent;

        // ---- header: avatar · name · mood · level / xp
        int av = headH;
        RectangleF avr = new RectangleF(R - av, cy, av, av);
        FillRound(g, PopRaised, avr, Theme.Px(12));
        int[] accRows = { 0, 4, 0, 2, 1, 2, 2, 4 };
        int accH = accRows[EffAcc()];
        int c = Math.Max(2, Math.Min((av - Theme.Px(12)) / 12, (av - Theme.Px(10)) / (8 + accH)));
        Pose fp = new Pose(); fp.Reset();
        fp.Eyes = m == Mood.Happy || m == Mood.Excited ? Sprite.EyeHappy : m == Mood.Sleepy ? Sprite.EyeClosed :
                  m == Mood.Bored ? Sprite.EyeSad : (frame % 90 < 4 ? Sprite.EyeClosed : Sprite.EyeOpen);
        if (m == Mood.Happy || m == Mood.Excited) fp.Mouth = Sprite.MouthSmile;
        g.SmoothingMode = SmoothingMode.None;
        PixelOffsetMode pom = g.PixelOffsetMode;
        g.PixelOffsetMode = PixelOffsetMode.None;
        Sprite.Draw(g, (int)avr.X + (av - 12 * c) / 2, (int)avr.Y + (av - (8 + accH) * c) / 2 + accH * c, c, fp, Skins.All[Cfg.Skin], EffAcc(), frame);
        g.PixelOffsetMode = pom;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int tx = R - av - Theme.Px(12);
        int into, need;
        int level = Cfg.Level(out into, out need);
        string lv = "Lv " + level;
        SizeF lvs = Meas(g, lv, F(8.5f, true));
        RectangleF lvr = new RectangleF(L, cy + Theme.Px(2), lvs.Width + Theme.Px(16), Theme.Px(22));
        FillRound(g, Theme.Accent, lvr, lvr.Height / 2);
        Txt(g, lv, F(8.5f, true), lvr, Color.White, 1);

        Txt(g, Cfg.Name, F(13f, true), new RectangleF(lvr.Right + Theme.Px(8), cy - Theme.Px(2), tx - lvr.Right - Theme.Px(8), Theme.Px(28)), PopFg, 0);
        string ms = Config.MoodName(m);
        SizeF mss = Meas(g, ms, F(9f, false));
        float dot = Theme.Px(8);
        using (SolidBrush db = new SolidBrush(mc)) g.FillEllipse(db, tx - dot, cy + Theme.Px(33), dot, dot);
        Txt(g, ms, F(9f, false), new RectangleF(tx - dot - Theme.Px(6) - mss.Width - 2, cy + Theme.Px(27), mss.Width + 2, Theme.Px(20)), mc, 0);
        // xp bar under the level pill, to the left of the mood
        float xpR = tx - dot - Theme.Px(14) - mss.Width;
        RectangleF xb = new RectangleF(L, cy + Theme.Px(34), Math.Max(Theme.Px(40), xpR - L - Theme.Px(70)), Theme.Px(5));
        Bar(g, xb, into * 100.0 / need, Theme.Accent, true);
        Txt(g, into + "/" + need + " XP", F(7.5f, false), new RectangleF(xb.Right + Theme.Px(6), cy + Theme.Px(27), Theme.Px(70), Theme.Px(20)), PopSub, 2);
        cy += headH + secGap;

        // ---- sessions
        Divider(g, L, R, cy - secGap / 2f);
        Txt(g, "الجلسات", F(8.5f, true), new RectangleF(L, cy, R - L, Theme.Px(18)), PopSub, 0);
        if (live.Count > 0) Txt(g, "اكبس على جلسة لتروح عليها", F(7.5f, false), new RectangleF(L, cy, R - L, Theme.Px(18)), Alpha(PopSub, 170), 2);
        cardRows = new List<KeyValuePair<RectangleF, string>>();
        cy += Theme.Px(20);
        if (live.Count == 0)
        {
            Txt(g, "Claude مرتاح هلق، ما في شغل", F(9f, false), new RectangleF(L, cy, R - L, sessH), PopSub, 0);
            cy += sessH;
        }
        for (int i = 0; i < rows; i++)
        {
            Sess s = live[i];
            RectangleF rowR = new RectangleF(L - Theme.Px(6), cy - Theme.Px(3), R - L + Theme.Px(12), sessH - Theme.Px(2));
            cardRows.Add(new KeyValuePair<RectangleF, string>(rowR, s.Id));
            if (hoverRowId == s.Id) FillRound(g, PopRaised, rowR, Theme.Px(8));
            string st; Color sc;
            switch (s.State)
            {
                case "working": st = "عم يشتغل · " + Elapsed(s.Since); sc = Theme.Yellow; break;
                case "waiting": st = s.Detail == "question" ? "عنده سؤال" : "ناطر موافقتك"; sc = Theme.Red; break;
                case "done": st = "خلص · " + Ago(s.Ticks); sc = Theme.Green; break;
                case "idle": st = "جاهز"; sc = PopSub; break;
                default: st = "واقف"; sc = PopSub; break;
            }
            if (s.AgentCount > 0) st += " · " + s.AgentCount + " وكيل";
            float d = Theme.Px(8);
            using (SolidBrush db = new SolidBrush(sc)) g.FillEllipse(db, R - d, cy + Theme.Px(7), d, d);
            SizeF sts = Meas(g, st, F(8f, true));
            RectangleF pill = new RectangleF(L, cy + (sessH - Theme.Px(22)) / 2f - Theme.Px(2), sts.Width + Theme.Px(16), Theme.Px(22));
            FillRound(g, Alpha(sc, 38), pill, pill.Height / 2);
            Txt(g, st, F(8f, true), pill, Color.FromArgb(255, Math.Min(255, sc.R + 30), Math.Min(255, sc.G + 30), Math.Min(255, sc.B + 30)), 1);
            float nameR = R - d - Theme.Px(8), nameL = pill.Right + Theme.Px(10);
            Txt(g, s.Project, F(9.5f, true), new RectangleF(nameL, cy, nameR - nameL, Theme.Px(20)), PopFg, 0);
            SessionUsage su = Usage.Snap.For(s.Id);
            string meta = "";
            if ((s.State == "working" || s.State == "waiting") && s.Tool != "") meta = s.Tool;
            else if (su != null && su.Model != "") meta = Usage.Pretty(su.Model) + " · سياق " + Usage.Tokens(su.Context);
            if (meta != "")
                Txt(g, meta, s.State == "working" && s.Tool != "" ? Theme.MonoFont() : F(8f, false), new RectangleF(nameL, cy + Theme.Px(19), nameR - nameL, Theme.Px(16)), PopSub, 0);
            cy += sessH;
        }

        cy += secGap;

        // ---- plan limits (from the status line)
        if (lim.Any)
        {
            Divider(g, L, R, cy - secGap / 2f);
            Txt(g, "حدود الخطة", F(8.5f, true), new RectangleF(L, cy, R - L, Theme.Px(18)), PopSub, 0);
            if (lim.Updated != DateTime.MinValue)
                Txt(g, "آخر تحديث " + Ago(lim.Updated.ToUniversalTime().Ticks), F(7.5f, false), new RectangleF(L, cy, R - L, Theme.Px(18)), Alpha(PopSub, 170), 2);
            cy += Theme.Px(22);
            LimitRow(g, L, R, ref cy, "حد الـ 5 ساعات", lim.FivePct, lim.FiveReset);
            LimitRow(g, L, R, ref cy, "الحد الأسبوعي", lim.WeekPct, lim.WeekReset);
            cy += secGap;
        }
        else
        {
            Divider(g, L, R, cy - secGap / 2f);
            Txt(g, "حدود الخطة", F(8.5f, true), new RectangleF(L, cy, R - L, Theme.Px(18)), PopSub, 0);
            Txt(g, "لسا ما وصلت أرقام · بتوصل لما تستعمل Claude Code بالطرفية", F(8f, false), new RectangleF(L, cy + Theme.Px(20), R - L, Theme.Px(18)), Alpha(PopSub, 190), 0);
            cy += Theme.Px(46) + secGap;
        }

        // ---- needs: three compact meters
        Divider(g, L, R, cy - secGap / 2f);
        string[] names = { "سعادة", "طاقة", "شبع" };
        double[] vals = { Cfg.Happy, Cfg.Energy, Cfg.Full };
        int[] icons = { IcoHeart, IcoBolt, IcoCookie };
        Color[] cols = { Color.FromArgb(236, 104, 136), Theme.Yellow, Color.FromArgb(206, 150, 90) };
        float colW = (R - L - 2 * Theme.Px(14)) / 3f;
        for (int i = 0; i < 3; i++)
        {
            float cR = R - i * (colW + Theme.Px(14));
            float cL = cR - colW;
            int ip = Math.Max(2, Theme.Px(1.6f));
            Size isz = IconSize(icons[i], ip);
            g.SmoothingMode = SmoothingMode.None;
            DrawPixIcon(g, icons[i], (int)cR - isz.Width, (int)cy + (Theme.Px(20) - isz.Height) / 2, ip);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Txt(g, names[i], F(8.5f, false), new RectangleF(cL, cy, colW - isz.Width - Theme.Px(6), Theme.Px(20)), PopSub, 0);
            int v = (int)Math.Round(vals[i]);
            Txt(g, v.ToString(), F(9f, true), new RectangleF(cL, cy, colW, Theme.Px(20)), v < 25 ? Theme.Red : PopFg, 2);
            Bar(g, new RectangleF(cL, cy + Theme.Px(26), colW, Theme.Px(5)), vals[i], vals[i] < 25 ? Theme.Red : cols[i], true);
        }
        cy += needH - Theme.Px(6);

        // ---- footer
        cy += secGap - Theme.Px(6);
        Divider(g, L, R, cy - secGap / 2f + Theme.Px(2));
        List<KeyValuePair<int, string>> chips = new List<KeyValuePair<int, string>>();
        chips.Add(new KeyValuePair<int, string>(IcoCheck, "اليوم " + Cfg.DoneToday));
        if (Usage.Snap.Ready && Usage.Snap.Today.Total > 0) chips.Add(new KeyValuePair<int, string>(IcoSpark, Usage.Tokens(Usage.Snap.Today.Total)));
        if (StreakNow() > 0) chips.Add(new KeyValuePair<int, string>(IcoFlame, StreakNow() + (StreakNow() == 1 ? " يوم" : " أيام")));
        if (PomoActive) chips.Add(new KeyValuePair<int, string>(IcoTomato, (Cfg.PomoPhase == 2 ? "استراحة " : "") + PomoLeft()));
        float cx = R;
        int cp = Math.Max(2, Theme.Px(1.5f));
        foreach (KeyValuePair<int, string> ch in chips)
        {
            SizeF chs = Meas(g, ch.Value, F(8.5f, false));
            Size isz = IconSize(ch.Key, cp);
            float cw = isz.Width + Theme.Px(5) + chs.Width;
            if (cx - cw < L) break;
            g.SmoothingMode = SmoothingMode.None;
            DrawPixIcon(g, ch.Key, (int)(cx - isz.Width), (int)cy + (footH - isz.Height) / 2, cp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Txt(g, ch.Value, F(8.5f, false), new RectangleF(cx - cw, cy, chs.Width + 1, footH), PopSub, 2);
            cx -= cw + Theme.Px(16);
        }
    }

    /// Small always-on card next to the pet with the plan limits.
    void DrawLimitsHud(Graphics g)
    {
        Limits.Info li = Limits.Get();
        // one short row so it stays below speech bubbles: [5 ساعات ▬▬ 86%] [أسبوعي ▬▬ 21%]
        int w = li.Any ? Theme.Px(214) : Theme.Px(124), gap = Theme.Px(10);
        int h = Theme.Px(26);
        int sprL = SpriteOx(), sprR = sprL + 12 * S;
        int x = sprL - gap - w;
        if (px + x < wa.Left + Theme.Px(4)) x = sprR + gap;
        int y = H - h - Theme.Px(4);
        lastHud = new Rectangle(x, y, w, h);
        Mark(new Rectangle(x - Theme.Px(8), y - Theme.Px(8), w + Theme.Px(16), h + Theme.Px(16)));

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        RectangleF r = new RectangleF(x + 0.5f, y + 0.5f, w - 1, h - 1);
        float rad = Theme.Px(10);
        for (int i = 4; i >= 1; i--)
            FillRound(g, Color.FromArgb(8 + (4 - i) * 5, 0, 0, 0), new RectangleF(r.X - i, r.Y - i + Theme.Px(2), r.Width + 2 * i, r.Height + 2 * i), rad + i);
        FillRound(g, Color.FromArgb(240, 34, 32, 30), r, rad);
        using (Pen pen = new Pen(PopLine, 1)) using (GraphicsPath p = RoundRect(r, rad)) g.DrawPath(pen, p);

        int pad = Theme.Px(9), L = x + pad, R = x + w - pad;
        if (!li.Any)
        {
            Txt(g, "حدود الخطة: —", F(8f, true), new RectangleF(L, y, R - L, h), PopSub, 1);
            return;
        }
        float half = (R - L - Theme.Px(12)) / 2f;
        HudCell(g, R - half, R, y, h, "5 ساعات", li.FivePct);
        using (Pen sep = new Pen(PopLine, 1)) g.DrawLine(sep, R - half - Theme.Px(6), y + Theme.Px(6), R - half - Theme.Px(6), y + h - Theme.Px(6));
        HudCell(g, L, L + half, y, h, "أسبوعي", li.WeekPct);
    }

    void HudCell(Graphics g, float l, float r, int y, int h, string name, double pct)
    {
        if (pct < 0) return;
        string p = Math.Round(pct) + "%";
        SizeF ns = Meas(g, name, F(7.5f, true)), ps = Meas(g, p, F(8f, true));
        Txt(g, name, F(7.5f, true), new RectangleF(r - ns.Width - 1, y, ns.Width + 2, h), PopSub, 0);
        Txt(g, p, F(8f, true), new RectangleF(l, y, ps.Width + 2, h), pct >= 75 ? LimitColor(pct) : PopFg, 2);
        float bl = l + ps.Width + Theme.Px(5), br = r - ns.Width - Theme.Px(5);
        if (br - bl > 6) Bar(g, new RectangleF(bl, y + h / 2f - Theme.Px(2), br - bl, Theme.Px(4)), pct, LimitColor(pct), true);
    }

    /// End-of-day recap: tasks, time, longest task and the projects worked on.
    void DrawSummary(Graphics g, int centerX, int bottomY)
    {
        List<HistItem> today = History(1);
        int total = 0;
        HistItem longest = null;
        Dictionary<string, int> per = new Dictionary<string, int>();
        foreach (HistItem h in today)
        {
            total += h.Seconds;
            if (longest == null || h.Seconds > longest.Seconds) longest = h;
            int v; per.TryGetValue(h.Project, out v); per[h.Project] = v + h.Seconds;
        }
        List<KeyValuePair<string, int>> top = new List<KeyValuePair<string, int>>(per);
        top.Sort((a, b) => b.Value.CompareTo(a.Value));
        int shown = Math.Min(4, top.Count);

        int w = Theme.Px(330), pad = Theme.Px(16);
        int h0 = pad + Theme.Px(30) + Theme.Px(66) + Theme.Px(12) + (longest != null ? Theme.Px(30) : 0)
               + Theme.Px(22) + Math.Max(1, shown) * Theme.Px(30) + Theme.Px(24) + pad;
        Rectangle r = Frame(g, w, h0, centerX, bottomY, false);
        int L = r.X + pad, R = r.Right - pad;
        float cy = r.Y + pad;

        Badge(g, IcoStar + 100, Theme.Accent, R - Theme.Px(28), (int)cy - Theme.Px(2), Theme.Px(28));
        Txt(g, "ملخص اليوم", F(12f, true), new RectangleF(L, cy - Theme.Px(2), R - L - Theme.Px(38), Theme.Px(26)), PopFg, 0);
        Txt(g, DateTime.Now.ToString("d/M"), F(8f, false), new RectangleF(L, cy, R - L, Theme.Px(24)), PopSub, 2);
        cy += Theme.Px(34);

        // three stat tiles
        string[] vals = { today.Count.ToString(), Dur(total), Usage.Snap.Ready ? Usage.Tokens(Usage.Snap.Today.Total) : "…" };
        string[] lbl = { "مهام خلصت", "وقت الشغل", "توكنات" };
        float tw = (R - L - 2 * Theme.Px(8)) / 3f;
        for (int i = 0; i < 3; i++)
        {
            RectangleF t = new RectangleF(R - (i + 1) * tw - i * Theme.Px(8), cy, tw, Theme.Px(58));
            FillRound(g, PopRaised, t, Theme.Px(10));
            Txt(g, vals[i], F(13f, true), new RectangleF(t.X, t.Y + Theme.Px(4), t.Width, Theme.Px(30)), PopFg, 1);
            Txt(g, lbl[i], F(8f, false), new RectangleF(t.X, t.Y + Theme.Px(32), t.Width, Theme.Px(20)), PopSub, 1);
        }
        cy += Theme.Px(66) + Theme.Px(12);

        if (longest != null)
        {
            Txt(g, "أطول مهمة", F(8.5f, false), new RectangleF(L, cy, R - L, Theme.Px(22)), PopSub, 0);
            Txt(g, longest.Project + " · " + Dur(longest.Seconds), F(9f, true), new RectangleF(L, cy, (R - L) * 0.7f, Theme.Px(22)), PopFg, 2);
            cy += Theme.Px(30);
        }
        Divider(g, L, R, cy - Theme.Px(4));
        Txt(g, "حسب المشروع", F(8.5f, true), new RectangleF(L, cy, R - L, Theme.Px(18)), PopSub, 0);
        cy += Theme.Px(22);
        if (shown == 0) { Txt(g, "ما في مهام مسجّلة اليوم", F(9f, false), new RectangleF(L, cy, R - L, Theme.Px(24)), PopSub, 0); cy += Theme.Px(30); }
        int max = shown > 0 ? Math.Max(1, top[0].Value) : 1;
        for (int i = 0; i < shown; i++)
        {
            Txt(g, top[i].Key, F(9f, true), new RectangleF(R - Theme.Px(130), cy, Theme.Px(130), Theme.Px(18)), PopFg, 0);
            Txt(g, Dur(top[i].Value), F(8f, false), new RectangleF(L, cy, Theme.Px(70), Theme.Px(18)), PopSub, 2);
            Bar(g, new RectangleF(L + Theme.Px(76), cy + Theme.Px(7), R - L - Theme.Px(76) - Theme.Px(138), Theme.Px(5)), top[i].Value * 100.0 / max, Theme.Accent, true);
            cy += Theme.Px(30);
        }
        Txt(g, "اكبس لتسكّر", F(7.5f, false), new RectangleF(L, cy, R - L, Theme.Px(20)), Alpha(PopSub, 160), 1);
    }

    void LimitRow(Graphics g, int L, int R, ref float cy, string name, double pct, DateTime reset)
    {
        if (pct < 0) return;
        Txt(g, name, F(9.5f, true), new RectangleF(L, cy, R - L, Theme.Px(20)), PopFg, 0);
        string right = Limits.ResetText(reset);
        string p = Math.Round(pct) + "%";
        SizeF psz = Meas(g, p, F(9.5f, true));
        Txt(g, p, F(9.5f, true), new RectangleF(L, cy, psz.Width + 2, Theme.Px(20)), pct >= 75 ? LimitColor(pct) : PopFg, 2);
        Txt(g, right, F(8f, false), new RectangleF(L + psz.Width + Theme.Px(10), cy, (R - L) / 2f, Theme.Px(20)), PopSub, 2);
        Bar(g, new RectangleF(L, cy + Theme.Px(25), R - L, Theme.Px(6)), pct, LimitColor(pct), true);
        cy += Theme.Px(44);
    }
}
