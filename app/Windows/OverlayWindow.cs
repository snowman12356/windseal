namespace WwmTool;

// A slim panel over the game: step 1 of Make a mod, and your mods with their switches. One key opens and closes it. While you play it only shows, and
// clicks go through it to the game; hold the other key and the mouse is on it. An ordinary window on top of the game's, nothing inside the game
public sealed class OverlayWindow : InkWindow {
    readonly MainForm main;
    readonly Panel find = new(), list;
    readonly AntdUI.Button tabFind, tabMods;
    readonly DataGridView mg = Ui.Grid(("", 22), ("Mod", 54), ("", 24));
    readonly Label tell = Ui.Txt("", true, 10f);
    string shown = "", picked = "";   // picked: the mod whose things are shown in the game
    public HashSet<uint> Lit { get; private set; } = new();   // and those things
    readonly Label note = Ui.Txt("", true, 9.5f), keys = Ui.Txt("", true, 9f);
    readonly System.Windows.Forms.Timer hold = new() { Interval = 30 };
    nint game;
    bool mouse, busy;
    Point off;   // from the game's top right corner
    Point? was;

    const int Through = 0x20, Tool = 0x80;

    public bool Open { get; private set; }
    public bool Mouse => mouse;

    public OverlayWindow(MainForm m) : base("Windseal overlay", escape: false) {
        main = m;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        Padding = new(U(16), U(12), U(16), U(10));
        off = new(U(16), U(60));
        var name = new Label {
            Text = "Windseal", Font = TitleFont.At(17f), ForeColor = Ui.Hot, Dock = DockStyle.Top, Height = U(38), TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.SizeAll
        };
        name.MouseDown += Drag;
        var shut = new Label {
            Text = "✕", ForeColor = Ui.Dim, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Right, Width = U(34), Font = new Font("Segoe UI", 12f),
            AccessibleName = "Close the overlay"
        };
        shut.Click += (_, _) => Shut();
        var big = new LinkLabel {
            Text = "Open Windseal", AutoSize = false, Dock = DockStyle.Right, Width = U(120), Font = new Font("Segoe UI", 9.5f), LinkColor = Ui.Hot, ActiveLinkColor = Ui.Fg,
            LinkBehavior = LinkBehavior.HoverUnderline, TextAlign = ContentAlignment.MiddleRight, Cursor = Cursors.Default
        };
        big.LinkClicked += (_, _) => ToBig();
        name.Controls.Add(big);
        name.Controls.Add(shut);
        tabFind = Ui.InkBtn("Make a mod", (_, _) => Turn(false));
        tabMods = Ui.InkBtn("My mods", (_, _) => Turn(true));
        var tabs = Ui.Bar(tabFind, tabMods);
        tabs.Padding = new(0, U(4), 0, U(8));
        mg.MultiSelect = false;
        mg.ColumnHeadersVisible = false;
        mg.RowTemplate.Height = U(40);
        mg.Columns[2].DefaultCellStyle.ForeColor = mg.Columns[2].DefaultCellStyle.SelectionForeColor = Ui.Hot;
        mg.Columns[2].DefaultCellStyle.Font = new Font("Segoe UI", 9f);
        mg.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        mg.CellPainting += (_, e) => {
            if (e.RowIndex < 0 || e.ColumnIndex != 0)
                return;
            e.PaintBackground(e.CellBounds, true);
            Ui.PaintSwitch(e, e.Value as string == "On", DeviceDpi / 96f);
        };
        mg.CellClick += (_, e) => {
            if (e.RowIndex < 0 || mg.Rows[e.RowIndex].Tag is not Mod x)
                return;
            if (e.ColumnIndex == 0)
                main.TryAsync(() => Switch(x));
            else
                main.Try(() => PointOut(x));
        };
        var again = Ui.Bar(Ui.InkBtn("Refresh mods", (_, _) => main.TryAsync(RefreshMods)));
        tell.Padding = new(0, U(4), 0, U(4));
        list = Ui.Stack(tell, again, mg);
        var pages = new Panel();
        foreach (var c in new[] { find, list }) {
            c.Dock = DockStyle.Fill;
            pages.Controls.Add(c);
        }
        var body = Ui.Stack(name, tabs, pages);
        body.Dock = DockStyle.Fill;
        var foot = Ui.Stack(note, keys);
        foot.Dock = DockStyle.Bottom;
        foot.Height = U(62);
        note.AutoSize = keys.AutoSize = false;
        note.Height = U(38);
        Controls.Add(body);
        Controls.Add(foot);
        hold.Tick += (_, _) => { if (!main.hunter.Held(1)) LetGo(); };
        Turn(false);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams {
        get {
            var p = base.CreateParams;
            p.ExStyle |= Tool;
            if (!mouse && Open)
                p.ExStyle |= Through;
            return p;
        }
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        using var edge = new Pen(mouse ? Ui.Hot : Ui.Line, U(1));
        e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
    }

    // ---- your mods

    void Turn(bool mods) {
        list.Visible = mods;
        find.Visible = !mods;
        tabMods.DefaultBorderColor = mods ? Ui.Hot : Ui.Line;
        tabFind.DefaultBorderColor = mods ? Ui.Line : Ui.Hot;
        if (!Open)
            return;
        Say("");
        picked = "";
        Lit = new();
        if (mods) {
            main.Find.PointOut(new());
            Fill();
        } else
            main.Find.Again();   // what was picked there blinks again
    }

    // the mods as they are now, and which of them change something that's on screen
    public void Fill() {
        if (!Open || !list.Visible || busy)
            return;
        var l = Mods.List(main.s);
        var seen = main.Live.Active ? main.hunter.Meshes(true).Select(x => x.Ib).ToHashSet() : new();
        string There(Mod m) => m.Meshes.Any(seen.Contains) ? "on screen" : "";
        var now = picked + "|" + string.Join("|", l.Select(m => m.On + m.Dir + There(m)));
        if (now == shown)
            return;
        shown = now;
        tell.Text = l.Count == 0 ? "No mods yet." : "Click a mod to see in the game what it changes.";
        int top = mg.FirstDisplayedScrollingRowIndex;
        mg.Rows.Clear();
        mg.ClearSelection();
        foreach (var m in l) {
            var r = mg.Rows[mg.Rows.Add(m.On ? "On" : "Off", m.Name, There(m))];
            r.Tag = m;
            r.Cells[1].Style.ForeColor = m.On ? Ui.Fg : Ui.Dim;
        }
        mg.ClearSelection();
        foreach (DataGridViewRow r in mg.Rows)
            r.Selected = Order.Key((Mod)r.Tag) == picked;
        if (top > 0 && top < mg.Rows.Count)
            mg.FirstDisplayedScrollingRowIndex = top;
    }

    async Task Switch(Mod m) {
        if (busy)
            return;
        busy = true;
        try {
            await main.ModList.Switch(m);
            Say(m.Name + (m.On ? " is off." : " is on."));
        } finally { Done(); }
    }

    async Task RefreshMods() {
        if (busy)
            return;
        busy = true;
        Say("Loading your mods again…");
        try {
            if (!await main.Reload())
                throw new UserError("The game didn't answer. This needs the game running with mods in DirectX 12.");
            Say("Your mods are loaded again.");
        } finally { Done(); }
    }

    void Done() {
        busy = false;
        shown = "";
        Fill();
    }

    // everything the mod changes turns pink in the game; clicked again, it stops
    void PointOut(Mod m) {
        bool stop = picked == Order.Key(m);   // not by its folder: that has another name when a mod is off
        picked = "";
        Lit = new();
        main.Find.PointOut(new());
        if (stop)
            Say("");
        else if (m.Meshes.Count == 0)
            Say("\"" + m.Name + "\" changes no single thing, so there's nothing to show.");
        else if (!main.Live.Active)
            Say("The game isn't connected yet. Load your character first.");
        else {
            picked = Order.Key(m);
            Lit = m.Meshes.ToHashSet();
            main.Find.PointOut(m.Meshes);
            Say(!main.hunter.OnScreen(Lit) ? "Nothing \"" + m.Name + "\" changes is on screen now." : "What \"" + m.Name + "\" changes is " + (main.hunter.InColour ? "pink now." : "blinking."));
        }
        shown = "";
        Fill();
    }

    // one line at the bottom instead of a message box in the middle of the game
    public void Say(string t, bool bad = false) {
        note.ForeColor = bad ? Ui.Bad : Ui.Fg;
        note.Text = t;
    }

    // ---- the keys

    // opens it with the mouse on it; from there it closes. While you play beside it, the first press brings the mouse and the next one closes it
    public void Toggle(nint over) {
        hold.Stop();
        if (!Open)
            Begin(over, true);
        else if (mouse && !Asking)
            Shut();
        else if (mouse)
            Back();   // a question is open: that one can't be closed for you
        else
            Reach();
    }

    // held down: the mouse is on the overlay for as long as it is
    public void Hold(nint over) {
        if (!Open)
            Begin(over, false);
        if (mouse)
            return;
        Reach();
        hold.Start();
    }

    // let go: back to the game, unless something was opened that wants an answer
    public void LetGo() {
        if (Control.MouseButtons != MouseButtons.None || reaching != 0)
            return;   // in the middle of a click or a drag
        hold.Stop();
        if (Open && mouse && !Asking)
            Back();
    }

    // the question or window that's open on top of it, or itself
    nint Topmost => OwnedForms.LastOrDefault(x => x.Visible)?.Handle ?? GameWindow.Top(Handle);
    bool Asking => IsHandleCreated && Topmost != Handle;

    void Begin(nint over, bool reach) {
        game = over;
        var at = GameWindow.Place(over);
        if (at.Width < U(300) || at.Height < U(300))
            return;
        Open = true;
        Say("");
        Size = new(Math.Min(U(470), at.Width - U(20)), Math.Min(U(860), at.Height - U(90)));
        Put(at);
        main.Make.Lend(find);
        Words();
        Show();
        Mode(reach);
        if (main.hunter is { Connected: true })
            main.Try(() => main.Live.GoLive());
        else
            Say("The game isn't connected yet. Load your character first.");
        Turn(list.Visible);
        main.Tick();
        main.Find.InOrder();
        if (reach)
            Reach();
    }

    void Words() {
        string open = KeyNames.Say(main.s.OverlayKey), take = KeyNames.Say(main.s.MouseKey);
        keys.Text = (mouse ? "Click the game to play on" : take == "" ? open + ": use the mouse here" : "Hold " + take + ": use the mouse here") + (open == "" ? "" : mouse ? ".  " + open + ": close" : "");
    }

    void Put(Rectangle at) => Location = new(Math.Clamp(at.Right - Width - off.X, at.Left, Math.Max(at.Left, at.Right - Width)), Math.Clamp(at.Top + off.Y, at.Top, Math.Max(at.Top, at.Bottom - Height)));

    // mouse: it takes clicks. Otherwise it only shows, a little see-through, and the game gets them
    void Mode(bool on) {
        mouse = on;
        Opacity = on ? .97 : .8;
        if (IsHandleCreated)
            UpdateStyles();
        Words();
        Invalidate();
    }

    void Reach() {
        Mode(true);
        reaching = Environment.TickCount64;
        if (main.hunter is { CanKeys: true })
            main.hunter.ToFront(Topmost);
        GameWindow.ToFront(Topmost);
    }

    // it's in front now, so the mouse is ours: out of the middle, where the game keeps it, and onto the panel
    void Arrived() {
        reaching = 0;
        was = Cursor.Position;
        GameWindow.FreeMouse();
        if (!Bounds.Contains(Cursor.Position))
            Cursor.Position = new(Left + Width / 2, Top + Height / 3);
    }

    long reaching;   // when it asked to be in front, 0 = it is or doesn't want to be

    void Back() {
        reaching = 0;
        Mode(false);
        if (was is { } p)
            Cursor.Position = p;
        was = null;
        GameWindow.ToFront(game);
    }

    public void Shut() {
        if (!Open)
            return;
        bool back = mouse;
        End();
        if (back)
            GameWindow.ToFront(game);
    }

    // the big window was opened: step 1 goes back to it. Not while a question is open here: Windseal takes no clicks until it's answered, so it
    // may not be left out of sight. It comes to the front once the big window is done getting there
    public void Drop() {
        if (Asking)
            BeginInvoke(() => GameWindow.ToFront(Topmost));
        else if (Open)
            End();
    }

    // on to the big window: for step 2, and for everything that isn't here
    public void ToBig() {
        if (!Open)
            return;
        End(true);
        if (main.WindowState == FormWindowState.Minimized)
            main.WindowState = FormWindowState.Normal;
        main.Activate();
    }

    void End(bool keep = false) {
        hold.Stop();
        Open = mouse = false;
        reaching = 0;
        was = null;
        if (!keep && main.Live.Active && !main.Live.Busy)
            main.Find.StopHunt();   // nothing blinks or stands still once it's closed
        main.Make.TakeBack();
        Hide();
    }

    // from the window's timer: it's only there while the game is in front, or something of ours on top of it
    public void Follow() {
        if (!Open)
            return;
        var front = GameWindow.Front();
        var at = GameWindow.Place(game);
        if (at.IsEmpty && !GameWindow.IsThere(game)) {
            End();
            return;
        }
        bool isGame = front != 0 && GameWindow.Is(front), ours = front != 0 && !isGame && GameWindow.Ours(front), here = !at.IsEmpty && (isGame || ours || front == 0);
        if (Visible != here && !Asking) {
            if (here)
                Show();
            else
                Hide();
        }
        if (ours && reaching != 0)
            Arrived();
        else if (reaching != 0 && Environment.TickCount64 - reaching > 1000) {
            Log.Problem("the overlay couldn't get in front of the game");
            reaching = 0;
        }
        if (isGame && mouse && reaching == 0 && !hold.Enabled)
            Mode(false);   // the game was clicked
        if (ours && !mouse)
            Mode(true);
        if (here && !dragging)
            Put(at);
    }

    // beside the panel, where it doesn't cover it
    public void Beside(Form f) {
        if (!Open)
            return;
        var at = GameWindow.Place(game);
        f.TopMost = true;
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new(Math.Max(at.Left, Left - f.Width - U(10) >= at.Left ? Left - f.Width - U(10) : Right + U(10)), Math.Clamp(Top, at.Top, Math.Max(at.Top, at.Bottom - f.Height)));
    }

    // ---- moving it

    bool dragging;
    Point from;

    void Drag(object o, MouseEventArgs e) {
        if (e.Button != MouseButtons.Left)
            return;
        var c = (Control)o;
        dragging = true;
        from = new(Cursor.Position.X - Left, Cursor.Position.Y - Top);
        void Move(object _, MouseEventArgs m) => Location = new(Cursor.Position.X - from.X, Cursor.Position.Y - from.Y);
        void Up(object _, MouseEventArgs m) {
            c.MouseMove -= Move;
            c.MouseUp -= Up;
            dragging = false;
            var at = GameWindow.Place(game);
            off = new(at.Right - Right, Top - at.Top);
            Put(at);
        }
        c.MouseMove += Move;
        c.MouseUp += Up;
    }

    protected override void OnLayout(LayoutEventArgs e) {
        base.OnLayout(e);
        if (find is { Width: > 100 })
            MainForm.Wrap(find, find.Width - 12);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (key == Keys.Escape) {
            if (list.Visible || !main.Find.Back())
                Back();
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (e.CloseReason == CloseReason.UserClosing) {   // Alt+F4 closes the panel, not what it's made of
            e.Cancel = true;
            Shut();
        }
        base.OnFormClosing(e);
    }
}
