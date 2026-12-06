// The settings window: dark, right-to-left, with a live preview of the pet.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class PageHeader : UiControl
{
    public string Title, Subtitle;
    public PageHeader(string t, string s) { Title = t; Subtitle = s; Height = Theme.Px(62); Cursor = Cursors.Default; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        Theme.Text(g, Title, Theme.Font(17f, true), new Rectangle(0, 0, Width, Theme.Px(34)), Theme.Fg, 0, false);
        Theme.Text(g, Subtitle, Theme.Font(9.5f, false), new Rectangle(0, Theme.Px(36), Width, Theme.Px(22)), Theme.Sub, 0, false);
    }
}

class HintBox : UiControl
{
    public HintBox(string text, int height) { Text = text; Height = Theme.Px(height); Cursor = Cursors.Default; }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.Fill(g, Color.FromArgb(46, 36, 32), r, Theme.Px(10));
        Theme.Fill(g, Theme.Accent, new Rectangle(Width - Theme.Px(5), Theme.Px(10), Theme.Px(3), Height - Theme.Px(20)), 1.5f);
        Theme.Text(g, Text, Theme.Font(9.5f, false), new Rectangle(Theme.Px(14), Theme.Px(10), Width - Theme.Px(32), Height - Theme.Px(16)),
            Color.FromArgb(230, 200, 186), 0, true);
    }
}

class SectionLabel : UiControl
{
    public SectionLabel(string t) { Text = t; Height = Theme.Px(28); Cursor = Cursors.Default; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        Theme.Text(e.Graphics, Text, Theme.Font(10f, true), new Rectangle(0, 0, Width, Height), Theme.Fg, 0, false);
    }
}

/// Card with a status line and an action button on the left (used for the hooks link).
class ActionCard : UiControl
{
    public string Title, Hint;
    public Color Dot;
    public readonly FlatButton Button;

    public ActionCard()
    {
        Height = Theme.Px(66);
        Cursor = Cursors.Default;
        Button = new FlatButton("", true);
        Button.BackColor = Theme.Card;
        Controls.Add(Button);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Button != null) Button.SetBounds(Theme.Px(14), (Height - Theme.Px(36)) / 2, Theme.Px(110), Theme.Px(36));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Theme.Fill(g, Theme.Card, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(12));
        int pad = Theme.Px(16);
        Theme.Fill(g, Dot, new Rectangle(Width - pad - Theme.Px(10), Theme.Px(15), Theme.Px(10), Theme.Px(10)), Theme.Px(5));
        Rectangle tr = new Rectangle(Theme.Px(140), Theme.Px(8), Width - Theme.Px(140) - pad - Theme.Px(18), Theme.Px(24));
        Theme.Text(g, Title, Theme.Font(10.5f, true), tr, Theme.Fg, 0, false);
        Theme.Text(g, Hint, Theme.Font(8.5f, false), new Rectangle(Theme.Px(140), Theme.Px(34), Width - Theme.Px(140) - pad, Theme.Px(22)), Theme.Sub, 0, false);
    }
}

/// A card holding a single-line text box.
class TextRow : UiControl
{
    public readonly TextBox Box;
    public string Title, Hint;

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Box.BackColor = Enabled ? Theme.CardHover : Theme.Card;
        Invalidate();
    }

    public TextRow(string title, string value)
    {
        Title = title;
        Height = Theme.Px(52);
        Cursor = Cursors.Default;
        Box = new TextBox();
        Box.BorderStyle = BorderStyle.None;
        Box.BackColor = Theme.CardHover;
        Box.ForeColor = Theme.Fg;
        Box.Font = Theme.Font(11f, true);
        Box.Text = value;
        Box.MaxLength = 20;
        Box.TextAlign = HorizontalAlignment.Center;
        Controls.Add(Box);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Box != null) Box.SetBounds(Theme.Px(24), (Height - Box.PreferredHeight) / 2, Width / 2 - Theme.Px(24), Box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Theme.Fill(g, Theme.Card, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(12));
        Theme.Fill(g, Enabled ? Theme.CardHover : Theme.Card, new Rectangle(Theme.Px(12), Theme.Px(8), Width / 2, Height - Theme.Px(16)), Theme.Px(8));
        if (!Enabled) Theme.Stroke(g, Theme.Border, new RectangleF(Theme.Px(12), Theme.Px(8), Width / 2, Height - Theme.Px(16)), Theme.Px(8), 1);
        Color fg = Enabled ? Theme.Fg : Theme.Sub;
        Rectangle tr = new Rectangle(Width / 2 + Theme.Px(20), 0, Width / 2 - Theme.Px(36), Height);
        if (Hint == null) Theme.Text(g, Title, Theme.Font(10f, false), tr, fg, 0, false);
        else
        {
            Theme.Text(g, Title, Theme.Font(10f, false), new Rectangle(tr.X, Theme.Px(6), tr.Width, Theme.Px(22)), fg, 0, false);
            Theme.Text(g, Hint, Theme.Font(8.5f, false), new Rectangle(tr.X, Theme.Px(27), tr.Width, Theme.Px(18)), Theme.Sub, 0, false);
        }
    }
}

/// Big pomodoro display with a start/stop button.
class TimerCard : UiControl
{
    public string Time = "25:00", Phase = "جاهز";
    public Color Tint = Theme.Border;
    public readonly FlatButton Button;

    public TimerCard()
    {
        Height = Theme.Px(112);
        Cursor = Cursors.Default;
        Button = new FlatButton("ابدأ", true);
        Button.BackColor = Theme.Card;
        Controls.Add(Button);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Button != null) Button.SetBounds(Theme.Px(22), (Height - Theme.Px(40)) / 2, Theme.Px(120), Theme.Px(40));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Prep(g);
        g.Clear(BackColor);
        Theme.Fill(g, Theme.Card, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(14));
        Theme.Fill(g, Tint, new Rectangle(Width - Theme.Px(6), Theme.Px(16), Theme.Px(3), Height - Theme.Px(32)), 1.5f);
        int r = Width - Theme.Px(26);
        Theme.Text(g, Time, Theme.Font(30f, true), new Rectangle(Theme.Px(160), Theme.Px(10), r - Theme.Px(160), Theme.Px(60)), Theme.Fg, 0, false);
        Theme.Text(g, "بومودورو · " + Phase, Theme.Font(9.5f, false), new Rectangle(Theme.Px(160), Theme.Px(72), r - Theme.Px(160), Theme.Px(24)), Theme.Sub, 0, false);
    }
}

