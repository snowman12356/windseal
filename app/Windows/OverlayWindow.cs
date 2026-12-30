namespace WwmTool;

// A slim panel over the game: step 1 of Make a mod, and your mods with their switches. One key opens and closes it. While you play it only shows, and
// clicks go through it to the game; hold the other key and the mouse is on it. Its edges make it larger or smaller. An ordinary window on top of
// the game's, nothing inside the game
public sealed class OverlayWindow : InkWindow {
    readonly MainForm main;
    readonly Panel find = new(), list;
    readonly InkButton tabFind, tabMods;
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
        ResizeRedraw = true;
        MaximizeBox = false;
        Padding = new(U(10), U(8), U(10), U(8));
        off = new(U(16), U(60));
        InkButton Tab(string words, bool mods) {
            var b = (InkButton)Ui.InkBtn(words, (_, _) => Turn(mods));
            b.As = InkButton.Shape.Tab;
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0, 0, U(6), 0);
            b.Size = new(TextRenderer.MeasureText(words, new Font("Segoe UI Semibold", 11f)).Width + U(12), U(38));
            return b;
        }
        tabFind = Tab("Make a mod", false);
        tabMods = Tab("My mods", true);
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new(0), Cursor = Cursors.SizeAll };
        tabs.Controls.AddRange(new Control[] { tabFind, tabMods });
        foreach (Control c in tabs.Controls)
            c.Cursor = Cursors.Hand;
        tabs.MouseDown += Drag;
        var shut = new Label {
            Text = "✕", ForeColor = Ui.Dim, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Right, Width = U(34), Font = new Font("Segoe UI", 12f),
            AccessibleName = "Close the overlay"
        };
        shut.Click += (_, _) => Shut();
        // the tabs, a thin line under them, and the empty part of this strip moves the panel
        var head = new Panel { Dock = DockStyle.Top, Height = U(46), Padding = new(0, 0, 0, U(8)) };
        head.Controls.Add(tabs);
        head.Controls.Add(shut);
        head.Paint += (_, e) => {
            using var rule = new Pen(Ui.Line, 1);
            e.Graphics.DrawLine(rule, U(4), head.Height - U(5), head.Width - U(4), head.Height - U(5));
        };
        var big = new LinkLabel {
            Text = "Open Windseal", AutoSize = false, Dock = DockStyle.Right, Width = U(108), Font = new Font("Segoe UI", 9f), LinkColor = Ui.Dim, ActiveLinkColor = Ui.Fg,
            LinkBehavior = LinkBehavior.HoverUnderline, TextAlign = ContentAlignment.TopRight
        };
        big.LinkClicked += (_, _) => ToBig();
        mg.MultiSelect = false;
        mg.ColumnHeadersVisible = false;
        mg.RowTemplate.Height = U(40);
        mg.CellBorderStyle = DataGridViewCellBorderStyle.None;
        mg.BackgroundColor = mg.DefaultCellStyle.BackColor = Ui.Bg;
        mg.DefaultCellStyle.SelectionBackColor = Color.FromArgb(70, 32, 28);
        foreach (var st in new[] { mg.RowsDefaultCellStyle, mg.AlternatingRowsDefaultCellStyle, mg.RowTemplate.DefaultCellStyle }) {
            st.BackColor = Ui.Bg;
            st.SelectionBackColor = Color.FromArgb(70, 32, 28);
        }
        foreach (DataGridViewColumn c in mg.Columns)
            c.DefaultCellStyle.BackColor = Ui.Bg;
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
        var reload = (InkButton)Ui.InkBtn("Refresh mods", (_, _) => main.TryAsync(RefreshMods));
        reload.As = InkButton.Shape.Row;
        reload.AutoSizeMode = AntdUI.TAutoSize.None;
        reload.Height = U(42);
        tell.Padding = new(0, U(4), 0, U(4));
        reload.Dock = DockStyle.Bottom;
        list = Ui.Stack(tell, mg);
        list.Controls.Add(reload);
        var pages = new Panel();
        foreach (var c in new[] { find, list }) {
            c.Dock = DockStyle.Fill;
            pages.Controls.Add(c);
        }
        var body = Ui.Stack(head, pages);
        body.Dock = DockStyle.Fill;
        var foot = new Panel();
        note.Dock = DockStyle.Top;
        foot.Dock = DockStyle.Bottom;
        foot.Height = U(62);
        var under = new Panel { Dock = DockStyle.Fill };
        under.Controls.Add(keys);
        under.Controls.Add(big);
        keys.Dock = DockStyle.Fill;
        foot.Controls.Add(under);
        foot.Controls.Add(note);
        under.BringToFront();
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

    [System.Runtime.InteropServices.DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint h, int what, ref int value, int size);

    // Windows rounds the corners and draws the edge: faint while you play, gold while the mouse is on it
    void Rim() {
        if (!IsHandleCreated)
            return;
        var c = mouse ? Ui.Hot : Ui.Line;
        int round = 2, edge = c.R | c.G << 8 | c.B << 16;
        DwmSetWindowAttribute(Handle, 33, ref round, 4);
        DwmSetWindowAttribute(Handle, 34, ref edge, 4);
    }

    // ---- your mods

    void Turn(bool mods) {
        list.Visible = mods;
        find.Visible = !mods;
        tabMods.Picked = mods;
        tabFind.Picked = !mods;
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

    // held down: the mouse is on the overlay for as long as it is. It doesn't open it: Caps Lock is a key people press while they play
    public void Hold(nint over) {
        if (!Open || mouse)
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
        MinimumSize = new(Math.Min(U(260), at.Width - U(20)), Math.Min(U(440), at.Height - U(90)));   // all of step 1's buttons still fit
        int wide = main.s.OverlayWide, high = main.s.OverlayHigh;
        Size = new(Math.Min(U(wide > 0 ? wide : 350), at.Width - U(20)), Math.Min(U(high > 0 ? high : 720), at.Height - U(high > 0 ? 20 : 90)));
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
        keys.Text = mouse && open != "" && Width < U(340) ? open + ": close" : (mouse ? "Click the game to play on" : take == "" ? open + ": use the mouse here" : "Hold " + take + ": use the mouse here") + (open == "" ? "" : mouse ? ".  " + open + ": close" : "");
    }

    void Put(Rectangle at) => Location = new(Math.Clamp(at.Right - Width - off.X, at.Left, Math.Max(at.Left, at.Right - Width)), Math.Clamp(at.Top + off.Y, at.Top, Math.Max(at.Top, at.Bottom - Height)));

    // mouse: it takes clicks. Otherwise it only shows, a little see-through, and the game gets them
    void Mode(bool on) {
        mouse = on;
        Opacity = on ? .97 : .8;
        if (IsHandleCreated)
            UpdateStyles();
        Rim();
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

    // ---- its size

    const int HitTest = 0x84, SizeStart = 0x231, SizeEnd = 0x232;
    Size sized;

    // there's no frame, so Windows has to be told where the edges and corners are
    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
        if (m.Msg == HitTest && mouse) {
            var p = PointToClient(new Point((short)(long)m.LParam, (short)((long)m.LParam >> 16)));
            if (Edge(p) is int e && e != 0)
                m.Result = e;
        } else if (m.Msg == SizeStart) {
            dragging = true;
            sized = Size;
        } else if (m.Msg == SizeEnd) {
            dragging = false;
            if (Size != sized)
                Keep();
        }
    }

    // Windows' own numbers: 10 left, 11 right, 12 top, 15 bottom, and their corners in between. 0 = not on an edge
    public int Edge(Point p) {
        int grip = U(8), corner = U(16);
        bool near(int at, int end, int by) => at >= 0 && at < end && (at < by || at >= end - by);
        if (!ClientRectangle.Contains(p) || !near(p.X, Width, grip) && !near(p.Y, Height, grip))
            return 0;
        int x = near(p.X, Width, corner) ? p.X < corner ? 1 : 2 : 0, y = near(p.Y, Height, corner) ? p.Y < corner ? 3 : 6 : 0;
        return x + y == 0 ? 0 : 9 + x + y;
    }

    // it was dragged to this size: it stays where it is, and is that large the next time
    public void Keep() {
        var at = GameWindow.Place(game);
        if (!at.IsEmpty) {
            Size = new(Math.Min(Width, at.Width), Math.Min(Height, at.Height));
            off = new(at.Right - Right, Top - at.Top);
            Put(at);
        }
        main.s.OverlayWide = (int)Math.Round(Width * 96.0 / DeviceDpi);
        main.s.OverlayHigh = (int)Math.Round(Height * 96.0 / DeviceDpi);
        main.Try(main.s.Save);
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
        if (main != null && main.s != null)
            Words();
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
