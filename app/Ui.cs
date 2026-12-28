using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Text.RegularExpressions;
using Button = AntdUI.Button;
using CheckBox = AntdUI.Checkbox;
namespace WwmTool;

static class Ui {
    public static readonly Color Bg = Color.FromArgb(18, 19, 21), Card = Color.FromArgb(28, 29, 32), Line = Color.FromArgb(78, 68, 49),
        Fg = Color.FromArgb(233, 225, 207), Dim = Color.FromArgb(164, 156, 140), Hot = Color.FromArgb(204, 172, 112), Good = Color.FromArgb(104, 190, 130),
        Bad = Color.FromArgb(232, 116, 104);

    public const string Serif = "Constantia";
    public static readonly Color Cinnabar = Color.FromArgb(164, 48, 38);
    public static readonly Color Ink = Color.FromArgb(28, 22, 8);

    public static void Look() {
        AntdUI.Config.IsDark = true;
        AntdUI.Config.Animation = false;
        AntdUI.Config.TextRenderingHighQuality = true;
        AntdUI.Style.SetPrimary(Hot);
    }

    public static Button Btn(string t, EventHandler f, bool main = false) => Dress(new Button(), t, f, main);
    public static Button InkBtn(string t, EventHandler f, bool main = false) => Dress(new InkButton(), t, f, main);

    static Button Dress(Button b, string t, EventHandler f, bool main) {
        b.Text = t;
        b.Font = new Font("Segoe UI Semibold", 10.5f);
        b.Radius = 3;
        b.BorderWidth = 1;
        b.WaveSize = 0;
        b.DefaultBack = Card;
        b.DefaultBorderColor = Line;
        b.Padding = new(6, 0, 6, 0);
        b.Margin = new(0, 0, 8, 8);
        b.Cursor = Cursors.Hand;
        b.AutoSizeMode = AntdUI.TAutoSize.Auto;
        Primary(b, main);
        if (f != null)
            b.Click += f;
        return b;
    }

    public static void Primary(Button b, bool main) {
        b.Type = main ? AntdUI.TTypeMini.Primary : AntdUI.TTypeMini.Default;
        b.ForeColor = main ? Ink : Fg;
    }

    // an on/off switch drawn in a list cell, shaped like the Play button: red and gold when on, dark ink when off; the cell still holds the words On and Off
    public static void PaintSwitch(DataGridViewCellPaintingEventArgs e, bool on, float k) {
        var g = e.Graphics;
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = 44 * k, h = 20 * k, x = e.CellBounds.X + (e.CellBounds.Width - w) / 2, y = e.CellBounds.Y + (e.CellBounds.Height - h) / 2;
        using (var path = PlayButton.Frame(new RectangleF(x, y, w, h), 5 * k))
        using (var fill = new SolidBrush(on ? Cinnabar : Bg))
        using (var edge = new Pen(on ? Hot : Line, 1.3f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        float cx = on ? x + w - 11 * k : x + 11 * k, cy = y + h / 2, r = 7 * k;
        using (var gem = new SolidBrush(on ? Hot : Dim))
            g.FillPolygon(gem, new[] { new PointF(cx - r, cy), new PointF(cx, cy - r), new PointF(cx + r, cy), new PointF(cx, cy + r) });
        g.SmoothingMode = was;
        e.Handled = true;
    }

    public static Label Txt(string t, bool dim = false, float size = 10.5f, bool bold = false) =>
        new() {
            Text = t, AutoSize = true, ForeColor = dim ? Dim : Fg, Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size), Margin = new(0, 0, 0, 6),
            MaximumSize = new(900, 0), UseMnemonic = false
        };

    public static FlowLayoutPanel Bar(params Control[] c) {
        var p = new FlowLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, WrapContents = true, Margin = new(0),
            Padding = new(0, 4, 0, 4)
        };
        p.Controls.AddRange(c);
        return p;
    }

    public static DataGridView Grid(params (string head, int weight)[] cols) {
        var g = new OrderGrid {
            Dock = DockStyle.Fill, BackgroundColor = Card, BorderStyle = BorderStyle.None, GridColor = Line, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, EnableHeadersVisualStyles = false,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None
        };
        g.DefaultCellStyle = new() {
            BackColor = Card, ForeColor = Fg, SelectionBackColor = Color.FromArgb(74, 64, 40), SelectionForeColor = Color.White, Padding = new(6, 0, 6, 0),
            Font = new Font("Segoe UI", 10.5f)
        };
        g.ColumnHeadersDefaultCellStyle = new() {
            BackColor = Bg, ForeColor = Dim, SelectionBackColor = Bg, SelectionForeColor = Dim, Padding = new(6, 5, 6, 5), Font = new Font("Segoe UI", 9f)
        };
        g.RowTemplate.Height = 40;
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(g, true);
        foreach (var (h, w) in cols)
            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = w, SortMode = DataGridViewColumnSortMode.NotSortable });
        return g;
    }

    // the title bar in the window's own dark colour, where Windows can do that
    [System.Runtime.InteropServices.DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint h, int what, ref int v, int size);

    public static int DarkBar(Form f) {
        int Set(int what, int v) => DwmSetWindowAttribute(f.Handle, what, ref v, 4);
        static int Bgr(Color c) => c.R | c.G << 8 | c.B << 16;
        int r = Set(20, 1);
        Set(35, Bgr(Card));
        Set(36, Bgr(Dim));
        return r;
    }

    public static void Open(string p) => Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
}

public partial class MainForm : Form {
    public static Action<Exception> Fault;
    public static Action<string> Note;
    readonly Settings s = Settings.Load();
    readonly FlowLayoutPanel nav;
    readonly Panel body;

    readonly Dictionary<string,
        (NavItem b, Control c)> pages = new();

    readonly System.Windows.Forms.Timer tick = new() { Interval = 700 };

    readonly Label foot = Ui.Txt("", true),
        about = Ui.Txt("", true);

    Hunter hunter;
    ToolTip tip = new();