class SettingsForm : Form
{
    readonly PetForm pet;
    readonly Config cfg;
    readonly List<NavButton> navs = new List<NavButton>();
    readonly List<Panel> pages = new List<Panel>();
    readonly Timer refresh = new Timer();
    readonly List<Action> refreshers = new List<Action>();
    PetPreview sidePreview, bigPreview;
    SideInfo sideInfo;
    int contentW, sideW;

    class SideInfo : UiControl
    {
        public string Name, Mood;
        public SideInfo() { Height = Theme.Px(52); BackColor = Theme.Side; Cursor = Cursors.Default; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            Theme.Text(e.Graphics, Name, Theme.Font(13f, true), new Rectangle(0, 0, Width, Theme.Px(28)), Theme.Fg, 1, false);
            Theme.Text(e.Graphics, Mood, Theme.Font(9f, false), new Rectangle(0, Theme.Px(28), Width, Theme.Px(20)), Theme.Accent, 1, false);
        }
    }

    public SettingsForm(PetForm pet)
    {
        this.pet = pet;
        cfg = pet.Cfg;
        Text = "إعدادات " + cfg.Name;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
        Font = Theme.Font(9.5f, false);
        RightToLeft = RightToLeft.Yes;
        ClientSize = new Size(Theme.Px(860), Theme.Px(700));
        try { Icon = Sprite.MakeIcon(Skins.All[cfg.Skin], 0, Color.Empty); } catch { }

        sideW = Theme.Px(220);
        contentW = ClientSize.Width - sideW;

        BuildSide();
        pages.Add(BuildGeneral());
        pages.Add(BuildLook());
        pages.Add(BuildActions());
        pages.Add(BuildStatus());
        pages.Add(BuildUsage());
        pages.Add(BuildFocus());
        pages.Add(BuildStats());
        pages.Add(BuildWeek());
        pages.Add(BuildSounds());
        pages.Add(BuildCollection());
        foreach (Panel pg in pages) Viewport(pg).Fit();
        Select(0);

        // the wheel goes to the focused control, so the form routes it to the page under the mouse
        wheel = new WheelFilter(this);
        Application.AddMessageFilter(wheel);
        FormClosed += (s, e) => Application.RemoveMessageFilter(wheel);

        refresh.Interval = 500;
        refresh.Tick += (s, e) => { foreach (Action a in refreshers) a(); };
        refresh.Start();
        FormClosed += (s, e) => refresh.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitle(Handle);
    }

    void Changed() { cfg.Touch(); }

    // ------------------------------------------------------------ sidebar

    void BuildSide()
    {
        Panel side = new Panel();
        side.BackColor = Theme.Side;
        side.SetBounds(contentW, 0, sideW, ClientSize.Height);
        Controls.Add(side);

        sidePreview = new PetPreview();
        sidePreview.BackColor = Theme.Side;
        sidePreview.Floor = Theme.Card;
        sidePreview.SkinIndex = cfg.Skin; sidePreview.Acc = cfg.Accessory;
        sidePreview.SetBounds(Theme.Px(16), Theme.Px(18), sideW - Theme.Px(32), Theme.Px(130));
        side.Controls.Add(sidePreview);

        sideInfo = new SideInfo();
        sideInfo.SetBounds(Theme.Px(10), Theme.Px(156), sideW - Theme.Px(20), Theme.Px(52));
        side.Controls.Add(sideInfo);
        refreshers.Add(() =>
        {
            sideInfo.Name = cfg.Name;
            sideInfo.Mood = Config.MoodName(pet.CurrentMood()) + " · " + Config.ModeNames[(int)cfg.Mode];
            sideInfo.Invalidate();
        });

        string[] names = { "عام", "الشكل", "الحركات", "حالة الوكيل", "الاستهلاك", "تركيز", "حالته", "الأسبوع", "الأصوات", "مجموعته" };
        string[] glyphs = { "⚙", "✿", "✦", "✻", "▤", "◷", "♥", "▦", "♪", "❖" };
        int y = Theme.Px(224);
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            NavButton nb = new NavButton(names[i], glyphs[i]);
            nb.Height = Theme.Px(38);
            nb.SetBounds(0, y, sideW, nb.Height);
            nb.Click += (s, e) => Select(idx);
            side.Controls.Add(nb);
            navs.Add(nb);
            y += nb.Height + Theme.Px(1);
        }

        FlatButton quit = new FlatButton("إطفاء " + "Clawd", false);
        quit.BackColor = Theme.Side;
        quit.SetBounds(Theme.Px(18), ClientSize.Height - Theme.Px(58), sideW - Theme.Px(36), Theme.Px(36));
        quit.Click += (s, e) =>
        {
            if (MessageBox.Show(this, "أكيد بدك تطفي البوت؟\nفيك ترجع تشغله من ClawdPet.exe", "Clawd", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes)
                pet.ExitApp();
        };
        side.Controls.Add(quit);
    }

    public void SelectPage(int i) { if (i >= 0 && i < pages.Count) Select(i); }

    static ScrollPage Viewport(Panel page) { return (ScrollPage)page.Parent; }

    WheelFilter wheel;

    class WheelFilter : IMessageFilter
    {
        readonly SettingsForm f;
        public WheelFilter(SettingsForm f) { this.f = f; }
        public bool PreFilterMessage(ref Message m) { return m.Msg == 0x020A && f.Wheel(m); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);

    bool Wheel(Message m)
    {
        if (IsDisposed || !Visible) return false;
        Control under = Control.FromChildHandle(WindowFromPoint(Cursor.Position));
        if (under == null || under.FindForm() != this) return false;
        foreach (Panel pg in pages)
        {
            ScrollPage sp = Viewport(pg);
            if (!sp.Visible || !sp.RectangleToScreen(sp.ClientRectangle).Contains(Cursor.Position)) continue;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            sp.ScrollBy(-delta * Theme.Px(70) / 120);
            return true;
        }
        return false;
    }

