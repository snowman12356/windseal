using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
namespace WwmTool;

// A card with cut corners like the Play button: a gold ink picture, a name and a line under it. With an action the whole card is a button.
public class ToolCard : Control {
    readonly bool button;
    bool over;
    readonly string art;
    string line = "";

    public ToolCard(string name, string art, string line, Action click = null) {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor,
            true);
        button = click != null;
        SetStyle(ControlStyles.Selectable, button);
        TabStop = button;
        BackColor = Color.Transparent;
        Text = name;
        this.art = art;
        Line = line;
        Dock = DockStyle.Fill;
        if (button) {
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            Click += (_, _) => click();
        }
    }

    public string Line {
        get => line; set {
            if (line == value)
                return;
            line = value;
            AccessibleDescription = value;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e) {
        over = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e) {
        over = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e) {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e) {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        if (button && e.KeyCode is Keys.Enter or Keys.Space)
            OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool lit = button && (over || Focused);
        using (var path = PlayButton.Frame(new RectangleF(k, k, Width - 2 * k - 1, Height - 2 * k - 1), 8 * k)) {
            using var fill = new SolidBrush(lit ? Color.FromArgb(44, 40, 34) : Ui.Card);
            using var edge = new Pen(lit ? Ui.Hot : Color.FromArgb(105, Ui.Hot), 1.2f * k);
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        int left = (int)(56 * k), half = Height / 2, room = Width - left - (int)(14 * k), top = (int)(10 * k);
        using var big = new Font(Ui.Serif, 12.5f);
        using var small = new Font("Segoe UI", 9.5f);
        InkArt.Draw(g, art, 30 * k, Height / 2f, 34 * k);
        TextRenderer.DrawText(g, Text, big,
            new Rectangle(left, top, Controls.Cast<Control>().FirstOrDefault(c => c.Visible) is { } b ? b.Left - left - (int)(4 * k) : room, half - top), Ui.Fg,
            flags | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, line, small, new Rectangle(left, half, room, half - top), Ui.Dim, flags | TextFormatFlags.PathEllipsis);
    }
}

// The little gold ink pictures on the cards, all drawn here on a 40 by 40 square around the middle.
public static class InkArt {
    public static void Draw(Graphics g, string what, float x, float y, float size) {
        var was = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(x, y);
        g.ScaleTransform(size / 40f, size / 40f);
        using var pen = new Pen(Ui.Hot, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var thin = new Pen(Ui.Hot, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var ink = new SolidBrush(Ui.Hot);
        void Line(Pen p, params float[] v) {
            var at = new PointF[v.Length / 2];
            for (int i = 0; i < at.Length; i++)
                at[i] = new(v[2 * i], v[2 * i + 1]);
            g.DrawLines(p, at);
        }
        void Curve(Pen p, params float[] v) {
            var at = new PointF[v.Length / 2];
            for (int i = 0; i < at.Length; i++)
                at[i] = new(v[2 * i], v[2 * i + 1]);
            g.DrawCurve(p, at);
        }
        void Brush(float dx, float dy, float s = 1) {   // a writing brush, its tip at dx, dy
            PointF P(float a, float b) => new(dx + a * s, dy + b * s);
            using (var handle = new Pen(Ui.Hot, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(handle, P(29, -33), P(13, -15));
            g.FillClosedCurve(ink, new[] { P(14, -17), P(7, -11), P(0, 0), P(10, -6), P(17, -13) });
        }
        switch (what) {
            case "add":     // something dropping into a box
                Line(pen, -16, 2, -16, 16, 16, 16, 16, 2);
                g.DrawLine(pen, 0, -17, 0, 6);
                Line(pen, -7, -1, 0, 6, 7, -1);
                break;
            case "check":   // a looking glass
                g.DrawEllipse(pen, -15, -15, 23, 23);
                Line(pen, 5, 5, 16, 16);
                g.DrawArc(thin, -10.5f, -10.5f, 14, 14, 185, 75);
                break;
            case "new":     // a brush making its first stroke
                Brush(-12, 12);
                Curve(pen, -17, 16, -7, 19, 5, 13, 17, 15);
                break;
            case "log":     // a scroll of writing
                g.DrawRectangle(pen, -10, -13, 20, 26);
                g.DrawEllipse(pen, -15, -18, 30, 6);
                g.DrawEllipse(pen, -15, 12, 30, 6);
                foreach (var d in new[] { -6f, 0, 6 })
                    g.DrawLine(thin, -5, d, 5, d);
                break;
            case "todds":   // a painting wrapped up, ready for the game
                Line(pen, -15, -6, 0, -13, 15, -6, 15, 10, 0, 17, -15, 10, -15, -6, 0, 1, 15, -6);
                g.DrawLine(pen, 0, 1, 0, 17);
                Line(thin, -7.5f, -9.5f, 7.5f, -2.5f, 7.5f, 3);
                break;
            case "topng":   // a fan to paint on
                g.DrawArc(pen, -19, -14, 38, 38, 205, 130);
                g.DrawArc(thin, -9, -4, 18, 18, 205, 130);
                Line(pen, -17.2f, -3, 0, 14, 17.2f, -3);
                foreach (var (a, b) in new[] { (-9f, -11.5f), (0f, -14f), (9f, -11.5f) })
                    g.DrawLine(thin, 0, 14, a, b);
                break;
            case "play":    // a gong on its stand, struck when it starts
                Line(pen, -17, 17, -17, -15, 17, -15, 17, 17);
                g.DrawEllipse(pen, -10, -8, 20, 20);
                g.FillEllipse(ink, -3, -1, 6, 6);
                g.DrawLine(thin, -5, -15, -5, -7);
                g.DrawLine(thin, 5, -15, 5, -7);
                break;
            case "mods":    // a stitched book
                g.DrawRectangle(pen, -13, -17, 26, 34);
                g.DrawLine(thin, -7, -17, -7, 17);
                foreach (var d in new[] { -11f, -3, 5, 12 })
                    g.DrawLine(thin, -13, d, -7, d);
                g.DrawRectangle(thin, 0, -12, 8, 17);
                break;
            case "pictures":   // a hanging scroll with mountains
                g.DrawLine(pen, -15, -15, 15, -15);
                g.DrawLine(pen, -15, 15, 15, 15);
                g.DrawRectangle(thin, -11, -15, 22, 30);
                Line(thin, -11, 9, -3, -2, 2, 5, 6, 0, 11, 7);
                g.DrawEllipse(thin, 2, -10, 5, 5);
                break;
            case "library":    // rolled scrolls stacked on a shelf
                foreach (var (a, b) in new[] { (-16f, 2f), (-5.5f, 2f), (5f, 2f), (-10.75f, -8.5f), (-.25f, -8.5f) }) {
                    g.DrawEllipse(pen, a, b, 10.5f, 10.5f);
                    g.FillEllipse(ink, a + 3.75f, b + 3.75f, 3, 3);
                }
                g.DrawLine(pen, -18, 16, 18, 16);
                break;
            case "backups":    // a brushed circle that comes back round
                g.DrawArc(pen, -15, -15, 30, 30, 250, 305);
                Line(pen, -12, -17, -5, -14.5f, -9, -7.5f);
                Line(thin, 0, -7, 0, 0, 6, 4);
                break;
            case "removed":    // a woven basket
                g.DrawEllipse(pen, -15, -14, 30, 8);
                Line(pen, -14, -8, -10, 16, 10, 16, 14, -8);
                Curve(thin, -12.5f, 1, 0, 5, 12.5f, 1);
                Curve(thin, -11, 9, 0, 12, 11, 9);
                break;
            case "game":       // a gate with a sweeping roof
                Curve(pen, -19, -12, -9, -9, 0, -13, 9, -9, 19, -12);
                g.DrawLine(pen, -13, -3, 13, -3);
                g.DrawLine(pen, -10, -9, -10, 16);
                g.DrawLine(pen, 10, -9, 10, 16);
                g.DrawLine(thin, 0, -12, 0, -3);
                break;
            case "paint":      // an inkstone and brush
                g.DrawEllipse(pen, -17, 3, 34, 14);
                g.FillEllipse(ink, -8, 7, 14, 5);
                Brush(-3, 8, .68f);
                break;
            case "blender":    // a block to shape
                Line(pen, 0, -17, 15, -8.5f, 15, 8.5f, 0, 17, -15, 8.5f, -15, -8.5f, 0, -17);
                Line(pen, -15, -8.5f, 0, 0, 15, -8.5f);
                g.DrawLine(pen, 0, 0, 0, 17);
                break;
        }
        g.Restore(was);
    }
}

public class PartName : Control {
    string hint;

    public string Hint {
        get => hint; set {
            if (hint == value)
                return;
            hint = value;
            AccessibleDescription = value;
            Invalidate();
        }
    }

    public PartName(string text, string hint = "") {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Text = text;
        this.hint = hint;
        AccessibleRole = AccessibleRole.StaticText;
        Dock = DockStyle.Fill;
        Margin = new(0);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        using var big = new Font(Ui.Serif, 12.5f);
        using var small = new Font("Segoe UI", 9f);
        int a = TextRenderer.MeasureText(g, Text, big, Size.Empty, flags).Width,
            b = hint == "" ? 0 : TextRenderer.MeasureText(g, hint, small, Size.Empty, flags).Width;
        TextRenderer.DrawText(g, Text, big, new Rectangle(0, 0, a, Height), Ui.Hot, flags);
        if (b > 0)
            TextRenderer.DrawText(g, hint, small, new Rectangle(Width - b, 0, b, Height), Ui.Dim, flags);
        var rule = new RectangleF(a + 12 * k, Height / 2f, Width - a - b - 24 * k, k);
        if (rule.Width < 4)
            return;
        using var fade = new LinearGradientBrush(rule, Color.FromArgb(150, Ui.Hot), Color.FromArgb(0, Ui.Hot), LinearGradientMode.Horizontal);
        g.FillRectangle(fade, rule);
    }
}

public partial class MainForm {
    // one folder or program. Clear is there only when it isn't on its default
    record Place(string Name, string Where, string About, Func<Task> Change, Action Clear = null);
    readonly List<(ToolCard card, AntdUI.Button reset)> places = new();

    ToolCard loaderCard;

    Control ToolsPage() {
        const int Across = 3;
        int U(int n) => LogicalToDeviceUnits(n);
        var t = new TableLayoutPanel { ColumnCount = Across, RowCount = 0 };
        for (int i = 0; i < Across; i++)
            t.ColumnStyles.Add(new(SizeType.Percent, 100f / Across));
        var rows = new List<RowStyle>();
        void Part(PartName title, params Control[] cards) {
            int row = t.RowCount++;
            t.RowStyles.Add(new(SizeType.Absolute, U(34)));
            t.Controls.Add(title, 0, row);
            t.SetColumnSpan(title, Across);
            for (int i = 0; i < cards.Length; i++) {
                if (i % Across == 0) {
                    row = t.RowCount++;
                    var r = new RowStyle(SizeType.Absolute, U(62));
                    rows.Add(r);
                    t.RowStyles.Add(r);
                }
                cards[i].Margin = new(0, 0, i % Across == Across - 1 ? 0 : U(8), U(8));
                t.Controls.Add(cards[i], i % Across, row);
            }
        }
        ToolCard Do(string name, string art, string line, Func<Task> act) => new(name, art, line, () => TryAsync(act));
        ToolCard Spot(string name, string art) {
            int i = places.Count;
            var c = new ToolCard(name, art, "", () => UsePlace(i, false));
            var b = Ui.Btn("Reset", (_, _) => UsePlace(i, true));
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Font = new Font("Segoe UI Semibold", 8.5f);
            b.Size = new(U(52), U(24));
            b.Padding = new(0);
            b.Margin = new(0);
            b.AccessibleName = "Reset " + name;
            b.Visible = false;
            c.Controls.Add(b);
            c.Layout += (_, _) => b.Location = new(c.Width - b.Width - U(8), U(8));
            places.Add((c, b));
            return c;
        }
        Part(new("Mods and pictures"), Do("Check all mods", "check", "Missing files, clashes, typos", CheckAll),
            Do("New empty mod…", "new", "A blank mod to fill in", NewEmpty), loaderCard = Do("Loader log", "log", "From the last time you played", LoaderLog),
            Do("PNG → DDS…", "todds", "Pictures for a mod", ToDds), Do("DDS → PNG…", "topng", "Pictures you can edit", ToPng),
                Do("When you play…", "play", "ReShade, DLLs, commands", WhenPlaying));
        // in the same order as Places()
        Part(new("Folders and programs", "Click one to change it"), Spot("Mods", "mods"), Spot("Pictures", "pictures"), Spot("Library", "library"),
            Spot("Backups", "backups"), Spot("Removed mods", "removed"), Spot("Game", "game"), Spot("Paint program", "paint"), Spot("Blender", "blender"));
        t.RowCount++;
        t.RowStyles.Add(new(SizeType.Percent, 100));
        // taller cards when there's room; everything still fits in the smallest window
        t.SizeChanged += (_,
            _) => {
                int h = Math.Clamp((t.Height - 2 * U(34)) / rows.Count, U(56),
                U(80));
                if (rows[0].Height == h)
                    return;
                t.SuspendLayout();
                foreach (var r in rows)
                    r.Height = h;
                t.ResumeLayout();
            };

        LinkLabel Link(string text, Action act) {
            var l = new LinkLabel {
                Text = text, AutoSize = true, Font = new Font("Segoe UI", 9.5f), LinkColor = Ui.Hot, ActiveLinkColor = Ui.Fg,
                LinkBehavior = LinkBehavior.HoverUnderline, Margin = new(0, 0, U(20), 0), UseMnemonic = false
            };
            l.LinkClicked += (_, _) => act();
            return l;
        }
        var links = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new(0) };
        links.Controls.Add(Link("Licence and credits…", () => Try(() => { using var w = new LegalWindow(); w.ShowDialog(this); })));
        links.Controls.Add(Link("Uninstall…", () => TryAsync(RemoveWindseal)));
        var about = new FlowLayoutPanel {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(0, U(4), 0, U(4))
        };
        AddCredits(about);
        about.Controls.Add(links);
        t.Dock = DockStyle.Fill;
        var whole = new Panel();
        whole.Controls.Add(t);
        whole.Controls.Add(about);
        return whole;
    }

    void UsePlace(int i, bool reset) => TryAsync(async () => {
        var p = Places()[i];
        if (!reset)
            await p.Change();
        else if (p.Clear != null) {
            p.Clear();
            s.Save();
        } else
            return;
        LoadFolders();
    });

    void LoadFolders() {
        var v = Game.LoaderVersion(s.Win64r);
        loaderCredit.Text = LoaderCredit(v);
        loaderCard.Line = v == "" ? "From the last time you played" : "Version " + v + ", from your last game";
        var list = Places();
        for (int i = 0; i < list.Count; i++) {
            var (card, reset) = places[i];
            var p = list[i];
            card.Line = p.Where;
            reset.Visible = p.Clear != null;
            tip.SetToolTip(card, p.Where + (p.About == "" ? "" : "\n" + p.About));
        }
    }

    List<Place> Places() {
        string Dir(string t) {
            using var d = new FolderBrowserDialog { Description = t, UseDescriptionForTitle = true, ShowNewFolderButton = true };
            return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
        }
        // the ones on this PC to choose from, and picking wwm.exe by hand
        void PickGame() {
            const string hand = "Pick it myself…";
            var l = Versions.All();
            var other = l.Where(p => !p.Folder.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase)).ToList();
            string w = null;
            if (other.Count > 0) {
                var a = AskFor(this, "Which game?", "Use this one", ("", Versions.Label(other[0]), l.Select(Versions.Label).Append(hand).ToArray()));
                if (a == null)
                    return;
                w = l.FirstOrDefault(p => Versions.Label(p) == a[0])?.Folder;
                if (w == null && a[0] != hand)
                    throw new Exception("Pick one from the list.");
            }
            w ??= Exe("Find wwm.exe in Engine\\Binaries\\Win64r", "wwm.exe") is { } f ? Path.GetDirectoryName(f) : null;
            if (w != null && !w.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase))
                UseGame(w);
        }
        string Exe(string t, string filter) {
            using var d = new OpenFileDialog { Filter = filter + "|" + filter, Title = t };
            return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
        }
        async Task PickMods() {
            var d = Dir("Pick your mods folder, or an empty folder to copy your setup into");
            if (d == null)
                return;
            await Work(() => Folders.UseMods(s, d));
            Say("Mods folder changed");
        }
        Task Own(string t, Action<string> put) => Now(() => {
            var d = Dir(t);
            if (d == null)
                return;
            if (d.StartsWith(s.ModsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || d.Equals(s.ModsDir, StringComparison.OrdinalIgnoreCase))
                throw new Exception("Pick a folder outside the mods folder, or the game would try to load what's in it.");
            put(d);
            s.Save();
        });
        Task Program(string t, string filter, Action<string> put) => Now(() => {
            if (Exe(t, filter) is not { } f)
                return;
            put(f);
            s.Save();
        });
        return new() {
            new("Mods", s.ModsDir, "An empty folder gets a copy of your current setup. The old folder stays where it is.", PickMods),
            new("Pictures", s.Textures, "", () => Own("Where should pictures go?", d => s.TexturesDir = d), s.TexturesDir == "" ? null : () => s.TexturesDir = ""),
            new("Library", s.Library, "Things you collected from the game. What's already there stays in the old folder.",
                () => Own("Where should the library go?", d => s.LibraryDir = d), s.LibraryDir == "" ? null : () => s.LibraryDir = ""),
            new("Backups", s.Backup, "", () => Own("Where should backups go?", d => s.BackupsDir = d), s.BackupsDir == "" ? null : () => s.BackupsDir = ""),
            new("Removed mods", s.Removed, "", () => Own("Where should removed mods go?", d => s.RemovedDir = d),
                s.RemovedDir == "" ? null : () => s.RemovedDir = ""),
            new("Game", s.Win64r == "" ? "Not found" : s.Win64r, "", () => Now(PickGame)),
            new("Paint program", s.Paint == "" ? "Windows default" : s.Paint, "", () => Program("Pick your paint program", "*.exe", f => s.Paint = f),
                s.Paint == "" ? null : () => s.Paint = ""),
            new("Blender", Shapes.FindBlender(s) ?? "Not found", "", () => Program("Find blender.exe", "blender.exe", f => s.Blender = f),
                s.Blender == "" ? null : () => s.Blender = ""),
        };
    }

    async Task NewEmpty() {
        var a = AskFor(this, "New empty mod", "Create", ("Name", "", null), ("Group (optional)", "", Mods.Groups(s).ToArray()), ("Mesh ID (optional)", "", null));
        if (a == null)
            return;
        if (a[2] != "" && !Regex.IsMatch(a[2], "^[0-9a-fA-F]{8}$"))
            throw new Exception("A mesh ID is 8 characters, 0-9 and a-f.");
        var d = Mods.Blank(s, a[0], a[1], a[2].ToLowerInvariant());
        Go("My mods");
        LoadMods(d);
        Edit(mods.First(x => x.Dir.Equals(d, StringComparison.OrdinalIgnoreCase)));
        await Task.CompletedTask;
    }

    async Task ToDds() {
        using var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.bmp", Multiselect = true };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        await Work(() => {
            if (d.FileNames.All(f => f.EndsWith("_alpha.png")))
                throw new Exception("An _alpha picture is the see-through part of another one. Pick the main picture, and this is used with it.");
            foreach (var f in d.FileNames) {
                if (f.EndsWith("_alpha.png"))
                    continue;
                var o = Path.ChangeExtension(f, ".dds");
                if (File.Exists(o))
                    throw new Exception(Path.GetFileName(o) + " already exists. Move it away first.");
                var al = Path.ChangeExtension(f, null) + "_alpha.png";
                Tex_.ToDds(f, File.Exists(al) ? al : null, false, o, true);
            }
        });
        Say("Done");
    }

    async Task ToPng() {
        using var d = new OpenFileDialog { Filter = "DDS|*.dds", Multiselect = true };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        await Work(() => {
            foreach (var f in d.FileNames) {
                var o = Path.ChangeExtension(f,
            ".png");
                if (File.Exists(o))
                    throw new Exception(Path.GetFileName(o) + " already exists. Move it away first.");
                Tex_.DdsToPng(f, o, null);
            }
        });
        Say("Done");
    }

    async Task CheckAll() {
        var sb = new System.Text.StringBuilder();
        await Work(() => {
            foreach (var m in Mods.List(s)) {
                var r = Mods.Check(s,
            m);
                if (r.Count > 0)
                    sb.Append(m.Name + ":\n• " + string.Join("\n• ", r.Take(8)) + "\n\n");
            }
        });
        Say(sb.Length == 0 ? "No mistakes found" : sb.ToString().Trim());
    }

    Task LoaderLog() {
        var log = Game.LoaderLog(s.Win64r);
        if (!File.Exists(log))
            throw new Exception("There's no loader log yet. It's written when you play with mods.");
        Ui.Open(log);
        return Task.CompletedTask;
    }
}