    public MainForm() {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Windseal";
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 9.5f);
        var area = Screen.PrimaryScreen.WorkingArea;
        Size Fit(int w, int h) => new(Math.Min(LogicalToDeviceUnits(w), area.Width - 40), Math.Min(LogicalToDeviceUnits(h), area.Height - 60));
        ClientSize = Fit(1120, 740);
        MinimumSize = Fit(960, 640);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AllowDrop = true;
        try {
            hunter = new Hunter();
        } catch (Exception e) { Log.Error("Couldn't set up the connection to the game", e); }
        Mods.CanReload = () => hunter != null && hunter.CanReload;
        nav = new() {
            Dock = DockStyle.Left, Width = LogicalToDeviceUnits(212), FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(12, 18, 10, 10),
            BackColor = Ui.Card
        };
        body = new Backdrop { Dock = DockStyle.Fill, Padding = new(24, 18, 24, 8) };
        var fp = new Panel { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(34), Padding = new(20, LogicalToDeviceUnits(2), 20, LogicalToDeviceUnits(8)) };
        foot.Dock = DockStyle.Fill;
        fp.Controls.Add(foot);
        about.Dock = DockStyle.Right;
        about.Font = new Font("Segoe UI", 8.5f);
        about.Padding = new(0, LogicalToDeviceUnits(2), 0, 0);
        about.Text = About.Version;
        fp.Controls.Add(about);
        Controls.Add(body);
        Controls.Add(fp);
        nav.Dock = DockStyle.Fill;
        var left = new Panel { Dock = DockStyle.Left, Width = nav.Width, BackColor = Ui.Card };
        left.Controls.Add(nav);
        left.Controls.Add(new SmallPrint { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(156) });
        Controls.Add(left);
        nav.Controls.Add(new Brand { Size = LogicalToDeviceUnits(new Size(188, 92)), Margin = new(0, 0, 0, 8) });
        Page("Play", PlayPage());
        Page("My mods", ModsPage());
        Page("Library", LibraryPage());
        Page("Make a mod", MakePage());
        Page("Tools", ToolsPage());
        Go("Play");
        jobs = new(this);
        tick.Tick += (_, _) => {
            try {
                Tick();
            } catch (Exception e) {
                Log.Once("While looking at the game", e);
                foot.Text = e.Message;
            }
        };
        Shown += (_, _) => {
            if (Settings.Trouble is { } t)
                Say(t);
        };
        tick.Start();
        FormClosed += (_, _) => hunter?.Dispose();
        WireDrop();
        DragEnter += (_, e) => e.Effect = DragSeen(e.Data.GetData(DataFormats.FileDrop) as string[]);
        DragDrop += (_,
            e) => {
                sign.Visible = false;
                var f = (string[])e.Data.GetData(DataFormats.FileDrop);
                var at = new Point(e.X,
                e.Y);
                BeginInvoke(() => TryAsync(async () => {
                    foreach (var x in f)
                        try {
                            if (DropTarget(x, at) is { } thing)
                                await SwapPicture(thing,
                    x);
                            else
                                await Install(x);
                        } catch (Exception q) { Bad(q); }
                }));
            };
    }

    static void Wrap(Control root, int width) {
        foreach (Control c in root.Controls) {
            if (c is Label l && l.AutoSize)
                l.MaximumSize = new(width, 0);
            else if (c is not (DataGridView or KeyPane))
                Wrap(c, width - c.Padding.Horizontal - (c is ScrollableControl { AutoScroll: true } ? SystemInformation.VerticalScrollBarWidth + 6 : 0));
        }
    }

    // on a wide screen the page keeps to a column in the middle, with the picture showing at both sides
    void Column() {
        if (body == null)
            return;
        int max = LogicalToDeviceUnits(1360), side = Math.Max(24, (body.Width - max) / 2);
        if (body.Padding.Left == side)
            return;
        body.Padding = new(side, 18, side, 8);
        body.Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e) {
        base.OnLayout(e);
        Column();
        if (body != null && body.Width > 200)
            Wrap(body, body.Width - body.Padding.Horizontal - 12);
    }

    void Page(string n, Control c) {
        var b = new NavItem(n, n switch {
            "Play" => "\uE768",
            "My mods" => "\uE71D",
            "Library" => "\uE8F1",
            "Make a mod" => "\uE70F",
            _ => "\uE90F"
        }, () => Go(n)) {
            Size = LogicalToDeviceUnits(new Size(188, 50)), Margin = new(0, 0, 0, 6)
        };
        if (n != "Play") {
            var page = new Panel();
            c.Dock = DockStyle.Fill;
            page.Controls.Add(c);
            page.Controls.Add(new Heading(n) { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(58) });
            c = page;
        }
        c.Dock = DockStyle.Fill;
        c.Visible = false;
        nav.Controls.Add(b);
        c.BackColor = Color.Transparent;
        Backdrop.KeepClean(c);
        body.Controls.Add(c);
        pages[n] = (b, c);
    }

    bool On(string n) => pages[n].c.Visible;

    public void Go(string n) {
        ((Backdrop)body).Show(n switch {
            "Play" => 0,
            "Make a mod" => 2,
            "Tools" => 3,
            _ => 1
        });
        foreach (var (k, (b, c)) in pages) {
            c.Visible = k == n;
            b.Selected = k == n;
        }
        Column();
        if (n == "Play")
            LoadHealth();
        if (n == "My mods")
            LoadMods();
        if (n == "Library")
            TryAsync(LoadLibrary);
        if (n == "Make a mod")
            Step(stepNow);
        if (n == "Tools")
            LoadFolders();
        Tick();
    }

    static Panel Stack(params Control[] top) {
        var p = new Panel();
        for (int i = 0; i < top.Length - 1; i++)
            top[i].Dock = DockStyle.Top;
        top[^1].Dock = DockStyle.Fill;
        p.Controls.Add(top[^1]);
        for (int i = top.Length - 2; i >= 0; i--)
            p.Controls.Add(top[i]);
        return p;
    }

    void Say(string t) {
        Note?.Invoke("say " + t.Replace("\n", " "));
        if (Fault != null)
            return;
        if (t.Length <= 90 && !t.Contains('\n') && Visible)
            AntdUI.Message.success(this, t, autoClose: 4);
        else
            MessageBox.Show(this, t, Text);
    }

    void Bad(Exception e) {
        if (e.GetType() != typeof(Exception))   // those are Windseal's own messages, not faults
            Log.Error("Told to the person", e);
        Fault?.Invoke(e);
        if (Fault == null)
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void Try(Action a) {
        try {
            a();
        } catch (Exception e) { Bad(e); }
    }

    async void TryAsync(Func<Task> a) {
        try {
            await a();
        } catch (Exception e) { Bad(e); }
    }

    readonly Jobs jobs;
    Task Work(Action a) => jobs.Run(a);

    static Task Now(Action a) {
        a();
        return Task.CompletedTask;
    }

    bool Ask(string q) => MessageBox.Show(this, q, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    static string[] AskFor(IWin32Window o, string title, string ok, params (string label, string val, string[] pick)[] q) {
        using var f = new AskWindow(title, ok, q);
        return f.ShowDialog(o) == DialogResult.OK ? f.Answers : null;
    }

    async Task<bool> Reload() {
        if (hunter == null || !hunter.CanReload)
            return false;
        Mods.Fix(s);
        Order.Apply(s);
        bool ok = await hunter.Reload();
        if (ok)
            foot.Text = "Reloaded in the game.";
        return ok;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        var find = On("My mods") ? modFind : On("Library") ? libFind : null;
        if (key == Keys.F2 && On("My mods") && mg.CurrentRow != null && !mg.Dragging) {
            TryAsync(RenameMod);
            return true;
        }
        if (find != null && key == (Keys.Control | Keys.F)) {
            find.Focus();
            find.SelectAll();
            return true;
        }
        if (find != null && key == Keys.Escape && find.Focused && find.Text != "") {
            find.Text = "";
            return true;
        }
        if (key == Keys.Escape && On("My mods") && pane.Visible && !mg.Dragging) {
            pane.Shut();
            return true;
        }
        if (key == Keys.Escape && On("Make a mod") && stepNow == 1 && live && !busy && finder == null) {
            if (fit > 0) {
                fit = 0;
                Tick();
                return true;
            }
            if (Chosen().Count > 0) {
                Mark(new());
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    // ---------- play
    readonly FlowLayoutPanel health = new() {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
        Padding = new(0, 2, 0, 6)
    };

    readonly Label big = Ui.Txt("", false, 13f, true),
        dx = Ui.Txt("", true);

    PlayButton play, plain;
    DateTime started;
    Button pickDx;

    // the game was found while it runs: from then on it's known, whatever shop it came from
    void Spot() {
        if (File.Exists(Path.Combine(s.Win64r, "wwm.exe")) || Versions.Running() is not { } w)
            return;
        UseGame(w);
        LoadHealth();
        Say("Found your game");
    }

    void UseGame(string w) {
        s.Win64r = w;
        s.ModsDir = LoaderIni.ModsDir(w) ?? s.ModsDir;
        s.LastBuild = "";
        s.Save();
    }

    Control PlayPage() {
        play = new PlayButton("Play with mods", () => TryAsync(() => Launch(true))) { Size = LogicalToDeviceUnits(new Size(360, 82)), Margin = new(0) };
        plain = new PlayButton("Play without mods", () => TryAsync(() => Launch(false))) { Quiet = true, Size = LogicalToDeviceUnits(new Size(250, 46)) };
        var pick = pickDx = Ui.Btn("Change DirectX version…",
            (_, _) => Try(() => { Game.NeedClosed(); Say("Steam will open the game's properties.\nUnder General, change Selected Launch Option."); Game.PickDirectX(); }));
        pick.Margin = new(0, 0, 8, 8);
        Panel Gap(int h) => new() {
            Height = LogicalToDeviceUnits(h)
        };
        Panel Middle(Control c) {
            c.Margin = new(0);
            var row = new Panel { Height = c.PreferredSize.Height };
            row.Controls.Add(c);
            void Place(object o, EventArgs e) {
                row.Height = c.Height;
                c.Left = Math.Max(0, (row.Width - c.Width) / 2);
            }
            row.Layout += (_, e) => Place(null, e);
            c.SizeChanged += Place;
            return row;
        }
        Label Centred(Label l, int h) {
            l.MaximumSize = Size.Empty;
            l.AutoSize = false;
            l.Height = LogicalToDeviceUnits(h);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Margin = new(0);
            return l;
        }
        var title = Centred(Ui.Txt("Where Winds Meet", false, 30f, true), 62);
        title.Font = TitleFont.At(33f);
        Centred(dx, 30);
        dx.ForeColor = Ui.Fg;
        var actions = Ui.Bar(Ui.Btn("Mods look right", (_, _) => Try(() => { s.LastBuild = Game.Build(s.Win64r); s.Save(); LoadHealth(); })),
            Ui.Btn("Back up now", (_, _) => TryAsync(async () => { await Work(() => Backups.Make(s, "manual")); Say("Backed up"); })),
            Ui.Btn("Restore a backup…", (_, _) => TryAsync(Restore)), pick);
        var bottom = new FlowLayoutPanel {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        big.Margin = new(0);
        actions.Dock = DockStyle.None;
        actions.Margin = new(0);
        bottom.Controls.AddRange(new Control[] { big, health, actions });
        var lead = Gap(30);
        var top = Stack(lead, title, dx, Gap(26), Middle(play), Gap(12), Middle(plain), new Panel());
        var whole = new Panel();
        top.Dock = DockStyle.Fill;
        whole.Controls.Add(top);
        whole.Controls.Add(bottom);
        void Widest() => actions.MaximumSize = new(Math.Max(1, whole.Width), 0);
        // in a tall window the name and the Play buttons grow and move down with it
        float grown = 1;
        whole.SizeChanged += (_, _) => {
            float g = Math.Clamp(whole.Height / (float)LogicalToDeviceUnits(760), 1f, 1.45f);
            if (Math.Abs(g - grown) < .02f)
                return;
            grown = g;
            Size Big(int w, int h) => new((int)(LogicalToDeviceUnits(w) * g), (int)(LogicalToDeviceUnits(h) * g));
            play.Size = Big(360, 82);
            plain.Size = Big(250, 46);
            title.Font = TitleFont.At(33f * g);
            title.Height = (int)(LogicalToDeviceUnits(62) * g);
            lead.Height = LogicalToDeviceUnits(30) + (int)((g - 1) * LogicalToDeviceUnits(200));
        };
        whole.SizeChanged += (_, _) => Widest();
        return whole;
    }

    async Task Launch(bool mods) {
        if (mods && !Understood())
            return;
        if (mods && !Game.Running) {
            var l = Mods.Fix(s);
            if (l.Count > 0)
                Say("Fixed so the game can load " + (l.Count == 1 ? "it" : "them") + ":\n" + string.Join("\n", l));
        }
        if (mods && !Game.Running)
            Order.Apply(s);
        Game.SetLoader(s.Win64r, mods);
        if (mods)
            Extras.Ready(s.Win64r);
        var now = started = DateTime.Now;
        Tick();
        try {
            await RunBefore();
            Game.Launch(s.Win64r);
            started = DateTime.Now;
            after = (now, mods);
        } catch { started = default; throw; } finally { Tick(); LoadHealth(); }
    }

    async Task Restore() {
        var l = Backups.List(s);
        if (l.Count == 0)
            throw new Exception("There are no backups yet. Use Back up now first.");
        var a = AskFor(this, "Restore a backup", "Restore this one",
            ("Your current setup is saved first", Path.GetFileName(l[0]), l.Select(Path.GetFileName).ToArray()));
        if (a == null)
            return;
        var b = l.FirstOrDefault(x => Path.GetFileName(x) == a[0]) ?? throw new Exception("Pick one from the list.");
        await Work(() => Backups.Restore(s, b));
        LoadHealth();
        Say("Restored");
    }

    string healthShown;

    static void Drop(Control c) {
        while (c.Controls.Count > 0)
            c.Controls[0].Dispose();
    }

    void LoadHealth() {
        var h = Game.Health(s);
        int bad = h.Count(x => !x.ok);
        big.Text = bad == 0 ? "Ready" : bad == 1 ? "1 thing needs a look" : bad + " things need a look";
        big.ForeColor = bad == 0 ? Ui.Good : Ui.Bad;
        int? d = Game.SavedDirectX();
        pickDx.Visible = s.Win64r == "" || Versions.InSteam(s.Win64r);
        dx.Text = !pickDx.Visible ? Versions.Shop(s.Win64r) == "Epic" ? "If you're asked, pick DirectX 12." : "DirectX 12" : d == null
            ? "Steam will ask. Pick DirectX 12." : "DirectX " + (d == 1 ? "12" : "11. The Library needs 12.");
        var now = string.Join("\n", h.Select(x => x.ok + x.text));
        if (now == healthShown)
            return;
        healthShown = now;
        health.SuspendLayout();
        Drop(health);
        tip.SetToolTip(big, string.Join("\n", h.Where(x => x.ok).Select(x => "✓  " + x.text)));
        foreach (var (_, t) in h.Where(x => !x.ok)) {
            var l = Ui.Txt("!  " + t, false, 10f);
            l.ForeColor = Ui.Bad;
            health.Controls.Add(l);
        }
        health.ResumeLayout();
    }

    // ---------- my mods
    readonly OrderGrid mg = (OrderGrid)Ui.Grid(("", 7), ("Mod", 40), ("Group", 26), ("Keys in the game", 60), ("", 5), ("", 5));

    Dictionary<string,
        List<Clash>> clashes = new();

    List<Mod> mods = new();

    ToolCard reload,
        empty;

    readonly PartName modPart = new("Your mods");
    Mod Sel() => mg.CurrentRow?.Tag as Mod ?? throw new Exception("Pick a mod in the list first.");

    Control ModsPage() {
        var menu = ModMenu();
        mg.RowTemplate.Height = 46;
        mg.MultiSelect = false;
        var no = mg.Columns[4];
        no.DisplayIndex = 0;
        no.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        no.Width = LogicalToDeviceUnits(104);
        no.DefaultCellStyle.Alignment = no.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        no.DefaultCellStyle.Font = new Font("Segoe UI Semibold", 12f);
        no.DefaultCellStyle.ForeColor = Ui.Hot;
        var mark = mg.Columns[5];
        mark.DisplayIndex = 3;
        mark.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        mark.Width = LogicalToDeviceUnits(46);
        mg.CanDrag = c => InOrder && c is not (0 or 5);
        mg.Nudged += by => TryAsync(() => Step1(by));
        modFind.Width = LogicalToDeviceUnits(250);
        modFind.TextChanged += (_, _) => ShowMods();
        mg.ColumnHeaderMouseClick += (_, e) => { if (e.Button == MouseButtons.Left) SortBy(e.ColumnIndex); };
        Heads();
        mg.Held = i => (mg.Rows[i].Tag as Mod)?.Name ?? "";
        mg.Moved += (a, to) => TryAsync(() => Reorder((Mod)mg.Rows[a].Tag, to));
        mg.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        mg.Columns[0].Width = LogicalToDeviceUnits(64);
        mg.CellPainting += (_,
            e) => {
                if (e.RowIndex < 0 && e.ColumnIndex == 5) {
                    PaintSwordHead(e);
                    return;
                }
                if (e.RowIndex >= 0 && e.ColumnIndex == 0
                && e.Value is string v)
                    Ui.PaintSwitch(e,
                v == "On", DeviceDpi / 96f);
                if (e.RowIndex >= 0 && e.ColumnIndex == 5 && e.Value is "!")
                    Conflicts.PaintMark(e, DeviceDpi / 96f);
            };
        mg.CellMouseEnter += (_,
            e) => {
                if (!mg.Dragging)
                    mg.Cursor = e.RowIndex < 0 || e.RowIndex >= 0 && e.ColumnIndex == 5 && mg.Rows[e.RowIndex].Cells[5].Value is "!"
            ? Cursors.Hand : Cursors.Default;
            };
        mg.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right) missed = mg.HitTest(e.X, e.Y).RowIndex < 0; };
        mg.CellMouseDown += (_, e) => { if (e.Button == MouseButtons.Right && e.RowIndex >= 0) mg.CurrentCell = mg.Rows[e.RowIndex].Cells[1]; };
        mg.ContextMenuStrip = menu;
        mg.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 5) TryAsync(Flip); };
        mg.CellClick += (_,
            e) => {
                if (e.RowIndex >= 0 && e.ColumnIndex == 0)
                    TryAsync(Flip);
                if (e.RowIndex >= 0 && e.ColumnIndex == 5
                && mg.Rows[e.RowIndex].Cells[5].Value is "!")
                    TryAsync(() => ShowClashes((Mod)mg.Rows[e.RowIndex].Tag));
            };
        mg.Columns[3].Visible = false;
        pane.Width = LogicalToDeviceUnits(300);
        pane.Picked += (k, raw) => TryAsync(() => ChangeKey(k, raw));
        pane.AddOne += () => TryAsync(AddKeyTo);
        pane.Rename += () => TryAsync(RenameMod);
        var beside = new Panel();
        beside.Controls.Add(mg);
        beside.Controls.Add(pane);
        bool filling2 = false;
        mg.CellClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex is not (0 or 5)) ShowKeys(true); };
        mg.CurrentCellChanged += (_,
            _) => {
                if (filling2 || !pane.Visible || showing)
                    return;
                filling2 = true;
                BeginInvoke(() => { filling2 = false; ShowKeys(false); });
            };
        return ModsLayout(beside);
    }

    void PickMod() {
        using var d = new OpenFileDialog { Filter = "Mod archives|*.zip;*.rar;*.7z" };
        if (d.ShowDialog(this) == DialogResult.OK) {
            var f = d.FileName;
            TryAsync(() => Install(f));
        }
    }

    async Task Empty() {
        var l = Mods.Gone(s);
        if (l.Count == 0)
            throw new Exception("There are no removed mods to delete.");
        if (!Ask("Delete " + (l.Count == 1 ? "this removed mod" : "these " + l.Count + " removed mods") + " for good?\n\n• "
            + string.Join("\n• ", l.Take(20).Select(Path.GetFileName)) + (l.Count > 20 ? "\n• and " + (l.Count - 20) + " more" : "") + "\n\nThis can't be undone."))
            return;
        try {
            await Work(() => Mods.Purge(s, l));
        } finally { LoadMods(); }
    }

    async Task Flip() {
        var m = Sel();
        if (!m.On) {
            Mods.Ready();
            IniText.Fix(m);
        }
        await Changed(Mods.Set(s, m, !m.On));
    }

    async Task RenameMod() {
        var m = Sel();
        var a = AskFor(this, "Rename " + m.Name, "Rename", ("", m.Name, null));
        if (a == null || a[0] == m.Name)
            return;
        await Changed(Mods.Move(s, m, m.Group, a[0], m.On));
    }

    async Task AddKeyTo() {
        var m = Sel();
        var a = AskFor(this, "On/off key for " + m.Name, "Add it", ("F1 to F12, a letter or a number", "F6", null));
        if (a == null)
            return;
        Mods.AddKey(s, m, a[0].ToUpperInvariant());
        await Changed();
    }

    async Task ShowClashes(Mod m) {
        if (!clashes.TryGetValue(m.Dir, out var l)) {
            Say(m.On ? m.Name + " has no conflicts." : m.Name + " is off.");
            return;
        }
        Func<Task> then;
        using (var w = new ConflictWindow(m, l, mods,
            (who, p) => Try(() => { using var ed = new IniEditor(s, who, Reload); ed.GoTo(p.File, p.Line); ed.ShowDialog(this); }),
            (winner, over) => Reorder(winner, mods.FindIndex(x => x.Dir == over.Dir)), async x => await Changed(Mods.Set(s, x, false)))) {
            w.ShowDialog(this);
            then = w.Chosen;
        }
        if (then != null)
            await then();
        else
            LoadMods();
    }

    async Task Reorder(Mod m, int to) {
        await Work(() => Order.Move(s, m, to));
        await Changed(m.Dir);
    }

    async Task Step1(int by) {
        var m = Sel();
        int a = mods.IndexOf(m);
        if (a >= 0 && a + by >= 0 && a + by < mods.Count)
            await Reorder(m, a + by);
    }

    async Task Changed(string dir = null) {
        Order.Apply(s);
        LoadMods(dir);
        await Reload();
    }

    async Task Install(string f) {
        if (f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) {
            TakeShape(f);
            return;
        }
        (List<string> n, List<string> k) = (null, null);
        await Work(() => { (n, k) = Mods.Install(s, f); Order.Apply(s); });
        Go("My mods");
        LoadMods(Path.Combine(Mods.Root(s), n[^1]));
        TryAsync(Reload);
        Say("Added: " + string.Join(", ", n) + (k.Count > 0 ? "\n\nLeft out, not safe:\n" + string.Join("\n", k.Take(12)) : ""));
    }

    // the same mod stays selected, by its folder; two groups can hold mods with the same name
    void LoadMods(string pick = null) {
        if (!Game.Running || Mods.CanReload()) {
            var named = Mods.Straighten(s);
            if (named.Count > 0)
                Say("Renamed so Windows can open it: " + string.Join(", ", named));
        }
        int gone = Mods.Gone(s).Count;
        empty.Visible = gone > 0;
        empty.Line = gone + " to delete for good";
        bool asked = pick != null;
        pick ??= (mg.CurrentRow?.Tag as Mod)?.Dir;
        mods = Mods.List(s);
        clashes = Conflicts.Find(s, mods);
        if (asked && modFind.Text != "" && mods.FirstOrDefault(m => m.Dir.Equals(pick, StringComparison.OrdinalIgnoreCase)) is { } hidden && !Matches(hidden))
            modFind.Text = "";
        ShowMods(pick);
    }

    // the part of the list the search and the sorting leave; the numbers are always the load order
    void ShowMods(string pick = null) {
        int line = mg.CurrentRow?.Index ?? 0;
        pick ??= (mg.CurrentRow?.Tag as Mod)?.Dir ?? lastPick;
        lastPick = pick;
        showing = true;
        try {
            var view = Sorted(mods.Where(Matches)).ToList();
            mg.Rows.Clear();
            foreach (var m in view) {
                int i = mg.Rows.Add(m.On ? "On" : "Off", m.Name, m.Group, string.Join("     ", m.Keys), mods.IndexOf(m) + 1, clashes.ContainsKey(m.Dir) ? "!" : "");
                if (clashes.TryGetValue(m.Dir, out var cl))
                    mg.Rows[i].Cells[5].ToolTipText = "Conflicts with " + string.Join(", ", cl.Select(c => c.Other.Name).Distinct());
                mg.Rows[i].Tag = m;
                mg.Rows[i].Cells[0].Style.ForeColor = m.On ? Ui.Good : Ui.Dim;
                if (!m.On)
                    mg.Rows[i].DefaultCellStyle.ForeColor = Ui.Dim;
            }
            if (view.Count > 0) {
                int i = view.FindIndex(m => m.Dir.Equals(pick, StringComparison.OrdinalIgnoreCase));
                mg.CurrentCell = mg.Rows[i >= 0 ? i : Math.Min(line, view.Count - 1)].Cells[1];
            }
            modPart.Hint = mods.Count == 0 ? "No mods yet" : view.Count == 0 ? "No mod matches \"" + modFind.Text.Trim() + "\"." : !InOrder
                ? modFind.Text.Trim() != "" ? view.Count + " of " + mods.Count : "Click Load order to drag again"
                : "Drag to reorder, lower wins. Right-click for more.";
        } finally { showing = false; }
        ShowKeys(false);
    }

    bool showing;

    bool NameThing(string id) {
        var a = AskFor(this, "Name for " + id, "Save", ("Name", s.Names.GetValueOrDefault(id, ""), null));
        if (a == null)
            return false;
        if (a[0] == "")
            s.Names.Remove(id);
        else
            s.Names[id] = a[0];
        s.Save();
        return true;
    }

    void Edit(Mod m) {
        using var w = new IniEditor(s, m, Reload);
        w.ShowDialog(this);
        LoadMods();
    }

    // what was picked out in the game since Windseal opened, newest first: these are offered as the new ID
    readonly List<uint> found = new();

    void Found(IEnumerable<uint> l) {
        foreach (var x in l.Reverse()) {
            found.Remove(x);
            found.Insert(0, x);
        }
    }

    async Task FixId() {
        var m = Sel();
        if (m.Meshes.Count == 0)
            throw new Exception("This mod doesn't change any mesh.");
        if (live)
            Found(Chosen());
        var seen = live ? hunter.Meshes(false).Select(x => x.Ib).ToHashSet() : null;
        var ids = m.Meshes.Distinct().ToList();
        var olds = ids.OrderBy(x => seen != null && seen.Contains(x))
            .Select(x => x.ToString("x8") + (seen == null ? "" : seen.Contains(x) ? "   (in the game)" : "   (not seen)")).ToArray();
        var news = found.Except(ids).Take(20).Select(x => x.ToString("x8") + (s.Names.TryGetValue(x.ToString("x8"), out var n) ? "   " + n : "")).ToArray();
        var a = AskFor(this, "Fix a mesh ID in " + m.Name, "Replace it", ("Old ID", olds[0], olds),
            (news.Length == 0 ? "New ID (find it in Make a mod first, or type it)"
                : "New ID (what you found last is at the top)", news.FirstOrDefault() ?? "", news.Length == 0 ? null : news));
        if (a == null)
            return;
        if (Id(a[0]) is not { } o || Id(a[1]) is not { } to)
            throw new Exception("An ID is 8 characters, 0-9 and a-f.");
        int c = Mods.SwapId(m, o, to);
        await Changed();
        Say(c == 0 ? "That ID isn't in the mod." : "Changed in " + c + " place" + (c == 1 ? "" : "s") + ". To undo it: Edit .ini, Last version.");
        static uint? Id(string t) => Regex.Match(t, @"^([0-9a-fA-F]{8})(\s|$)") is { Success: true } r ? Convert.ToUInt32(r.Groups[1].Value, 16) : null;
    }

    // ---------- make a mod
    int stepNow = 1;
    readonly StepBar st = new();
    readonly Panel[] sp = new Panel[3];
    bool live;

    readonly DataGridView hg = Ui.Grid(("What it is", 46), ("Size", 26),
        ("Notes", 50));

    readonly List<uint> order = new();

    readonly Dictionary<uint,
        Mesh> last = new();

    readonly Dictionary<uint, Bitmap> thumbs = new();

    readonly Dictionary<uint,
        DateTime> asked = new();

    static readonly Bitmap none = new(44, 44);
    bool filling;

    readonly FlowLayoutPanel side = new() {
        Dock = DockStyle.Right,
        Width = 250, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(16, 0, 0, 0),
        BackColor = Ui.Bg
    };

    HashSet<uint> baseline;
    Finder finder;
    HashSet<uint> blink = new();

    readonly Label ask = Ui.Txt("", false, 14f, true),
        hint = Ui.Txt("", true, 10f);

    int fit;
    HashSet<uint> without;

    Button wear, main1, yes, no, stop1, onlyNew, bl, name, copy, ex, hideGot, hideSel, hideParts,
        me;

    FlowLayoutPanel adv;

    readonly CheckBox full = Chk("Show the full list"), flash = Chk("Blink what I select", true),
        now = Chk("On screen now", true);

    static CheckBox Chk(string t, bool on = false) =>
            new() {
                Text = t, Checked = on, AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI", 10.5f), Margin = new(4, 7, 14, 0)
            };

    readonly FlowLayoutPanel gal = new() {
        AutoScroll = true,
        BackColor = Ui.Bg
    };

    readonly Label texInfo = Ui.Txt("",
            true);

    readonly AntdUI.Select sets = PickOnly(new() {
        List = true, Width = 360, Height = 42,
        Margin = new(0, 0, 8,
                    8)
    });

    string setDir;
    bool fromMod;
    FlowLayoutPanel shapeBar;
    readonly Label shapeInfo = Ui.Txt("");
    readonly CheckBox useShape = Chk("Use my edited shape");

    readonly CheckBox allPics = Chk("Show everything"),
        more = Chk("More options");

    Button glbBtn, clear;
    DateTime shapeSeen;
    bool shapeOk;

    readonly Label fin = Ui.Txt("", false, 14f, true),
        fin2 = Ui.Txt("", true, 10f);

    readonly AntdUI.Input nm = new() { Width = 420, Height = 44 };

    readonly AntdUI.Select gp = new() {
        Width = 420, Height = 44,
        List = true
    };

    Button build;

    Label l1,
        l2;

    Control MakePage() {
        sets.Size = LogicalToDeviceUnits(new Size(300, 38));
        nm.Size = gp.Size = LogicalToDeviceUnits(new Size(380, 40));
        st.Height = LogicalToDeviceUnits(48);
        st.Picked += i => Step(i + 1);
        ask.Margin = new(0, LogicalToDeviceUnits(10), 0, 4);
        main1 = Ui.InkBtn("Start", (_, _) => TryAsync(Main1), true);
        yes = Ui.InkBtn("Yes, it's blinking", (_, _) => { finder.Answer(true); StepOn(); }, true);
        no = Ui.InkBtn("No", (_, _) => { finder.Answer(false); StepOn(); });
        stop1 = Ui.InkBtn("Cancel", (_, _) => { if (fit > 0 && !busy) { fit = 0; Tick(); } else StopHunt(); });
        wear = Ui.InkBtn("Grab my outfit", (_, _) => { fit = 1; Mark(new()); Tick(); }, true);
        full.CheckedChanged += (_, _) => Tick();
        now.CheckedChanged += (_, _) => { order.Clear(); Tick(); };
        flash.CheckedChanged += (_, _) => Picked();
        hg.MultiSelect = true;
        hg.RowTemplate.Height = 50;
        var ic = new DataGridViewImageColumn {
            HeaderText = "", FillWeight = 12, ImageLayout = DataGridViewImageCellLayout.Zoom,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        ic.DefaultCellStyle.NullValue = none;
        ic.DefaultCellStyle.Padding = new(3);
        hg.Columns.Insert(0, ic);
        hg.DefaultCellStyle.SelectionBackColor = Color.FromArgb(120, 92, 30);
        hg.SelectionChanged += (_, _) => { if (!filling) Picked(); };
        onlyNew = Ui.InkBtn("", (_, _) => { baseline = baseline == null ? hunter.Meshes(false).Select(m => m.Ib).ToHashSet() : null; order.Clear(); Tick(); });
        bl = Ui.InkBtn("Sort again", (_, _) => { var k = Chosen(); order.Clear(); Fill(); Mark(k); });
        name = Ui.InkBtn("Name it…",
            (_, _) => Try(() => { var l = Chosen(); if (l.Count != 1) throw new Exception("Pick one thing to name."); if (!NameThing(l[0].ToString("x8"))) return; Tick(); Side(); }));
        copy = Ui.InkBtn("Copy ID",
            (_, _) => Try(() => {
                var l = Chosen();
                if (l.Count == 0)
                    throw new Exception("Pick something in the list first.");
                Clipboard.SetText(string.Join(" ",
                l.Select(x => x.ToString("x8"))));
                Found(l);
            }));
        ex = Ui.InkBtn("Get their pictures  →", (_, _) => TryAsync(() => Export(Chosen())), true);
        clear = Ui.InkBtn("Deselect all", (_, _) => Mark(new()));
        hideGot = Ui.InkBtn("Hide it", (_, _) => TryAsync(() => HideIt(new() { finder.Left[0] })));
        hideSel = Ui.InkBtn("Hide it", (_, _) => TryAsync(() => HideIt(Chosen())));
        adv = Ui.Bar(ex, hideSel, clear, name, copy, flash, onlyNew, now, bl, more);
        more.CheckedChanged += (_, _) => Buttons();
        var both = new Panel();
        both.Controls.Add(hg);
        both.Controls.Add(side);
        side.Width = LogicalToDeviceUnits(262);
        sp[0] = Stack(ask, Ui.Bar(me = Ui.InkBtn("Get my character", (_, _) => TryAsync(Character), true), wear, main1, hideGot, yes, no, stop1, full), hint, adv,
            both);
        sets.SelectedIndexChanged += (_, _) => LoadGallery((sets.SelectedValue as SetItem)?.Dir);
        sp[1] = Stack(Ui.Bar(sets, Ui.InkBtn("Next  →", (_, _) => Step(3), true), allPics,
            Ui.InkBtn("Open folder", (_, _) => Try(() => { Directory.CreateDirectory(s.Textures); Ui.Open(Directory.Exists(setDir) ? setDir : s.Textures); })),
            Ui.InkBtn("Remove these", (_, _) => Try(RemoveSet)), Ui.InkBtn("Start over", (_, _) => Try(StartOver))),
            shapeBar = Ui.Bar(hideParts = Ui.InkBtn("Hide parts…", (_, _) => Try(HideParts)), Ui.InkBtn("Edit its shape in Blender", (_, _) => Try(OpenBlender)),
                glbBtn = Ui.InkBtn("Use a .glb file…",
                    (_, _) => {
                        using var d = new OpenFileDialog {
                            Filter = "Blender export|*.glb"
                        };
                        if (d.ShowDialog(this) == DialogResult.OK)
                            Try(() => TakeShape(d.FileName));
                    }),
                useShape),
            shapeInfo, texInfo, gal);
        glbBtn.Visible = false;
        allPics.CheckedChanged += (_, _) => ShowCards();
        build = Ui.InkBtn("Make the mod", (_, _) => TryAsync(Build), true);
        l1 = Ui.Txt("Name", true);
        l2 = Ui.Txt("Group (optional)", true);
        nm.Margin = gp.Margin = new(0, 0, 0, 14);
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(0, 8, 0, 0) };
        f.Controls.AddRange(new Control[] { fin, fin2, l1, nm, l2, gp, build });
        sp[2] = Stack(f);
        var host = new Panel();
        foreach (var p in sp) {
            p.Dock = DockStyle.Fill;
            host.Controls.Add(p);
        }
        return Stack(st, host);
    }

    string shownSet, namedFor;

    void Step(int n) {

        stepNow = n;
        for (int i = 0; i < 3; i++) {
            sp[i].Visible = i == n - 1;
        }
        st.Current = n - 1;
        if (n == 2)
            LoadSets(null);
        if (n == 3)
            LoadFinish();
        Tick();
    }

    List<uint> Chosen() => hg.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag).OfType<uint>().ToList();

    void Mark(List<uint> k) {
        filling = true;
        hg.ClearSelection();
        foreach (DataGridViewRow r in hg.Rows)
            if (r.Tag is uint u && k.Contains(u))
                r.Selected = true;
        filling = false;
        Picked();
    }

    void Picked() {
        if (!live || finder != null)
            return;
        blink = flash.Checked ? Chosen().ToHashSet() : new();
        hunter.Blink(blink.Contains);
        Side();
        Buttons();
    }

    List<uint> sideNow = new();
    int sideThumbs;
    string sideNames = "";

    void Side() {
        var l = Chosen();
        var names = string.Join("|", l.Select(s.Label));
        int th = l.Count(thumbs.ContainsKey);
        if (l.SequenceEqual(sideNow) && th == sideThumbs && names == sideNames && side.Controls.Count > 0)
            return;
        sideNow = l;
        sideThumbs = th;
        sideNames = names;
        side.SuspendLayout();
        foreach (var c in side.Controls.Cast<Control>().ToList())
            c.Dispose();
        side.Controls.Clear();
        int W(int x) => LogicalToDeviceUnits(x);
        side.Controls.Add(Ui.Txt(l.Count == 0 ? "Nothing selected" : l.Count == 1 ? "Selected" : l.Count + " selected", false, 12f, true));
        if (l.Count == 0)
            side.Controls.Add(new Label { Text = "Ctrl+click to pick several", ForeColor = Ui.Dim, Width = W(200), Height = W(70) });
        foreach (var i in l.Take(12)) {
            var p = new Panel { Width = W(212), Height = W(l.Count == 1 ? 236 : 66), BackColor = Ui.Card, Margin = new(0, 0, 0, W(8)) };
            int k = W(l.Count == 1 ? 150 : 50);
            p.Controls.Add(new PictureBox {
                Image = thumbs.GetValueOrDefault(i), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new(W(8), W(8), k, k),
                BackColor = Ui.Bg
            });
            var m = last.GetValueOrDefault(i);
            var t = new Label {
                Text = s.Label(i) + (s.Names.ContainsKey(i.ToString("x8")) ? "\n" + i.ToString("x8") : "")
                    + (l.Count == 1 && m != null && m.Indices > 0 ? "\n" + (m.Indices / 3).ToString("N0") + " triangles" : ""),
                ForeColor = Ui.Fg, AutoEllipsis = true, Bounds = l.Count == 1 ? new(W(8), W(166), W(190), W(66)) : new(W(66), W(8), W(110), W(50))
            };
            p.Controls.Add(t);
            {
                var x = new Label {
                    Text = "✕", ForeColor = Ui.Dim, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter,
                    Bounds = new(W(182), W(6), W(24), W(24))
                };
                x.Click += (_, _) => BeginInvoke(() => Mark(Chosen().Where(q => q != i).ToList()));
                p.Controls.Add(x);
            }
            side.Controls.Add(p);
        }
        if (l.Count > 12)
            side.Controls.Add(Ui.Txt("and " + (l.Count - 12) + " more", true));
        side.ResumeLayout();
    }

    // small pictures: ask for the lines you can see first, a few at a time, and keep them for next time
    static string PrevIn(Settings s) => Path.Combine(s.Win64r, "wwm_dx12", "previews");

    void Pictures(List<uint> want) {
        try {
            if (Directory.Exists(PrevIn(s)))
                foreach (var f in Directory.GetFiles(PrevIn(s), "*.wwmtex")) {
                    if (uint.TryParse(Path.GetFileNameWithoutExtension(f), System.Globalization.NumberStyles.HexNumber, null, out var i) && Tex_.Small(f) is { } b) {
                        thumbs[i] = b;
                        Directory.CreateDirectory(s.Previews);
                        b.Save(Path.Combine(s.Previews, i.ToString("x8") + ".png"));
                    }
                    File.Delete(f);
                }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Once("Couldn't fetch the small pictures", e); }
        var ask = new HashSet<uint>();
        foreach (var i in want) {
            if (thumbs.ContainsKey(i))
                continue;
            if (!asked.TryGetValue(i, out var t)) {
                var p = Path.Combine(s.Previews, i.ToString("x8") + ".png");
                asked[i] = DateTime.Now;
                if (File.Exists(p)) {
                    try {
                        thumbs[i] = Tex_.Open(p);
                        continue;
                    } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Log.Once("Couldn't open " + p, e); }
                }
            } else if ((DateTime.Now - t).TotalSeconds > 6) {
                if ((DateTime.Now - t).TotalSeconds < 60)
                    continue;
                asked[i] = DateTime.Now;
            }
            if (ask.Count < 40)
                ask.Add(i);
        }
        if (!busy)
            hunter.Want(ask);
    }

    async Task Main1() {
        if (!live) {
            if (GoLive())
                Tick();
            return;
        }
        if (fit > 0) {
            await Outfit();
            return;
        }
        if (finder == null) {
            var c = Cands().Where(m => m.Known).Select(m => m.Ib).ToList();
            if (c.Count == 0)
                throw new Exception("Nothing to search yet. Load your character and look at the object.");
            finder = new Finder(c);
            StepOn();
            return;
        }
        if (finder.Done && finder.Left.Count == 1)
            await Export(new() { finder.Left[0] });
        else {
            finder = null;
            blink.Clear();
            hunter.Blink(_ => false);
            Tick();
        }
    }

    // what's drawn now, sampled for a while so nothing that flickers in and out is missed
    async Task<List<HashSet<uint>>> Watch(int ms) {
        var l = new List<HashSet<uint>>();
        busy = true;
        main1.Enabled = false;
        try {
            for (int t = 0; t < ms && live; t += 150) {
                l.Add(hunter.Meshes(true).Where(m => m.Known).Select(m => m.Ib).ToHashSet());
                hint.Text = "Looking… stand still";
                await Task.Delay(150);
            }
        } finally { busy = false; main1.Enabled = true; }
        return l;
    }

    async Task Outfit() {
        var saw = await Watch(2500);
        if (!live || fit == 0)
            return;
        if (fit == 1) {
            without = saw.SelectMany(x => x).ToHashSet();
            fit = 2;
            Tick();
            return;
        }
        var got = OutfitOf(without, saw);
        if (got.Count == 0)
            throw new Exception("Nothing new showed up. Make sure the outfit is on and your character is in view, then press It's on now again. If you wore the same one before, press Cancel and start over.");
        fit = 0;
        baseline = null;
        order.Clear();
        full.Checked = true;
        Fill();
        Mark(got);
        if (hg.SelectedRows.Count > 0)
            hg.FirstDisplayedScrollingRowIndex = hg.SelectedRows.Cast<DataGridViewRow>().Min(r => r.Index);
        justFit = true;
        Tick();
    }

    bool justFit;

    public static List<uint> OutfitOf(HashSet<uint> off, List<HashSet<uint>> on) =>
        on.SelectMany(x => x).GroupBy(x => x).Where(g => !off.Contains(g.Key) && g.Count() * 4 >= on.Count * 3).Select(g => g.Key).ToList();

    static string Tidy(string n) {
        n = string.Concat(n.Split(Path.GetInvalidFileNameChars()));
        return IniText.Halves(IniText.Cut(n, 60)).Trim().TrimEnd('.', ' ');
    }

    string SetDir(List<uint> l) {
        var first = s.Label(l[0]);
        return Mods.Unique(Path.Combine(s.Textures,
            l[0].ToString("x8") + (l.Count > 1 ? " + " + (l.Count - 1) + " more" : first != l[0].ToString("x8") ? " " + Tidy(first) : "")));
    }

    async Task Export(List<uint> l) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        if (l.Count > 12)
            throw new Exception("That's a lot at once. Pick up to 12 things.");
        Found(l);
        var d = SetDir(l);
        main1.Enabled = ex.Enabled = false;
        busy = true;
        var miss = new List<string>();
        blink.Clear();
        hunter.Blink(_ => false);
        bool whole = false;
        try {
            for (int k = 0; k < l.Count; k++) {
                hint.Text = "Reading pictures" + (l.Count > 1 ? ", " + (k + 1) + " of " + l.Count : "") + ". Keep it on screen…";
                var tmp = Path.Combine(d, ".part");
                await reading.WaitAsync();
                int n;
                try {
                    n = live ? await hunter.Export(l[k], tmp) : -1;
                } finally { reading.Release(); }
                if (!live)
                    return;
                if (n < 0)
                    throw new Exception("The game stopped answering.");
                if (n == 0 && !File.Exists(Path.Combine(tmp, "mesh.wwmmesh")))
                    miss.Add(s.Label(l[k]));
                else {
                    var m = l[k].ToString("x8");
                    await Work(() => Tex_.Convert(tmp, m, d));
                }
                if (n >= 0)
                    Shapes.Keep(d, tmp, l[k].ToString("x8"));
                if (Directory.Exists(tmp))
                    Directory.Delete(tmp, true);
            }
            whole = live;
        } finally {
            busy = false;
            main1.Enabled = true;
            bool empty = Directory.Exists(d) && !Directory.EnumerateFiles(d).Any() && !Directory.Exists(Path.Combine(d, "shape"));
            if (!whole || empty)
                SafeFile.Remove(d);
            Tick();
        }
        if (!whole)
            return;
        try {
            await Work(() => Shapes.Write(s, d));
        } catch (Exception e) { Say("No shape: " + e.Message); }
        if (miss.Count == l.Count)
            throw new Exception("No pictures were found. Keep it on screen and try again. Some things, like effects, don't have any that can be read.");
        if (miss.Count > 0)
            Say("No pictures were found for " + string.Join(", ", miss) + ".");
        finder = null;
        blink.Clear();
        hunter.Blink(_ => false);
        OpenSet(d);
    }

    bool busy;

    void OpenSet(string d) {
        setDir = d;
        stepNow = 2;
        Go("Make a mod");
    }

    IEnumerable<Mesh> Cands() => hunter.Meshes(now.Checked).Where(m => baseline == null || !baseline.Contains(m.Ib));

    void StepOn() {
        if (finder.Done && finder.Left.Count == 1)
            Found(finder.Left);
        blink = (finder.Done ? finder.Left : finder.Half).ToHashSet();
        hunter.Blink(blink.Contains);
        Tick();
    }

    // the whole picture set goes to the Recycle Bin, so a wrong click can be undone
    void RemoveSet() {
        var dir = setDir ?? throw new Exception("There's no picture set to remove.");
        if (!Directory.Exists(dir)) {
            LoadGallery(null);
            LoadSets(null);
            return;
        }
        if (!Path.GetFullPath(dir).StartsWith(Path.GetFullPath(s.Textures).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            throw new Exception("These pictures aren't in your pictures folder, so they're left alone.");
        if (!Ask("Remove the pictures \"" + Path.GetFileName(dir) + "\"?\n\nThey go to the Recycle Bin."))
            return;
        LoadGallery(null);
        try {
            Bin.Send(dir);
        } finally { LoadSets(null); }
    }

    // back to step 1 with nothing picked; the pictures stay
    void StartOver() {
        if (live)
            StopHunt();
        Mark(new());
        Step(1);
    }

    void StopHunt() {
        live = false;
        finder = null;
        fit = 0;
        justFit = false;
        blink.Clear();
        baseline = null;
        try {
            hunter?.Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        order.Clear();
        last.Clear();
        filling = true;
        hg.Rows.Clear();
        filling = false;
        Side();
        Tick();
    }

    void Tick() {
        bool run = Game.Running, con = hunter != null && hunter.Connected;
        if (run) {
            started = default;
            Spot();
        }
        RunAfter(run);
        bool wait = !run && (DateTime.Now - started).TotalSeconds < 60;
        foot.ForeColor = run ? Ui.Good : Ui.Dim;
        play.Enabled = plain.Enabled = !run && !wait && s.Win64r != "";
        foot.Text = wait ? "Starting the game…" : !run ? "Game closed" : con ? (hunter.CanReload ? "Game running, live" : "Game running") : Game.LoaderOn(s.Win64r)
            ? Game.RunningDirectX(s.Win64r) == 11 ? "Game running, DirectX 11" : "Game running" : "Game running without mods";
        reload.Visible = con;
        if (live && !con && !busy) {
            StopHunt();
            return;
        }
        if (live && blink.Count > 0)
            hunter.Blink(blink.Contains);
        if (On("Library"))
            LibraryTick();
        if (On("Make a mod") && stepNow == 2 && !busy) {
            LookAtShape();
            LookAtPictures();
        }
        if (On("Make a mod") && stepNow == 1) {
            if (live && full.Checked && fit == 0)
                Fill();
            Buttons();
        }
    }

    void Buttons() {
        bool f = finder != null, end = f && finder.Done, got = end && finder.Left.Count == 1, sel = live && hg.SelectedRows.Count > 0;
        int cnt = hg.SelectedRows.Count;
        if (Chosen().Count == 0)
            justFit = false;
        bool list = live && full.Checked && !f && fit == 0, asking = list && justFit;
        main1.Visible = !f && !list || end || fit > 0;
        wear.Visible = live && !f && fit == 0 && (!list || asking);
        wear.Text = asking ? "No, try again" : "Grab my outfit";
        main1.Text = !live ? "Start" : fit == 1 ? "It's off now" : fit == 2 ? "It's on now" : !f ? "Something else…" : got ? "Get it  →" : "Try again";
        yes.Visible = no.Visible = f && !end;
        stop1.Visible = live;
        full.Visible = live && !f && fit == 0 && !asking;
        Ui.Primary(main1, !live || fit > 0 || end);
        me.Visible = live && !f && fit == 0 && !list && hunter.CanPeople;
        Ui.Primary(wear, !asking && !me.Visible);
        name.Visible = copy.Visible = flash.Visible = onlyNew.Visible = now.Visible = bl.Visible = more.Checked;
        adv.Visible = hg.Visible = side.Visible = live && full.Checked && !f && fit == 0;
        onlyNew.Text = baseline == null ? "Show only new things" : "Show everything";
        clear.Visible = sel;
        hideGot.Visible = got;
        hideSel.Visible = sel && !asking;
        hideSel.Enabled = !busy;
        hideSel.Text = cnt > 1 ? "Hide all " + cnt : "Hide it";
        copy.Enabled = sel;
        name.Enabled = cnt == 1;
        ex.Enabled = sel && !busy;
        ex.Text = asking ? "Yes, get it  →" : cnt > 1 ? "Get all " + cnt + "  →" : "Get it  →";
        ask.Text = !live ? "Find what to change" : fit == 1 ? "Take the outfit off" : fit == 2 ? "Now put the outfit on" : justFit && !f && full.Checked
            ? "Is this your outfit?" : !f && full.Checked ? "Pick what to change" : !f ? "Look at it in the game" : end ? got
            ? "Found it" + (s.Names.TryGetValue(finder.Left[0].ToString("x8"), out var q) ? ": " + q : "") : "Lost it" : "Is it blinking?";
        var use = got ? mods.FirstOrDefault(m => m.On && m.Meshes.Contains(finder.Left[0])) : null;
        if (!busy)
            hint.Text = !live ? "Load your character, then press Start." : fit > 0 ? "Close the game's menus first." : justFit && !f && full.Checked
                ? "It's blinking. Ctrl+click to add or remove parts." : !f && full.Checked ? "What you click blinks in the game." : me.Visible
                ? "Open your character screen first. The other ways make the game flash." + (hunter.Full ? " List full: press Cancel, then Start." : "") : !f
                ? "Warning: parts of the game will flash." + (hunter.Full ? " List full: press Cancel, then Start." : "") : end ? got
                ? finder.Left[0].ToString("x8") + (use != null ? ", already changed by " + use.Name : "") : "Keep it on screen."
                : "About " + finder.StepsLeft + " more";
    }

    // lines keep their place: new things go to the end, and things out of view turn grey instead of vanishing
    void Fill() {
        var cur = Cands().ToDictionary(m => m.Ib);
        foreach (var (k, m) in cur)
            if (!last.TryGetValue(k, out var o) || m.Indices >= o.Indices)
                last[k] = m;
            else {
                m.Indices = o.Indices;
                last[k] = m;
            }
        var have = order.ToHashSet();
        var add = cur.Values.Where(m => !have.Contains(m.Ib)).OrderByDescending(m => s.Names.ContainsKey(m.Id)).ThenByDescending(m => m.Known)
            .ThenByDescending(m => m.Indices).ThenBy(m => m.Ib).Select(m => m.Ib).ToList();
        bool fresh = order.Count == 0;
        order.AddRange(add);
        filling = true;
        hg.SuspendLayout();
        if (fresh)
            hg.Rows.Clear();
        if (add.Count > 0) {
            int at = hg.Rows.Count;
            hg.Rows.Add(add.Count);
            for (int i = 0; i < add.Count; i++)
                hg.Rows[at + i].Tag = add[i];
            if (fresh)
                hg.ClearSelection();
        }
        foreach (DataGridViewRow r in hg.Rows) {
            var id = (uint)r.Tag;
            var m = last[id];
            bool here = cur.ContainsKey(id);
            void C(int c, string t) {
                if ((r.Cells[c].Value as string) != t)
                    r.Cells[c].Value = t;
            }
            if (thumbs.TryGetValue(id, out var th) && !ReferenceEquals(r.Cells[0].Value, th))
                r.Cells[0].Value = th;
            var use = mods.FirstOrDefault(x => x.On && x.Meshes.Contains(id));
            C(1, s.Names.TryGetValue(m.Id, out var nm) ? nm + "   (" + m.Id + ")" : m.Id);
            C(2, m.Indices == 0 ? "" : (m.Indices / 3).ToString("N0") + " triangles");
            C(3, !here ? "Not on screen now" : use != null ? "Changed by " + use.Name : m.Known ? "" : "Can't be modded");
            var col = here && m.Known ? Ui.Fg : Ui.Dim;
            if (r.DefaultCellStyle.ForeColor != col)
                r.DefaultCellStyle.ForeColor = col;
        }
        hg.ResumeLayout();
        filling = false;
        var see = new List<uint>(Chosen());
        if (hg.Rows.Count > 0 && hg.FirstDisplayedScrollingRowIndex >= 0)
            for (int i = hg.FirstDisplayedScrollingRowIndex, e = Math.Min(hg.Rows.Count, i + hg.DisplayedRowCount(true) + 12); i < e; i++)
                see.Add((uint)hg.Rows[i].Tag);
        Pictures(see.Where(cur.ContainsKey).Distinct().ToList());
        Side();
    }

    void OpenBlender() {
        if (setDir == null || !File.Exists(Shapes.Out(setDir)))
            throw new Exception("There's no shape in this set. Get the thing again in step 1.");
        var b = Shapes.FindBlender(s);
        if (b == null) {
            using var d = new OpenFileDialog { Filter = "blender.exe|blender.exe", Title = "Find blender.exe" };
            if (d.ShowDialog(this) != DialogResult.OK)
                return;
            b = s.Blender = d.FileName;
            s.Save();
        }
        var py = Path.Combine(setDir, "open in blender.py");
        IniText.Write(py, Shapes.Script(setDir));
        var i = new ProcessStartInfo(b) { UseShellExecute = false };
        i.ArgumentList.Add("--python");
        i.ArgumentList.Add(py);
        Process.Start(i);
    }

    void TakeShape(string f) {
        if (setDir == null || !Directory.Exists(Path.Combine(setDir, "shape")))
            throw new Exception("Pick the set this shape belongs to in step 2 first.");
        GameMesh.ReadGlb(f);
        if (!Path.GetFullPath(f).Equals(Shapes.Back(setDir), StringComparison.OrdinalIgnoreCase))
            File.Copy(f, Shapes.Back(setDir), true);
        stepNow = 2;
        Go("Make a mod");
        shapeSeen = default;
        LookAtShape();
    }

    // notices when Blender sends a shape back, and checks it right away
    void LookAtShape() {
        bool has = setDir != null && File.Exists(Shapes.Out(setDir));
        shapeBar.Visible = shapeInfo.Visible = has;
        if (!has) {
            shapeOk = false;
            return;
        }
        LookAtHidden();
        var f = new FileInfo(Shapes.Back(setDir));
        useShape.Visible = f.Exists;
        if (!f.Exists) {
            shapeOk = false;
            shapeSeen = default;
            shapeInfo.ForeColor = Ui.Dim;
            shapeInfo.Text = "In Blender, press Send to Windseal when done.";
            return;
        }
        if (f.LastWriteTime == shapeSeen)
            return;
        shapeSeen = f.LastWriteTime;
        string d = setDir;
        TryAsync(async () => {
            shapeInfo.ForeColor = Ui.Dim;
            shapeInfo.Text = "Checking the shape…";
            try {
                (int changed,
            List<string> notes) r = default;
                await Task.Run(() => r = Shapes.Try(d, Shapes.Back(d)));
                if (d != setDir)
                    return;
                shapeOk = r.changed > 0;
                useShape.Checked = shapeOk;
                shapeInfo.ForeColor = shapeOk
            ? Ui.Good : Ui.Dim;
                shapeInfo.Text = r.changed == 0 ? "Shape not changed yet"
            : "Shape ready: " + r.changed + (r.changed == 1 ? " part" : " parts") + " changed."
            + (r.notes.Count > 0 ? " " + string.Join(" ", r.notes.Take(3))
            : "");
            } catch (Exception e) { if (d != setDir) return; shapeOk = useShape.Checked = false; shapeInfo.ForeColor = Ui.Bad; shapeInfo.Text = e.Message; }
        });
    }

    record SetItem(string Dir) {
        public override string ToString() => Path.GetFileName(Dir);
    }

    internal static bool HasSet(string d) => Cards(d).Any() || File.Exists(Shapes.Out(d));
    static IEnumerable<string> Cards(string d) => Directory.GetFiles(d, "*.json").Where(j => File.Exists(Path.ChangeExtension(j, ".png"))).OrderBy(x => x);

    void LoadSets(string pick) {
        pick ??= setDir;
        var l = Directory.Exists(s.Textures)
            ? Directory.GetDirectories(s.Textures).Where(HasSet).OrderByDescending(Directory.GetCreationTime).Select(d => new SetItem(d)).ToList() : new();
        if (setDir != null && setDir == shownSet && l.Select(x => x.Dir).SequenceEqual(sets.Items.OfType<SetItem>().Select(x => x.Dir))
            && l.Any(x => x.Dir == setDir))
            return; /* the same set is still open: keep what's ticked */
        sets.SelectedIndex = -1;
        sets.Text = "";
        sets.Items.Clear();
        sets.Items.AddRange(l.ToArray());
        int i = l.FindIndex(x => x.Dir.Equals(pick, StringComparison.OrdinalIgnoreCase));
        if (l.Count > 0)
            sets.SelectedIndex = Math.Max(0, i);
        else
            LoadGallery(null);
    }

    public void LoadGallery(string d) {
        setDir = shownSet = d;
        foreach (var c in gal.Controls.Cast<Control>().ToList()) {
            foreach (var q in c.Controls.OfType<PictureBox>())
                q.Image?.Dispose();
            c.Dispose();
        }
        gal.Controls.Clear();
        shapeSeen = default;
        useShape.Checked = false;
        fromMod = false;
        LookAtShape();
        if (d == null) {
            texInfo.Text = "No pictures yet";
            return;
        }
        texInfo.Text = "Click a picture, edit it, save it.";
        var meshes = Cards(d).Select(x => Path.GetFileName(x).Split('_')[0]).Where(x => x.Length == 8).Distinct().ToList();
        bool many = meshes.Count > 1;
        foreach (var j in Cards(d))
            try {
                var p = Path.ChangeExtension(j, ".png");
                using var doc = JsonDocument.Parse(File.ReadAllText(j));
                var e = doc.RootElement;
                int t = e.TryGetProperty("slot", out var q) ? q.GetInt32() : -1;
                fromMod = t < 0;
                bool ed = File.GetLastWriteTime(p) > File.GetLastWriteTime(j).AddSeconds(3);
                var card = new Panel { Size = new(204, 272), BackColor = Ui.Card, Margin = new(0, 0, 12, 12) };
                var pb = new PictureBox { Bounds = new(8, 8, 188, 188), Cursor = Cursors.Hand, BackColor = Ui.Bg };
                pb.Click += (_,
                    _) => Try(() => {
                        if (s.Paint != ""
                        && File.Exists(s.Paint)) {
                            var i = new ProcessStartInfo(s.Paint) {
                                UseShellExecute = false
                            };
                            i.ArgumentList.Add(p);
                            Process.Start(i);
                        } else
                            Ui.Open(p);
                    });
                var mh = e.TryGetProperty("mesh", out var ms) && ms.GetString() is { Length: 8 } x8 ? x8 : "";
                var kind = t == 0 ? "Colour" : t == 11 ? "Makeup colour" : Tex_.Hint(t) is { Length: > 0 } h ? char.ToUpper(h[2]) + h[3..^1] : "Other (t" + t + ")";
                var part = !many || mh == "" ? "" : s.Names.TryGetValue(mh, out var pn) ? ", " + pn : ", part " + (meshes.IndexOf(mh) + 1);
                bool usual = t < 0 || (t is 0 or 11 && e.GetProperty("w").GetInt32() > 16);
                var cb = new CheckBox {
                    Text = t < 0 ? Path.GetFileNameWithoutExtension(p) : kind + part, Tag = p, Bounds = new(6, 198, 194, 34), ForeColor = Ui.Fg,
                    Checked = ed
                };
                tip.SetToolTip(cb, cb.Text + (t < 0 ? "" : "   (t" + t + " " + mh + ")"));
                card.Tag = new PictureCard {
                    Png = p, Usual = usual, Seen = File.GetLastWriteTime(p), Box = cb,
                    Info = new Label { Text = e.GetProperty("w").GetInt32() + " × " + e.GetProperty("h").GetInt32(), Bounds = new(10, 234, 190, 28) }, View = pb,
                    Made = File.GetLastWriteTime(j)
                };
                var lb = ((PictureCard)card.Tag).Info;
                lb.Text += ed ? "   edited" : "";
                lb.ForeColor = ed ? Ui.Hot : Ui.Dim;
                card.Controls.AddRange(new Control[] { pb, cb, lb });
                gal.Controls.Add(card);
                Thumb(p, pb);
            } catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException) { Log.Once("Left out a damaged picture, " + j, e); }
        ShowCards();
    }

    sealed class PictureCard {
        public string Png;
        public bool Usual;
        public DateTime Seen, Made;
        public CheckBox Box;
        public Label Info;
        public PictureBox View;
    }

    // only the pictures you would normally change, unless you ask for everything
    void ShowCards() {
        bool any = gal.Controls.Cast<Control>().Any(c => ((PictureCard)c.Tag).Usual);
        foreach (Control c in gal.Controls) {
            var q = (PictureCard)c.Tag;
            c.Visible = allPics.Checked || !any || q.Usual || q.Box.Checked;
        }
        if (glbBtn != null)
            glbBtn.Visible = allPics.Checked;
    }

    // a saved picture is noticed and ticked without pressing anything
    void LookAtPictures() {
        foreach (Control c in gal.Controls) {
            var q = (PictureCard)c.Tag;
            if (!File.Exists(q.Png))
                continue;
            var at = File.GetLastWriteTime(q.Png);
            if (at == q.Seen)
                continue;
            q.Seen = at;
            if (at <= q.Made.AddSeconds(3))
                continue;
            q.Box.Checked = true;
            if (!q.Info.Text.EndsWith("edited"))
                q.Info.Text += "   edited";
            q.Info.ForeColor = Ui.Hot;
            q.View.Image?.Dispose();
            q.View.Image = null;
            Thumb(q.Png, q.View);
        }
    }

    static readonly SemaphoreSlim two = new(2);

    static async void Thumb(string p, PictureBox pb) {

        await two.WaitAsync();
        try {
            if (pb.IsDisposed)
                return;
            var b = await Task.Run(() => {
                using var fs = File.OpenRead(p);
                using var im = Image.FromStream(fs, false, false);
                var th = new Bitmap(188,
                188);
                using var g = Graphics.FromImage(th);
                using var a = new System.Drawing.Imaging.ImageAttributes();
                a.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                float k = Math.Min(188f / im.Width,
                188f / im.Height);
                int w = Math.Max(1, (int)(im.Width * k)),
                h = Math.Max(1, (int)(im.Height * k));
                g.DrawImage(im, new Rectangle((188 - w) / 2, (188 - h) / 2, w, h), 0, 0, im.Width, im.Height,
                    GraphicsUnit.Pixel, a);
                return th;
            });
            if (pb.IsDisposed)
                b.Dispose();
            else
                pb.Image = b;
        } catch (Exception e) { Log.Once("No small picture of " + p, e); } finally { two.Release(); }
    }

    List<string> Ticked() => gal.Controls.Cast<Control>().SelectMany(c => c.Controls.OfType<CheckBox>()).Where(c => c.Checked).Select(c => (string)c.Tag).ToList();
    bool Shape => setDir != null && useShape.Checked && shapeOk;

    void LoadFinish() {

        int n = setDir == null ? 0 : Ticked().Count;
        bool sh = Shape;
        var f = setDir == null ? "" : Path.GetFileName(setDir);
        fin.Text = (n == 0 ? sh ? "" : "Nothing ticked yet" : n == 1 ? "1 picture" : n + " pictures") + (sh ? (n > 0 ? " and your" : "Your") + " edited shape" : "")
            + (n == 0 && sh ? " is ready" : n > 0 ? " ready" : "");
        if (!fromMod && Hiding.Load(setDir).Count > 0) {
            fin.Text = n == 0 && !sh ? "Hidden parts ready" : fin.Text + ", with hidden parts";
            n++;
        }
        n += sh ? 1 : 0;
        fin2.Text = n == 0 ? "" : fromMod ? "The originals are kept in Backups." : "";
        l1.Visible = l2.Visible = nm.Visible = gp.Visible = n > 0 && !fromMod;
        build.Visible = n > 0;
        build.Text = fromMod ? "Save into the mod" : "Make the mod";
        gp.Items.Clear();
        gp.Items.AddRange(Mods.Groups(s).ToArray<object>());
        if (f != "" && !fromMod && namedFor != setDir) {
            if (n > 0)
                namedFor = setDir;
            var g0 = Regex.Replace(Regex.IsMatch(f, "^[0-9a-f]{8}") ? f[8..] : f, @"\s*\(\d+\)$", "").Trim();
            nm.Text = g0.StartsWith("+") ? "" : g0;
            if (nm.Text == "" && build.Visible) {
                var used = Mods.List(s).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                nm.Text = "My mod";
                for (int k = 2; used.Contains(nm.Text); k++)
                    nm.Text = "My mod " + k;
            }
        }
    }

    async Task Build() {
        var p = Ticked();
        if (fromMod)
            await Work(() => Tex_.SaveBack(s, p));
        else {
            var ib = Regex.Match(Path.GetFileName(setDir), "^[0-9a-f]{8}") is { Success: true } h ? Convert.ToUInt32(h.Value, 16) : 0;
            string a = nm.Text, g = gp.Text, glb = Shape ? Shapes.Back(setDir) : null, set = setDir;
            var notes = new List<string>();
            if (a.Trim() == "")
                throw new Exception("Give the mod a name.");
            await Work(() => a = Tex_.MakeMod(s, a, g, ib, p, set, glb, notes));
            namedFor = null;
            Go("My mods");
            LoadMods(mods.Where(m => m.Name == a).OrderByDescending(m => Directory.GetCreationTime(m.Dir)).FirstOrDefault()?.Dir);
        }
        bool r = await Reload();
        Go("My mods");
        Say(r ? "Done, live in the game" : "Done");
    }

    // ---------- pictures of the window for testing
    void Pic(string p) {
        using var b = new Bitmap(Width, Height);
        DrawToBitmap(b, new(0, 0, Width, Height));
        b.Save(p);
    }

    public async Task Shots(string dir) {
        foreach (var k in pages.Keys.ToList()) {
            Go(k);
            await Task.Delay(250);
            Pic(Path.Combine(dir, k + ".png"));
        }
    }

    // the whole shape trip with a real Blender, driven by a test script
    public async Task ShapeFlow(string dir, uint target, string send, string edit, Action<string> log) {
        if (!s.ModsDir.Contains("scratchpad")) {
            log("REFUSED: not a test folder");
            return;
        }
        Go("Make a mod");
        Step(1);
        await Task.Delay(300);
        main1.PerformClick();
        await Task.Delay(1500);
        Tick();
        log("live " + live);
        await Export(new() { target });
        await Task.Delay(400);
        var m = Shapes.Load(setDir).Single();
        log("shape: " + m.Count + " points, ranges " + string.Join(" ", m.Ranges.Select(r => r.First + "+" + r.Count)) + ", "
            + string.Join(" ", m.Els.Select(e => e.Sem + e.Idx + ":" + e.Fmt + "@" + e.Slot + "/" + e.Off)) + ", skinned " + m.Skinned + ", glb "
            + File.Exists(Shapes.Out(setDir)));
        var py = Path.Combine(setDir, "open in blender.py");
        File.WriteAllText(py, Shapes.Script(setDir));
        var i = new ProcessStartInfo(Shapes.FindBlender(s)) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "-b", "--factory-startup", "--python", send, "--", py, edit })
            i.ArgumentList.Add(a);
        using (var q = Process.Start(i))
            await q.WaitForExitAsync();
        log("blender sent it back: " + File.Exists(Shapes.Back(setDir)));
        for (int k = 0; k < 100 && !shapeOk; k++)
            await Task.Delay(100);
        log("tool noticed: " + shapeOk + " | " + shapeInfo.Text);
        Pic(Path.Combine(dir, "Shape1.png"));
        Step(3);
        nm.Text = "Moved body";
        await Task.Delay(200);
        Pic(Path.Combine(dir, "Shape2.png"));
        await Build();
        LoadMods();
        log("mistakes in the mod: " + Mods.Check(s, mods.First(x => x.Name == "Moved body")).Count);
        await Task.Delay(2500);
        mg.CurrentCell = mg.Rows[mods.FindIndex(x => x.Name == "Moved body")].Cells[1];
        await Flip();
        log("turned off");
        await Task.Delay(1800);
        StopHunt();
    }

    public async Task Flow(string dir, uint target, Action<string> log) {
        if (!s.ModsDir.Contains("scratchpad")) {
            log("REFUSED: not a test folder");
            return;
        }
        Go("Make a mod");
        Step(1);
        await Task.Delay(300);
        main1.PerformClick();
        await Task.Delay(1500);
        Tick();
        log("live " + live + ", things on screen " + Cands().Count());
        full.Checked = true;
        await Task.Delay(300);
        {
            log("nothing picked at first: " + (Chosen().Count == 0) + ", blinking " + hunter.Rows().Count(r => (r.Flag & 1) != 0));
            Mark(new() { target });
            await Task.Delay(1500);
            log("one picked: " + hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).Distinct().Count() + " blinking");
            var all = hg.Rows.Cast<DataGridViewRow>().Select(r => (uint)r.Tag).ToList();
            var before = string.Join(",", all);
            Mark(all.Take(3).ToList());
            await Task.Delay(1500);
            log("several picked: " + Chosen().Count + ", blinking " + hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).Distinct().Count()
                + ", list kept its order " + string.Join(",", hg.Rows.Cast<DataGridViewRow>().Select(r => (uint)r.Tag)).StartsWith(before));
            log("small pictures " + thumbs.Count + ", preview support " + hunter.CanPreview);
            Pic(Path.Combine(dir, "Flow0.png"));
            var two = Chosen();
            await Export(two);
            await Task.Delay(700);
            log("one set for " + two.Count + ": " + gal.Controls.Count + " pictures, meshes "
                + Cards(setDir).Select(x => Path.GetFileName(x)[..8]).Distinct().Count());
            foreach (var g0 in Cards(setDir).Where(x => x.EndsWith("t00.json")))
                File.SetLastWriteTime(Path.ChangeExtension(g0, ".png"), DateTime.Now.AddMinutes(1));
            LoadGallery(setDir);
            await Task.Delay(500);
            Pic(Path.Combine(dir, "Flow5.png"));
            Tex_.MakeMod(s, "Outfit", "Tests", 0, Ticked());
            log("one mod, meshes in it " + Mods.List(s).First(m => m.Name == "Outfit").Meshes.Count + ", mistakes "
                + Mods.Check(s, Mods.List(s).First(m => m.Name == "Outfit")).Count);
            Mods.Set(s, Mods.List(s).First(m => m.Name == "Outfit"), false);
            mods = Mods.List(s);
            Step(1);
            Mark(new());
            log("cleared: blinking " + hunter.Rows().Count(r => (r.Flag & 1) != 0));
        }
        {
            full.Checked = false;
            var wf = Path.Combine(s.Win64r, "wear.txt");
            wear.PerformClick();
            await Task.Delay(200);
            Pic(Path.Combine(dir, "Fit1.png"));
            await Main1();
            File.WriteAllText(wf, "x");
            await Task.Delay(700);
            await Main1();
            await Task.Delay(900);
            var g1 = Chosen();
            log("outfit parts found " + g1.Count + ", blinking " + hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).Distinct().Count());
            Pic(Path.Combine(dir, "Fit2.png"));
            Mark(new());
        }
        full.Checked = false;
        finder = new Finder(Cands().Select(m => m.Ib).Concat(Enumerable.Range(1, 900).Select(i => (uint)i)));
        StepOn();
        await Task.Delay(200);
        Pic(Path.Combine(dir, "Flow1.png"));
        int q = 0;
        while (!finder.Done) {
            finder.Answer(finder.Half.Contains(target));
            StepOn();
            q++;
        }
        log("questions " + q + ", found " + finder.Left[0].ToString("x8"));
        await Task.Delay(300);
        Pic(Path.Combine(dir, "Flow2.png"));
        main1.PerformClick();
        for (int i = 0; i < 200 && stepNow != 2; i++)
            await Task.Delay(50);
        await Task.Delay(900);
        log("pictures " + gal.Controls.Count);
        var p0 = Path.Combine(setDir, target.ToString("x8") + "_t00.png");
        using (var b = new Bitmap(1024, 1024)) {
            using (var g = Graphics.FromImage(b))
                g.Clear(Color.FromArgb(200, 40, 90));
            b.Save(p0);
        }
        File.SetLastWriteTime(p0, DateTime.Now.AddMinutes(1));
        LoadGallery(setDir);
        await Task.Delay(500);
        Pic(Path.Combine(dir, "Flow3.png"));
        log("ticked for me " + Ticked().Count);
        Step(3);
        nm.Text = "Live test";
        gp.Text = "Tests";
        await Task.Delay(200);
        Pic(Path.Combine(dir, "Flow4.png"));
        await Build();
        LoadMods();
        log("made: " + string.Join(", ", mods.Select(m => m.Group + "/" + m.Name + (m.On ? "" : " off"))));
        await Task.Delay(2500);
        mg.CurrentCell = mg.Rows[mods.FindIndex(m => m.Name == "Live test")].Cells[1];
        await Flip();
        log("turned off while running: " + !mods.First(m => m.Name == "Live test").On);
        await Task.Delay(2000);
        StopHunt();
    }
}