    void Select(int i)
    {
        for (int k = 0; k < pages.Count; k++) Viewport(pages[k]).Visible = k == i;
        Viewport(pages[i]).Fit();
        for (int k = 0; k < navs.Count; k++) { navs[k].Selected = k == i; navs[k].Invalidate(); }
    }

    Panel NewPage(string title, string sub, out int y, out int x, out int w)
    {
        ScrollPage sp = new ScrollPage(contentW, ClientSize.Height);
        sp.Visible = false;
        Controls.Add(sp);
        Panel p = sp.Content;
        x = Theme.Px(30); w = contentW - 2 * x; y = Theme.Px(24);
        PageHeader h = new PageHeader(title, sub);
        h.SetBounds(x, y, w, h.Height);
        p.Controls.Add(h);
        y += h.Height + Theme.Px(10);
        return p;
    }

    static T Put<T>(Panel p, T c, int x, ref int y, int w, int gap) where T : Control
    {
        c.SetBounds(x, y, w, c.Height);
        p.Controls.Add(c);
        y += c.Height + gap;
        return c;
    }

    /// Lays out controls in two columns, right column first (RTL).
    static void Grid(Panel p, Control[] items, int x, ref int y, int w, int gap)
    {
        Grid(p, items, x, ref y, w, gap, 2);
    }

    /// Lays out controls in N columns, right column first (RTL).
    static void Grid(Panel p, Control[] items, int x, ref int y, int w, int gap, int cols)
    {
        int colW = (w - (cols - 1) * gap) / cols;
        int rowH = 0;
        for (int i = 0; i < items.Length; i++)
        {
            int col = i % cols;
            int cx = x + w - (col + 1) * colW - col * gap;
            items[i].SetBounds(cx, y, colW, items[i].Height);
            p.Controls.Add(items[i]);
            rowH = Math.Max(rowH, items[i].Height);
            if (col == cols - 1 || i == items.Length - 1) { y += rowH + gap; rowH = 0; }
        }
    }

    ToggleRow Toggle(string title, string hint, bool value, Action<bool> set)
    {
        ToggleRow t = new ToggleRow(title, hint, value);
        t.Changed += (s, e) => { set(t.Checked); Changed(); };
        return t;
    }

    // ------------------------------------------------------------ pages

    Panel BuildGeneral()
    {
        int y, x, w;
        Panel p = NewPage("عام", "شخصيته وكيف بيتحرك على الشاشة", out y, out x, out w);
        int gap = Theme.Px(10);

        SegmentRow mode = Put(p, new SegmentRow("الوضع", Config.ModeNames, (int)cfg.Mode), x, ref y, w, Theme.Px(8));
        HintBox hint = Put(p, new HintBox(Config.ModeHints[(int)cfg.Mode], 46), x, ref y, w, Theme.Px(14));
        mode.Changed += (s, e) => { cfg.Mode = (Mode)mode.Selected; hint.Text = Config.ModeHints[mode.Selected]; Changed(); };
        refreshers.Add(() => { if (mode.Selected != (int)cfg.Mode) { mode.Selected = (int)cfg.Mode; hint.Text = Config.ModeHints[(int)cfg.Mode]; } });

        SegmentRow size = Put(p, new SegmentRow("الحجم", new[] { "صغير", "وسط", "كبير", "ضخم" }, cfg.Size), x, ref y, w, Theme.Px(8));
        size.Changed += (s, e) => { cfg.Size = size.Selected; Changed(); };
        SegmentRow speed = Put(p, new SegmentRow("سرعة المشي", new[] { "على مهله", "عادي", "مستعجل" }, cfg.Speed), x, ref y, w, Theme.Px(16));
        speed.Changed += (s, e) => { cfg.Speed = speed.Selected; Changed(); };

        ToggleRow startup = new ToggleRow("يشتغل مع ويندوز", "أول ما تفتح الجهاز", pet.IsStartup());
        startup.Changed += (s, e) => pet.SetStartup(startup.Checked);

        Grid(p, new Control[] {
            Toggle("خليه واقف بمكانه", "ما بيمشي على الشاشة", cfg.Still, v => cfg.Still = v),
            Toggle("عيونه بتلحق الماوس", "بيطلع وين ما تحرّك", cfg.EyesFollow, v => cfg.EyesFollow = v),
            Toggle("فيك ترميه", "اسحبه وفلّته وهو ماشي", cfg.Throwable, v => cfg.Throwable = v),
            Toggle("بيختفي بالشاشة الكاملة", "وقت الفيديو والألعاب", cfg.HideFullscreen, v => cfg.HideFullscreen = v),
            startup,
            Toggle("أفكار وفقاعات", "بيحكي شي صغير كل فترة", cfg.On("thoughts"), v => cfg.Set("thoughts", v)),
            Toggle("اختصارات الكيبورد", "Ctrl+Alt+C روح عالجلسة · Ctrl+Alt+H خبّي/رجّع", cfg.Hotkeys, v => { cfg.Hotkeys = v; pet.ApplyHotkeys(); }),
            Toggle("شيّك على التحديثات", "من GitHub كل 6 ساعات · النسخة " + Program.Version, cfg.UpdateCheck, v => cfg.UpdateCheck = v),
        }, x, ref y, w, gap);
        return p;
    }

