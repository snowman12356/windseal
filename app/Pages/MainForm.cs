using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
namespace WwmTool;

// The window: the menu, the line at the bottom, dropping files, and what every page needs. The pages do the rest
public sealed class MainForm : Form {
    public readonly PlayPage Play;
    public readonly ModsPage ModList;
    public readonly LibraryPage Lib;
    public readonly MakePage Make;
    public readonly FindStep Find;
    public readonly ChangeStep Change;
    public readonly FinishStep Finish;
    public readonly ToolsPage Tools;
    public readonly LiveGame Live;
    public readonly Previews Previews;
    public readonly OverlayWindow Over;
    public Form Front => Over is { Open: true } ? Over : this;   // where questions belong

    public readonly Settings s = Settings.Load();
    readonly FlowLayoutPanel nav;
    readonly Panel body;
    readonly Dictionary<string, (NavItem b, Control c, Page page)> pages = new();
    public readonly System.Windows.Forms.Timer tick = new() { Interval = 700 };
    readonly Label foot = Ui.Txt("", true), about = Ui.Txt("", true);
    public Hunter hunter;
    public ToolTip tip = new();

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
        if (hunter != null) {
            hunter.Plain = () => s.Blinking || Find.Asking;
            // pink: a mod changes it. Everything else that's picked is yellow
            hunter.Paint = ib => Change.Lit != null ? Hunter.Colour.Yellow : mods.Any(m => m.On && m.Meshes.Contains(ib)) || Over.Lit.Contains(ib) ? Hunter.Colour.Pink : Hunter.Colour.Yellow;
        }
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
        var prefs = new LinkLabel {
            Text = "Preferences…", AutoSize = true, Dock = DockStyle.Right, Font = new Font("Segoe UI", 9.5f), LinkColor = Ui.Hot, ActiveLinkColor = Ui.Fg,
            LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false, Padding = new(0, LogicalToDeviceUnits(1), LogicalToDeviceUnits(16), 0)
        };
        prefs.LinkClicked += (_, _) => Try(Preferences);
        fp.Controls.Add(prefs);
        prefs.BringToFront();
        foot.BringToFront();
        Controls.Add(body);
        Controls.Add(fp);
        nav.Dock = DockStyle.Fill;
        var left = new Panel { Dock = DockStyle.Left, Width = nav.Width, BackColor = Ui.Card };
        left.Controls.Add(nav);
        left.Controls.Add(new SmallPrint { Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(156) });
        Controls.Add(left);
        nav.Controls.Add(new Brand { Size = LogicalToDeviceUnits(new Size(188, 92)), Margin = new(0, 0, 0, 8) });
        Live = new(this);
        Previews = new(this);
        Find = new(this);
        Change = new(this);
        Finish = new(this);
        AddPage("Play", "\uE768", Play = new(this));
        AddPage("My mods", "\uE71D", ModList = new(this));
        AddPage("Library", "\uE8F1", Lib = new(this));
        AddPage("Make a mod", "\uE70F", Make = new(this));
        AddPage("Tools", "\uE90F", Tools = new(this));
        Over = new(this);
        jobs = new(this);   // before the first page: opening one can start a job
        Go(pages.ContainsKey(s.FirstPage) ? s.FirstPage : "Play");
        WireKeys();
        tick.Tick += (_, _) => {
            Watcher.Beat();
            try {
                Tick();
            } catch (Exception e) {
                Log.Once("While looking at the game", e);
                foot.Text = Plain.Words(e);
            }
        };
        Shown += (_, _) => {
            Task.Run(() => LogFolder.Opened(s));
            if (Settings.Trouble is { } t)
                Warn(t);
            if (Settings.Fresh && File.Exists(Setup.Bundled) && !Setup.Ready(s))
                BeginInvoke(() => Try(Play.SetUp));
        };
        tick.Start();
        FormClosed += (_, _) => {
            keysNow.Stop();
            if (hunter is { CanKeys: true })
                hunter.Watch(Keys.None, Keys.None);
            Over.Dispose();
            Watcher.Rest();
            hunter?.Dispose();
        };
        WireDrop();
        DragEnter += (_, e) => e.Effect = DragSeen(e.Data.GetData(DataFormats.FileDrop) as string[]);
        DragDrop += (_, e) => {
            sign.Visible = false;
            var f = (string[])e.Data.GetData(DataFormats.FileDrop);
            var at = new Point(e.X, e.Y);
            BeginInvoke(() => TryAsync(async () => {
                foreach (var x in f)
                    try {
                        if (Lib.DropTarget(x, at) is { } thing)
                            await Lib.SwapPicture(thing, x);
                        else
                            await ModList.Install(x);
                    } catch (Exception q) { Bad(q); }
            }));
        };
    }

    public static void Wrap(Control root, int width) {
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

    void AddPage(string n, string icon, Page p) {
        var b = new NavItem(n, icon, () => Go(n)) { Size = LogicalToDeviceUnits(new Size(188, 50)), Margin = new(0, 0, 0, 6) };
        var c = p.View();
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
        pages[n] = (b, c, p);
    }

    public bool On(string n) => pages[n].c.Visible;

    // the picture behind a page, as far as the person wants one
    void Picture(string n, bool again = false) => ((Backdrop)body).Show(s.Pictures == Settings.Backgrounds.Off || s.Pictures == Settings.Backgrounds.OnlyPlay && n != "Play" ? -1
        : n switch {
            "Play" => 0,
            "Make a mod" => 2,
            "Tools" => 3,
            _ => 1
        }, again);

    void Preferences() {
        using var w = new PreferencesWindow(s);
        if (w.ShowDialog(this) != DialogResult.OK)
            return;
        s.Save();
        Picture(pages.First(x => x.Value.c.Visible).Key, true);
        if (On("My mods"))
            ModList.LoadMods();   // it shows dates
    }

    public void Go(string n) {
        Log.Did("page " + n);
        Picture(n);
        foreach (var (k, (b, c, _)) in pages) {
            c.Visible = k == n;
            b.Selected = k == n;
        }
        Column();
        pages[n].page.Open();
        Tick();
    }

    public void Say(string t) => Speak(t, false);

    // something didn't work, or only a part of it. Not with the green tick of what went well
    public void Warn(string t) => Speak(t, true);

    void Speak(string t, bool bad) {
        Log.Write((bad ? "warned: " : "said: ") + t.Replace("\n", " / "));
        if (Over.Open)
            Over.Say(t, bad);
        else if (t.Length > 90 || t.Contains('\n') || !Visible)
            MessageBox.Show(this, t, Text, MessageBoxButtons.OK, bad ? MessageBoxIcon.Warning : MessageBoxIcon.None);
        else if (bad)
            AntdUI.Message.warn(this, t, autoClose: 6);
        else
            AntdUI.Message.success(this, t, autoClose: 4);
    }

    public void Bad(Exception e) {
        Log.Told(e);
        if (Over.Open)
            Over.Say(Plain.Words(e), true);
        else
            MessageBox.Show(this, Plain.Words(e), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // what: the piece of source that's run, which the compiler fills in. It goes to the log
    public void Try(Action a, [CallerArgumentExpression(nameof(a))] string what = null) {
        Log.Did(what);
        try {
            a();
        } catch (Exception e) { Bad(e); }
    }

    public async void TryAsync(Func<Task> a, [CallerArgumentExpression(nameof(a))] string what = null) {
        var name = Log.Did(what);
        var time = System.Diagnostics.Stopwatch.StartNew();
        try {
            await a();
            if (time.ElapsedMilliseconds > 2000)
                Log.Write("done after " + time.ElapsedMilliseconds + " ms: " + name);
        } catch (Exception e) { Bad(e); }
    }

    readonly Jobs jobs;
    public Task Work(Action a) => jobs.Run(a);
    public Task Quick(Action a) => jobs.Run(a, clicks: true);
    public IDisposable Hold() => jobs.Hold();
    public Task Behind(Action a) => jobs.Behind(a);

    public static Task Now(Action a) {
        a();
        return Task.CompletedTask;
    }

    public bool Ask(string q) {
        bool yes = MessageBox.Show(Front, q, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        Log.Write("asked: " + q.Replace("\n", " / ") + " -> " + (yes ? "yes" : "no"));
        return yes;
    }

    public static string[] AskFor(IWin32Window o, string title, string ok, params (string label, string val, string[] pick)[] q) {
        using var f = new AskWindow(title, ok, q);
        return f.ShowDialog(o) == DialogResult.OK ? f.Answers : null;
    }

    // the mods' files the way the game has to find them: text it can read, and the load order. Then the game reads them
    public async Task<bool> Reload() {
        if (hunter is not { CanReload: true })
            return false;
        await Work(() => { Mods.Fix(s); Order.Apply(s); });
        return await Tell();
    }

    // the game reads its mods again, as they are now
    public async Task<bool> Tell() {
        if (hunter is not { CanReload: true })
            return false;
        bool ok = await hunter.Reload();
        if (ok)
            foot.Text = "Reloaded in the game.";
        return ok;
    }

    // the page that's open; null while the window itself can't be seen
    Page Turned => pages.Values.FirstOrDefault(x => x.c.Visible).page;

    protected override bool ProcessCmdKey(ref Message msg, Keys key) => Turned?.Key(key) == true || base.ProcessCmdKey(ref msg, key);

    public List<Mod> mods = new();

    public bool NameThing(string id) {
        var a = AskFor(Front, "Name for " + id, "Save", ("Name", s.Names.GetValueOrDefault(id, ""), null));
        if (a == null)
            return false;
        if (a[0] == "")
            s.Names.Remove(id);
        else
            s.Names[id] = a[0];
        s.Save();
        return true;
    }

    // every so often, and after everything that changes something
    public void Tick() {
        bool run = Game.Running, con = hunter != null && hunter.Connected;
        Watcher.Game_(s, run, hunter);
        bool wait = Play.PlayTick(run);
        foot.ForeColor = run ? Ui.Good : Ui.Dim;
        foot.Text = wait ? "Starting the game…" : !run ? "Game closed" : con ? (hunter.CanReload ? "Game running, live" : "Game running") : Game.LoaderOn(s.Win64r)
            ? Game.RunningDirectX(s.Win64r) == 11 ? "Game running, DirectX 11" : "Game running" : "Game running without mods";
        if (con && hunter.Hidden.Count is > 0 and var n)
            foot.Text += ", " + n + " hidden";
        if (con && hunter.Frozen)
            foot.Text += ", picture frozen";
        if (con && hunter.CanKeys && s.OverlayKey != "")
            foot.Text += ".  " + KeyNames.Say(s.OverlayKey) + ": overlay";
        ModList.reload.Visible = con;
        if (Live.Active && !con && !Live.Busy) {
            Find.StopHunt();
            return;
        }
        if (Live.Active && Live.Blink.Count > 0)
            hunter.Blink(Live.Blink.Contains);
        if (Over.Open) {
            Make.LookForThings();
            Over.Fill();
        }
        Turned?.Look();
    }

    // ---------- the keys of the overlay. The loader counts the presses while the game, or something of ours, is in front
    readonly System.Windows.Forms.Timer keysNow = new() { Interval = 30 };
    readonly int[] presses = new int[2];
    bool watching;

    void WireKeys() {
        keysNow.Tick += (_, _) => {
            Over.Follow();
            if (hunter is not { CanKeys: true }) {
                watching = false;
                return;
            }
            hunter.Watch(KeyNames.Code(s.OverlayKey), KeyNames.Code(s.MouseKey));
            for (int i = 0; i < 2; i++) {
                int n = hunter.Presses(i);
                bool fresh = watching && n != presses[i];
                presses[i] = n;
                if (fresh)
                    KeyPressed(i + 1, GameWindow.Front());
            }
            watching = true;
        };
        keysNow.Start();
        Activated += (_, _) => Over.Drop();   // the big window has step 1 again
    }

    public void KeyPressed(int id, nint front) {
        if (!Over.Open && !GameWindow.Is(front))
            return;
        Log.Write("overlay: key " + id + (Over.Open ? Over.Mouse ? ", the mouse is on it" : ", open" : ", closed"));
        if (id == 1)
            Over.Toggle(front);
        else
            Over.Hold(front);
    }

    readonly DropSign sign = new() { Dock = DockStyle.None };
    static bool IsMod(string f) => Directory.Exists(f) || Regex.IsMatch(f, @"\.(zip|rar|7z)$", RegexOptions.IgnoreCase);
    public static bool IsPicture(string f) => Regex.IsMatch(f, @"\.(png|jpe?g|bmp)$", RegexOptions.IgnoreCase);

    DragDropEffects DragSeen(string[] files) {
        if (files == null || files.Length == 0 || jobs.Working)
            return DragDropEffects.None;
        // on the library a picture goes onto the thing under the mouse, so the page has to stay visible
        if (On("Library") && files.All(IsPicture)) {
            sign.Visible = false;
            return DragDropEffects.Copy;
        }
        var mods = files.Where(IsMod).ToList();
        bool shape = files.Any(f => f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));
        sign.Bounds = body.Bounds;
        if (mods.Count > 0)
            sign.Say(mods.Count == 1 ? "Drop your mod here" : "Drop your " + mods.Count + " mods here",
                string.Join("\n", mods.Take(3).Select(f => Path.GetFileName(f.TrimEnd('\\')))) + (mods.Count > 3 ? "\nand " + (mods.Count - 3) + " more" : ""),
                true);
        else if (shape)
            sign.Say("Drop your shape here", "", true);
        else {
            sign.Say("That isn't a mod", files.All(IsPicture) ? "Drop pictures on the Library" : ".zip, .rar, .7z or a folder", false);
            return DragDropEffects.None;
        }
        return DragDropEffects.Copy;
    }

    void WireDrop() {
        Controls.Add(sign);
        DragLeave += (_, _) => sign.Visible = false;
    }
}