// the version is set in one place, <Version> in the project file
public static class About {
    public const string Author = "snowman12356";

    public static string Version => typeof(About).Assembly.GetName().Version is { } v
        ? v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "") : "";
}

static class Program {
    [STAThread]
    static int Main(string[] a) {
        ApplicationConfiguration.Initialize();
        Ui.Look();
        if (a.Length > 1 && a[0] == "--selftest")
            return SelfTest.Run(a[1]);
        if (a.Length > 1 && a[0] == "--shots") {
            var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new(-4000, 0), ShowInTaskbar = false };
            f.Shown += async (_, _) => { await f.Shots(a[1]); f.Close(); };
            Application.Run(f);
            return 0;
        }
        if (a.Length > 3 && a[0] == "--shapetest")
            return SelfTest.Hunt(a[1], a[2], a[3]);
        if (a.Length > 2 && a[0] == "--meshtest")
            return SelfTest.Mesh(a[1], a[2]);
        if (a.Length > 1 && a[0] == "--check") {
            var s = Settings.Load();
            File.WriteAllText(a[1], string.Join("\n", Mods.List(s).Select(m => m.Name + ": " + string.Join(" | ", Mods.Check(s, m)))));
            return 0;
        }
        if (a.Length > 1 && a[0] == "--hunttest")
            return SelfTest.Hunt(a[1]);
        using var one = new Mutex(true, "WwmModTool", out bool first);
        if (!first) {
            MessageBox.Show("Windseal is already open.", "Windseal");
            return 0;
        }
        Application.ThreadException += (_, e) => {
            Log.Error("Not expected", e.Exception);
            MessageBox.Show(e.Exception.Message, "Windseal");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Stopped by: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("In the background", e.Exception);
        try {
            Application.Run(new MainForm());
        } catch (Exception e) {
            Log.Error("Couldn't start", e);
            MessageBox.Show("Windseal couldn't start: " + e.Message + "\n\nwindseal.log, next to the program, says more.", "Windseal");
            return 1;
        }
        return 0;
    }
}