    Panel BuildLook()
    {
        int y, x, w;
        Panel p = NewPage("الشكل", "لونه، اكسسواراته واسمه", out y, out x, out w);

        PetPreview pv = new PetPreview();
        pv.Height = Theme.Px(190);
        bigPreview = Put(p, pv, x, ref y, w, Theme.Px(14));
        bigPreview.SkinIndex = cfg.Skin; bigPreview.Acc = cfg.Accessory;

        int level = cfg.Level();
        SwatchRow skins = new SwatchRow("اللون", cfg.Skin);
        skins.Level = level;
        Put(p, skins, x, ref y, w, Theme.Px(10));
        ChoiceGrid acc = new ChoiceGrid("إكسسوار", Sprite.AccessoryNames, Sprite.AccessoryLevel, cfg.Accessory);
        acc.Level = level;
        Put(p, acc, x, ref y, w, Theme.Px(6));
        Put(p, new HintBox("الألوان والإكسسوارات المقفولة بتنفتح لما يكبر ليفله. هلق هو ليفل " + level + ".", 40), x, ref y, w, Theme.Px(14));
        TextRow name = Put(p, new TextRow("اسمه", cfg.Name), x, ref y, w, Theme.Px(10));
        Grid(p, new Control[] {
            Toggle("ليل ونهار", "طاقية نوم بالليل (إذا ما في إكسسوار)، ونعسان أسرع", cfg.DayNight, v => cfg.DayNight = v),
            Toggle("لبس المناسبات", "فانوس برمضان، قبعة حفلة بالعيد ورأس السنة وعيد ميلاده", cfg.Holidays, v => cfg.Holidays = v),
        }, x, ref y, w, Theme.Px(10));
        y += Theme.Px(6);
        Put(p, new SectionLabel("الطقس الحقيقي"), x, ref y, w, Theme.Px(6));
        WeatherCard wcard = new WeatherCard(pet);
        TextRow city = new TextRow("المدينة", cfg.WeatherCity);
        ToggleRow wt = Put(p, Toggle("خليه يعرف الطقس", "شمسية لما تشتي، طاقية صوف بالتلج، ونضارة بالشوب", cfg.Weather, v =>
        {
            cfg.Weather = v; pet.RefreshWeather();
            city.Enabled = v; city.Invalidate(); wcard.Invalidate();
        }), x, ref y, w, Theme.Px(8));
        Put(p, wcard, x, ref y, w, Theme.Px(8));
        Put(p, city, x, ref y, w, Theme.Px(10));
        city.Box.MaxLength = 40;
        city.Hint = "فاضي = حسب الإنترنت · Enter ليطبّق";
        city.Enabled = cfg.Weather;
        WeatherCard.Cue(city.Box, "حسب الإنترنت");
        Action applyCity = () =>
        {
            string c = city.Box.Text.Trim();
            if (c == cfg.WeatherCity) return;
            cfg.WeatherCity = c; Changed(); pet.ResetWeather(); wcard.Invalidate();
        };
        city.Box.Leave += (s, e) => applyCity();
        city.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; applyCity(); } };
        wcard.RefreshClicked += () => pet.RefreshWeather();
        refreshers.Add(wcard.Tick);

        Action sync = () =>
        {
            bigPreview.SkinIndex = sidePreview.SkinIndex = cfg.Skin;
            bigPreview.Acc = sidePreview.Acc = cfg.Accessory;
        };
        skins.Changed += (s, e) => { cfg.Skin = skins.Selected; sync(); Changed(); try { Icon = Sprite.MakeIcon(Skins.All[cfg.Skin], 0, Color.Empty); } catch { } };
        acc.Changed += (s, e) => { cfg.Accessory = acc.Selected; sync(); Changed(); };
        name.Box.TextChanged += (s, e) =>
        {
            string n = name.Box.Text.Trim();
            cfg.Name = n == "" ? "Clawd" : n;
            Text = "إعدادات " + cfg.Name;
            Changed();
        };
        return p;
    }

    Panel BuildCollection()
    {
        int y, x, w;
        Panel p = NewPage("مجموعته", "أغراض بيلاقيها وهو عم يتمشّى، كل كم ساعة شي", out y, out x, out w);
        HintBox count = Put(p, new HintBox("", 40), x, ref y, w, Theme.Px(12));
        CollectionGrid grid = Put(p, new CollectionGrid(cfg), x, ref y, w, Theme.Px(12));
        FlatButton look = new FlatButton("روح دوّر على شي هلق", true);
        look.Click += (s, e) => pet.Try(Act.Find);
        Put(p, look, x, ref y, Theme.Px(220), 0);
        string last = null;
        refreshers.Add(() =>
        {
            if (cfg.Collection == last) return;
            last = cfg.Collection;
            int have = 0;
            for (int i = 0; i < Collect.Count; i++) if (cfg.Found(i) > 0) have++;
            count.Text = "لاقى " + have + " من " + Collect.Count + (have == Collect.Count ? " — كمّلها كلها!" : "");
            grid.Invalidate();
        });
        return p;
    }

    Panel BuildActions()
    {
        int y, x, w;
        Panel p = NewPage("الحركات", "شو بيعمل لما يكون فاضي — اكبس «جرّب» لتشوفها هلق", out y, out x, out w);
        string[][] defs = {
            new[] { "dance", "رقص" }, new[] { "juggle", "لعب بالطابات" },
            new[] { "read", "يقرا كتاب" }, new[] { "sleep", "نوم" },
            new[] { "yawn", "تثاؤب" }, new[] { "wave", "يسلّم عليك" },
            new[] { "run", "ركض" }, new[] { "chase", "يلحق الماوس" },
            new[] { "peek", "يتخبى ويطلّ" }, new[] { "hiccup", "حازوقة" },
            new[] { "windows", "يمشي على النوافذ" }, new[] { "climb", "يتسلّق الحيط" },
            new[] { "coffee", "قهوة الصبح" }, new[] { "plane", "طيارة ورق" },
            new[] { "sneeze", "يعطس" }, new[] { "workout", "تمارين (وكل ساعة بيذكّرك)" },
            new[] { "whistle", "يصفّر ويتمشّى" }, new[] { "pounce", "ينقض عالماوس" },
            new[] { "slip", "يتزحلق عالنافذة لما تحرّكها" }, new[] { "friend", "صاحبه بيزوره" },
            new[] { "collect", "بيلاقي أغراض لمجموعته" }, new[] { "kick", "يركل (كاراتيه)" },
            new[] { "hookah", "يدخّن شيشة (أغلب الوقت بالمسا)" },
        };
        Act[] acts = { Act.Dance, Act.Juggle, Act.Read, Act.Sleep, Act.Yawn, Act.Wave, Act.Run, Act.Chase, Act.Peek, Act.Hiccup, Act.ClimbWindow, Act.Climb, Act.Coffee,
                       Act.Plane, Act.Sneeze, Act.Workout, Act.Whistle, Act.Pounce, Act.ClimbWindow, Act.Friend, Act.Find, Act.Kick, Act.Hookah };
        List<Control> rows = new List<Control>();
        for (int i = 0; i < defs.Length; i++)
        {
            string key = defs[i][0];
            Act a = acts[i];
            ToggleRow t = new ToggleRow(defs[i][1], null, cfg.On(key));
            t.TryText = "جرّب";
            t.Changed += (s, e) => { cfg.Set(key, t.Checked); Changed(); };
            t.TryClicked += (s, e) => pet.Try(a);
            rows.Add(t);
        }
        Grid(p, rows.ToArray(), x, ref y, w, Theme.Px(10));
        y += Theme.Px(6);
        Put(p, new SectionLabel("كيف تلعب معه"), x, ref y, w, Theme.Px(6));
        Put(p, new HintBox("اكبس عليه ليقفز · امسح فوقه بالماوس يمين وشمال لتداعبه · اسحبه وارميه (بيدوخ إذا ضربته قوي) · دبل كليك ليوريك حالته · مرّر الماوس فوقه لتشوف مزاجه.", 74), x, ref y, w, Theme.Px(10));
        Put(p, new SectionLabel("ألعاب"), x, ref y, w, Theme.Px(6));
        FlatButton snow = new FlatButton("ارميله كرة ثلج", false);
        snow.Click += (s, e) => pet.StartSnowball();
        FlatButton seek = new FlatButton("العب غمّيضة", false);
        seek.Click += (s, e) => pet.Try(Act.Hide);
        Grid(p, new Control[] { snow, seek }, x, ref y, w, Theme.Px(10));
        Put(p, new HintBox("كرة الثلج: اسحبها وارميها عليه، بيتفاداها أو بيمسكها أو بتجي فيه. الغمّيضة: بيتخبى وبتطلع بس عيونه من تحت، لاقيه واكبس عليه قبل دقيقة.", 60), x, ref y, w, 0);
        return p;
    }

    Panel BuildStatus()
    {
        int y, x, w;
        Panel p = NewPage("حالة الوكيل", "كيف بيخبرك شو عم يعمل Claude و Cursor و غيرن", out y, out x, out w);

        HookProvider selected = Providers.Parse(cfg.HookProvider);
        SegmentRow provider = Put(p, new SegmentRow("الوكيل", Providers.ShortNames, (int)selected), x, ref y, w, Theme.Px(10));
        HintBox guide = Put(p, new HintBox(Providers.Guide(selected), 88), x, ref y, w, Theme.Px(10));
        SectionLabel linked = Put(p, new SectionLabel(""), x, ref y, w, Theme.Px(6));

        ActionCard hooks = Put(p, new ActionCard(), x, ref y, w, Theme.Px(14));
        ToggleRow ap = null;
        SegmentRow aw = null;

        Action updApprove = () =>
        {
            HookProvider cur = Providers.Parse(cfg.HookProvider);
            bool ok = Providers.SupportsApprove(cur);
            if (ap != null)
            {
                ap.Enabled = ok;
                ap.Hint = ok
                    ? "اسمح / ارفض للأذونات، وخيارات الأسئلة كأزرار. إذا ما كبست، بيرجع يسألك بالترمينال بعد المهلة"
                    : "هالميزة لـ Claude Code و Codex بس (Codex: الأذونات بس، بدون الأسئلة). الموافقات بتضل جوا " + Providers.DisplayName(cur);
                ap.Invalidate();
            }
            if (aw != null) { aw.Enabled = ok; aw.Invalidate(); }
        };

        Action updHooks = () =>
        {
            HookProvider cur = Providers.Parse(cfg.HookProvider);
            bool on = Providers.IsInstalled(cur);
            bool full = Providers.IsFullyInstalled(cur);
            string name = Providers.DisplayName(cur);
            hooks.Title = full ? ("مربوط مع " + name + " ✓") : (on ? ("مربوط جزئياً مع " + name) : ("مش مربوط مع " + name));
            if (full) hooks.Hint = Providers.SupportsStatusLine(cur) ? "بيعرف حالة الجلسات وحدود الخطة" : "بيعرف حالة الجلسات";
            else if (on && Providers.SupportsStatusLine(cur)) hooks.Hint = "بيعرف حالة الجلسات · اكبس «اربط» كمان مرة لحدود الخطة";
            else hooks.Hint = "اربطه ليتابع جلسات هالوكيل";
            hooks.Dot = full ? Theme.Green : (on ? Theme.Accent : Theme.Red);
            hooks.Button.Text = full ? "افصل" : "اربط";
            hooks.Button.Primary = !full;
            hooks.Invalidate(); hooks.Button.Invalidate();
            string summary = Providers.ConnectedSummary();
            linked.Text = summary == "" ? "ما في وكيل مربوط لهلق" : ("مربوط: " + summary);
            linked.Invalidate();
            guide.Text = Providers.Guide(cur);
            guide.Invalidate();
            updApprove();
        };
        updHooks();
        refreshers.Add(updHooks);
        provider.Changed += (s, e) =>
        {
            cfg.HookProvider = Providers.Id((HookProvider)provider.Selected);
            Changed();
            updHooks();
        };
        hooks.Button.Click += (s, e) =>
        {
            HookProvider cur = Providers.Parse(cfg.HookProvider);
            bool full = Providers.IsFullyInstalled(cur);
            string name = Providers.DisplayName(cur);
            string q = full
                ? ("بدك تشيل ربط Clawd من " + name + "؟\nما بيتأثر باقي الوكلاء.")
                : Providers.ConnectPrompt(cur);
            if (MessageBox.Show(this, q, "Clawd", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) != DialogResult.Yes) return;
            if (full) Providers.Remove(cur);
            else if (!Providers.Install(cur, Application.ExecutablePath)) return;
            updHooks();
            if (!full && Providers.IsFullyInstalled(cur))
                MessageBox.Show(this, "تم الربط مع " + name + " ✓\n" +
                    (cur == HookProvider.Codex ? "لا تنسى /hooks وtrust جوا Codex." :
                     cur == HookProvider.Cursor ? "أعد تشغيل الـ Agent في Cursor." :
                     "أعد تشغيل جلسات " + name + " المفتوحة."),
                    "Clawd", MessageBoxButtons.OK, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        };

        SegmentRow wb = Put(p, new SegmentRow("فقاعة وقت الشغل", new[] { "كاملة", "مختصرة", "بس الدولاب" }, cfg.WorkBubble), x, ref y, w, Theme.Px(8));
        wb.Changed += (s, e) => { cfg.WorkBubble = wb.Selected; Changed(); };
        SegmentRow dh = Put(p, new SegmentRow("فقاعة «خلصت» بتضل", new[] { "10 ثواني", "30 ثانية", "لحتى اكبس عليها" }, cfg.DoneHold), x, ref y, w, Theme.Px(14));
        dh.Changed += (s, e) => { cfg.DoneHold = dh.Selected; Changed(); };

        // answering permissions from the bubble rewrites hooks for providers that support it
        Action rehook = () =>
        {
            cfg.Save();
            string exe = Application.ExecutablePath;
            foreach (HookProvider hp in Providers.All)
                if (Providers.SupportsApprove(hp) && Providers.IsInstalled(hp))
                    Providers.Install(hp, exe);
        };
        ap = Put(p, Toggle("جاوب من الفقاعة",
            "اسمح / ارفض للأذونات، وخيارات الأسئلة كأزرار. إذا ما كبست، بيرجع يسألك بالترمينال بعد المهلة",
            cfg.ApproveFromPet, v => { cfg.ApproveFromPet = v; rehook(); }), x, ref y, w, Theme.Px(8));
        aw = Put(p, new SegmentRow("مهلة الأزرار", new[] { "15 ثانية", "30 ثانية", "دقيقة" }, cfg.ApproveWait), x, ref y, w, Theme.Px(8));
        aw.Changed += (s, e) => { cfg.ApproveWait = aw.Selected; Changed(); rehook(); };
        updApprove();
        Grid(p, new Control[] {
            Toggle("دولاب التفكير", "ترس فوق راسه لما الوكيل عم يفكّر", cfg.On("thinking"), v => cfg.Set("thinking", v)),
            Toggle("يتفاعل مع الأخطاء", "بيطلع منه دخان لما أمر يفشل", cfg.On("errors"), v => cfg.Set("errors", v)),
            Toggle("احتفال على قد الشغلة", "الشغل الطويل احتفال أكبر ورقصة", cfg.On("bigparty"), v => cfg.Set("bigparty", v)),
            Toggle("يركض بين الكمبيوترات", "لما في ٣ جلسات أو أكتر شغّالين", cfg.On("busy"), v => cfg.Set("busy", v)),
        }, x, ref y, w, Theme.Px(10));
        Put(p, Toggle("نبّهني قبل ما أوصل للحد", "لما حد الـ 5 ساعات أو الأسبوعي يقطع 80% و95% (Claude بس)", cfg.LimitWarn, v => cfg.LimitWarn = v), x, ref y, w, Theme.Px(14));

        Grid(p, new Control[] {
            Toggle("صوت لما يخلص", null, cfg.SoundDone, v => cfg.SoundDone = v),
            Toggle("صوت لما يستنى موافقة", null, cfg.SoundWaiting, v => cfg.SoundWaiting = v),
            Toggle("إشعار ويندوز وهو مخفي", null, cfg.NotifyWin, v => cfg.NotifyWin = v),
            Toggle("لابتوب وقت الشغل", null, cfg.Laptop, v => cfg.Laptop = v),
            Toggle("عرض الوقت", null, cfg.ShowElapsed, v => cfg.ShowElapsed = v),
        }, x, ref y, w, Theme.Px(10));

        y += Theme.Px(4);
        int headY = y;
        Put(p, new SectionLabel("الجلسات"), x, ref y, w, Theme.Px(6));
        FlatButton clear = new FlatButton("مسح", false);
        clear.SetBounds(x, headY - Theme.Px(2), Theme.Px(80), Theme.Px(30));
        clear.Click += (s, e) => pet.ClearSessions();
        p.Controls.Add(clear);
        clear.BringToFront();
        SessionList list = new SessionList();
        list.Source = pet.LiveSessions;
        list.Height = Math.Max(Theme.Px(220), ClientSize.Height - y - Theme.Px(24));
        Put(p, list, x, ref y, w, 0);
        refreshers.Add(() => list.Invalidate());
        return p;
    }

    Panel BuildFocus()
    {
        int y, x, w;
        Panel p = NewPage("تركيز", "مؤقت بومودورو، وتذكير تاخد استراحة", out y, out x, out w);

        TimerCard tc = new TimerCard();
        Put(p, tc, x, ref y, w, Theme.Px(14));
        Action upd = () =>
        {
            if (pet.PomoActive)
            {
                tc.Time = pet.PomoLeft();
                tc.Phase = cfg.PomoPhase == 2 ? "استراحة" : "عم نركّز";
                tc.Tint = cfg.PomoPhase == 2 ? Theme.Green : Theme.Red;
                tc.Button.Text = "وقّف";
                tc.Button.Primary = false;
            }
            else
            {
                tc.Time = Config.PomoMinutes[cfg.PomoLen] + ":00";
                tc.Phase = "جاهز";
                tc.Tint = Theme.Border;
                tc.Button.Text = "ابدأ";
                tc.Button.Primary = true;
            }
            tc.Invalidate(); tc.Button.Invalidate();
        };
        upd();
        refreshers.Add(upd);
        tc.Button.Click += (s, e) => { pet.TogglePomo(); upd(); };

        SegmentRow len = Put(p, new SegmentRow("مدة التركيز", new[] { "15 دقيقة", "25 دقيقة", "45 دقيقة", "50 دقيقة" }, cfg.PomoLen), x, ref y, w, Theme.Px(8));
        len.Changed += (s, e) => { cfg.PomoLen = len.Selected; Changed(); upd(); };
        SegmentRow brk = Put(p, new SegmentRow("مدة الاستراحة", new[] { "5 دقايق", "10 دقايق", "15 دقيقة" }, cfg.PomoBreak), x, ref y, w, Theme.Px(16));
        brk.Changed += (s, e) => { cfg.PomoBreak = brk.Selected; Changed(); };

        Grid(p, new Control[] {
            Toggle("ذكّرني آخد استراحة", "لما Claude يضل شغّال فترة طويلة", cfg.BreakReminder, v => cfg.BreakReminder = v),
            Toggle("تحية كل يوم", "صباح الخير أول ما يطلع", cfg.Greet, v => cfg.Greet = v),
            Toggle("نبّهني بالليل", "إذا ضلّيت سهران بعد الساعة 1", cfg.NightNudge, v => cfg.NightNudge = v),
        }, x, ref y, w, Theme.Px(10));
        SegmentRow every = Put(p, new SegmentRow("ذكّرني كل", new[] { "30 دقيقة", "45 دقيقة", "ساعة", "ساعة ونص" }, cfg.BreakEvery), x, ref y, w, 0);
        every.Changed += (s, e) => { cfg.BreakEvery = every.Selected; Changed(); };
        return p;
    }

    Panel BuildUsage()
    {
        int y, x, w;
        Panel p = NewPage("الاستهلاك", "توكنات Claude Code اليوم، محسوبة من ملفات المحادثات على جهازك", out y, out x, out w);
        LimitsCard lc = Put(p, new LimitsCard(), x, ref y, w, Theme.Px(12));
        StatTile total = new StatTile("كل توكنات اليوم", Theme.Accent);
        StatTile fresh = new StatTile("مدخلات + مخرجات", Theme.Green);
        StatTile replies = new StatTile("ردود اليوم", Theme.Blue);
        Grid(p, new Control[] { total, fresh, replies }, x, ref y, w, Theme.Px(10), 3);
        y += Theme.Px(2);
        Put(p, new SectionLabel("آخر ٧ أيام"), x, ref y, w, Theme.Px(6));
        DayBars days = new DayBars();
        days.Height = Theme.Px(126);
        days.Source = () => Usage.Snap.Days;
        Put(p, days, x, ref y, w, Theme.Px(12));
        Put(p, new SectionLabel("حسب الموديل · اليوم"), x, ref y, w, Theme.Px(6));
        ModelList models = new ModelList();
        models.Source = () => Usage.Snap.ModelsToday;
        models.Height = Math.Max(Theme.Px(180), ClientSize.Height - y - Theme.Px(24));
        Put(p, models, x, ref y, w, 0);

        refreshers.Add(() =>
        {
            UsageSnapshot s = Usage.Snap;
            string wait = s.Ready ? null : "…";
            total.Value = wait ?? Usage.Tokens(s.Today.Total);
            replies.Value = wait ?? s.Today.Replies.ToString();
            fresh.Value = wait ?? Usage.Tokens(s.Today.In + s.Today.Out + s.Today.CacheW);
            total.Label = "كل التوكنات · " + (wait ?? Usage.Tokens(s.Today.CacheR)) + " كاش";
            foreach (Control c in new Control[] { lc, total, replies, fresh, days, models }) c.Invalidate();
        });
        return p;
    }

    Panel BuildSounds()
    {
        int y, x, w;
        Panel p = NewPage("الأصوات", "أصوات Clawd الخاصة (8-bit)، أو أصوات ويندوز", out y, out x, out w);
        SegmentRow pack = Put(p, new SegmentRow("نوع الأصوات", new[] { "Clawd 8-bit", "ويندوز", "بلا صوت" }, cfg.SoundPack), x, ref y, w, Theme.Px(8));
        pack.Changed += (s, e) => { cfg.SoundPack = pack.Selected; Changed(); };
        SegmentRow vol = Put(p, new SegmentRow("علوّ الصوت", new[] { "واطي", "وسط", "عالي" }, cfg.Volume), x, ref y, w, Theme.Px(14));
        vol.Changed += (s, e) => { cfg.Volume = vol.Selected; Changed(); global::Sfx.Play(cfg, "nudge"); };
        Put(p, Toggle("كتم كل الأصوات", "بيسكت كل شي لحد ما ترجّعها (من هون أو من قائمة الأيقونة)", cfg.Muted, v => cfg.Muted = v), x, ref y, w, Theme.Px(10));
        Grid(p, new Control[] {
            Toggle("أصوات صغيرة للحركات", "كبسة، نطّة، أكل، طابة", cfg.SfxSmall, v => cfg.SfxSmall = v),
            Toggle("صوت لما يخلص", null, cfg.SoundDone, v => cfg.SoundDone = v),
        }, x, ref y, w, Theme.Px(10));
        y += Theme.Px(4);
        Put(p, new SectionLabel("جرّب الأصوات"), x, ref y, w, Theme.Px(8));
        List<Control> bs = new List<Control>();
        for (int i = 0; i < global::Sfx.Names.Length; i++)
        {
            string n = global::Sfx.Names[i];
            FlatButton b = new FlatButton("▶  " + global::Sfx.Labels[i], false);
            b.Click += (s, e) => global::Sfx.Play(cfg, n);
            bs.Add(b);
        }
        Grid(p, bs.ToArray(), x, ref y, w, Theme.Px(8), 3);
        return p;
    }

    Panel BuildWeek()
    {
        int y, x, w;
        Panel p = NewPage("الأسبوع", "مهامك ووقت الشغل بآخر ٧ أيام", out y, out x, out w);
        StatTile tasks = new StatTile("مهام خلصت", Theme.Green);
        StatTile time = new StatTile("وقت الشغل", Theme.Accent);
        StatTile topP = new StatTile("أكتر مشروع", Theme.Blue);
        Grid(p, new Control[] { tasks, time, topP }, x, ref y, w, Theme.Px(10), 3);
        y += Theme.Px(2);
        Put(p, new SectionLabel("مهام كل يوم"), x, ref y, w, Theme.Px(6));
        DayBars days = new DayBars();
        days.Height = Theme.Px(120);
        days.Format = n => n.ToString();
        days.Source = () =>
        {
            long[] a = new long[7];
            foreach (HistItem h in pet.History(7))
            {
                int ago = (int)(DateTime.Now.Date - h.When.Date).TotalDays;
                if (ago >= 0 && ago < 7) a[6 - ago]++;
            }
            return a;
        };
        Put(p, days, x, ref y, w, Theme.Px(12));
        Put(p, new SectionLabel("الوقت على كل مشروع"), x, ref y, w, Theme.Px(6));
        ProjectList projects = new ProjectList();
        Func<List<KeyValuePair<string, int[]>>> perProject = () =>
        {
            Dictionary<string, int[]> m = new Dictionary<string, int[]>();
            foreach (HistItem h in pet.History(7))
            {
                int[] v;
                if (!m.TryGetValue(h.Project, out v)) { v = new int[2]; m[h.Project] = v; }
                v[0] += h.Seconds; v[1]++;
            }
            List<KeyValuePair<string, int[]>> l = new List<KeyValuePair<string, int[]>>(m);
            l.Sort((a, b) => b.Value[0].CompareTo(a.Value[0]));
            return l;
        };
        projects.Source = perProject;
        projects.Height = Theme.Px(150);
        Put(p, projects, x, ref y, w, Theme.Px(12));

        int[] hours = { 17, 18, 20, 22 };
        int hi = Array.IndexOf(hours, cfg.SummaryHour);
        SegmentRow when = new SegmentRow(null, new[] { "5 م", "6 م", "8 م", "10 م" }, hi < 0 ? 1 : hi);
        when.Height = Theme.Px(60);
        when.Changed += (s, e) => { cfg.SummaryHour = hours[when.Selected]; Changed(); };
        ToggleRow sum = Toggle("ملخص آخر النهار", "بيطلع لحاله بالوقت اللي بتختاره", cfg.Summary, v => cfg.Summary = v);
        Grid(p, new Control[] { sum, when }, x, ref y, w, Theme.Px(10));
        FlatButton now = new FlatButton("ورجيني ملخص اليوم", true);
        now.Click += (s, e) => pet.ShowSummary();
        Put(p, now, x, ref y, Theme.Px(200), 0);
        now.Left = x + w - now.Width;

        refreshers.Add(() =>
        {
            List<HistItem> h = pet.History(7);
            int secs = 0;
            foreach (HistItem i in h) secs += i.Seconds;
            tasks.Value = h.Count.ToString();
            time.Value = PetForm.Dur(secs);
            List<KeyValuePair<string, int[]>> l = perProject();
            topP.Value = l.Count > 0 ? l[0].Key : "—";
            foreach (Control c in new Control[] { tasks, time, topP, days, projects }) c.Invalidate();
        });
        return p;
    }

    Panel BuildStats()
    {
        int y, x, w;
        Panel p = NewPage("حالته", "مزاجه، شو بدّه، وقديش اشتغلتوا سوا", out y, out x, out w);
        MeterRow happy = Put(p, new MeterRow("سعادة", Color.FromArgb(232, 96, 128)), x, ref y, w, Theme.Px(6));
        MeterRow energy = Put(p, new MeterRow("طاقة", Theme.Yellow), x, ref y, w, Theme.Px(6));
        MeterRow full = Put(p, new MeterRow("شبع", Color.FromArgb(200, 144, 82)), x, ref y, w, Theme.Px(18));

        StatTile today = new StatTile("مهام خلصت اليوم", Theme.Green);
        StatTile total = new StatTile("كل المهام", Theme.Accent);
        StatTile pets = new StatTile("مرة داعبته", Color.FromArgb(232, 96, 128));
        StatTile feeds = new StatTile("كوكيز أكل", Color.FromArgb(200, 144, 82));
        StatTile level = new StatTile("المستوى", Theme.Yellow);
        StatTile streak = new StatTile("أيام ورا بعض", Color.FromArgb(240, 118, 40));
        Grid(p, new Control[] { level, streak, today, total, pets, feeds }, x, ref y, w, Theme.Px(12));
        y += Theme.Px(6);

        Put(p, new SectionLabel("دلّعه"), x, ref y, w, Theme.Px(8));
        FlatButton feed = new FlatButton("طعميه كوكيز", true);
        FlatButton pat = new FlatButton("داعبه", false);
        FlatButton dance = new FlatButton("خليه يرقص", false);
        FlatButton nap = new FlatButton("نوّمه / فيّقه", false);
        feed.Click += (s, e) => pet.Feed();
        pat.Click += (s, e) => { pet.PetIt(); cfg.Save(); };
        dance.Click += (s, e) => pet.Try(Act.Dance);
        nap.Click += (s, e) => pet.ToggleSleep();
        FlatButton[] bs = { feed, pat, dance, nap };
        int bw = (w - 3 * Theme.Px(10)) / 4;
        for (int i = 0; i < bs.Length; i++)
        {
            bs[i].SetBounds(x + w - (i + 1) * bw - i * Theme.Px(10), y, bw, Theme.Px(40));
            p.Controls.Add(bs[i]);
        }

        refreshers.Add(() =>
        {
            happy.Value = cfg.Happy; energy.Value = cfg.Energy; full.Value = cfg.Full;
            happy.Invalidate(); energy.Invalidate(); full.Invalidate();
            cfg.RollDay();
            today.Value = cfg.DoneToday.ToString(); total.Value = cfg.TotalDone.ToString();
            pets.Value = cfg.Pets.ToString(); feeds.Value = cfg.Feeds.ToString();
            int into, need;
            level.Value = "Lv " + cfg.Level(out into, out need);
            level.Label = "المستوى · خبرة " + into + " من " + need;
            streak.Value = pet.StreakNow().ToString();
            today.Invalidate(); total.Invalidate(); pets.Invalidate(); feeds.Invalidate(); level.Invalidate(); streak.Invalidate();
        });
        return p;
    }
}
