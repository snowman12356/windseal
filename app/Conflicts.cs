using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
namespace WwmTool;

// One place in a mod's .ini that changes something in the game, and the files it brings in for it
public record Spot(string File, int Line, string Id, HashSet<string> Sets, List<string> Uses, string Range);
// Two mods that are on and change the same thing. Mine is the mod the mark is on
public record Clash(Mod Other, string Kind, string What, Spot Mine, Spot Theirs, bool Both);

public static class Conflicts {
    static readonly Regex Head = new(@"^\[([^\]]+)\]"), Slot = new(@"^((ps|vs|cs|gs|ds|hs)-(t|cb)\d+|vb\d+|ib|handling|draw\w*|run)$");

    // section kind → everything the mod changes of that kind. Keys are listed as their own kind
    static List<(string kind, Spot spot)> Read(Mod m) {
        var all = new List<(string, Spot)>();
        foreach (var f in m.Inis) {
            string[] l;
            try {
                l = IniText.Lines(f);
            } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string sec = "";
            foreach (var raw in l) {
                var t = raw.Trim();
                if (Head.Match(t) is { Success: true } h) {
                    sec = h.Groups[1].Value;
                    continue;
                }
                var i = t.IndexOf('=');
                if (i > 0 && !t.StartsWith(';') && sec.StartsWith("Resource", StringComparison.OrdinalIgnoreCase)
                    && t[..i].Trim().Equals("filename", StringComparison.OrdinalIgnoreCase))
                    files[sec] = t[(i + 1)..].Trim();
            }
            string kind = null, id = null, range = "";
            int at = 0;
            var sets = new HashSet<string>();
            var uses = new List<string>();
            void End() {
                if (kind != null && id != null && id.Trim('0') != "")
                    all.Add((kind, new Spot(f, at, id, sets, uses.Distinct().ToList(), range)));
                kind = id = null;
                range = "";
                sets = new();
                uses = new();
            }
            for (int n = 0; n < l.Length; n++) {
                var t = l[n].Trim();
                if (t == "" || t.StartsWith(';'))
                    continue;
                if (Head.Match(t) is { Success: true } h) {
                    End();
                    var s = h.Groups[1].Value;
                    kind = s.StartsWith("TextureOverride", StringComparison.OrdinalIgnoreCase) ? "mesh"
                        : s.StartsWith("ShaderOverride", StringComparison.OrdinalIgnoreCase) ? "shader" : s.StartsWith("Key", StringComparison.OrdinalIgnoreCase)
                        ? "key" : null;
                    continue;
                }
                var i = t.IndexOf('=');
                if (kind == null || i < 1)
                    continue;
                var k = t[..i].Trim().ToLowerInvariant();
                var v = t[(i + 1)..].Trim();
                if (kind == "key") {
                    if (k == "key") {
                        if (id != null) {
                            var x = kind;
                            End();
                            kind = x;
                        }
                        id = Mods.Nice(v);
                        at = n + 1;
                    }
                    continue;
                }
                if (k == "hash") {
                    id = v.ToLowerInvariant();
                    at = n + 1;
                } else if (k is "match_first_index" or "match_index_count")
                    range += k + v + " ";
                else if (Slot.IsMatch(k)) {
                    sets.Add(k);
                    foreach (var r in Mods.Uses(v))
                        if (files.TryGetValue(r, out var file))
                            uses.Add(file);
                }
            }
            End();
        }
        return all;
    }

    // what clashes for each mod that's on, by its folder
    public static Dictionary<string, List<Clash>> Find(Settings s, List<Mod> mods) {
        var r = new Dictionary<string, List<Clash>>(StringComparer.OrdinalIgnoreCase);
        var on = mods.Where(m => m.On).Select(m => (m, all: Read(m))).ToList();
        foreach (var g in on.SelectMany(x => x.all.Select(p => (x.m, p.kind, p.spot))).GroupBy(x => (x.kind, x.spot.Id))) {
            var by = g.GroupBy(x => x.m).ToList();
            if (by.Count < 2)
                continue;
            for (int a = 0; a < by.Count; a++)
                for (int b = a + 1; b < by.Count; b++) {
                    var hit = by[a].SelectMany(x => by[b].Select(y => (x: x.spot, y: y.spot)))
                        .FirstOrDefault(p => g.Key.kind == "key" || Meets(p.x, p.y, g.Key.kind));
                    if (hit.x == null)
                        continue;
                    var what = g.Key.kind == "mesh" ? s.Names.TryGetValue(g.Key.Id, out var n) ? n + " (" + g.Key.Id + ")" : g.Key.Id : g.Key.Id;
                    bool both = hit.x.Sets.Any(k => k.StartsWith("draw")) && hit.y.Sets.Any(k => k.StartsWith("draw"));
                    void Add(Mod mine, Mod other, Spot p, Spot q) {
                        if (!r.TryGetValue(mine.Dir, out var l))
                            r[mine.Dir] = l = new();
                        l.Add(new Clash(other, g.Key.kind, what, p, q, both));
                    }
                    Add(by[a].Key, by[b].Key, hit.x, hit.y);
                    Add(by[b].Key, by[a].Key, hit.y, hit.x);
                }
        }
        return r;
    }

    // one that changes the colour picture and one that changes the bumps of the same mesh get along
    static bool Meets(Spot a, Spot b, string kind) {
        if (a.Range != "" && b.Range != "" && a.Range != b.Range)
            return false;
        if (a.Sets.Count == 0 || b.Sets.Count == 0)
            return false;
        if (kind == "shader")
            return a.Sets.Overlaps(b.Sets.Where(k => k != "handling"));   // both only hiding it is fine
        static bool Whole(Spot x) => x.Sets.Any(k => k is "handling" or "run" || k.StartsWith("draw"));
        return Whole(a) || Whole(b) || a.Sets.Overlaps(b.Sets);
    }

    // the mark: two crossed swords, gold blades with cinnabar guards and grips
    public static void Draw(Graphics g, float cx, float cy, float r) {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = r / 14f;
        var red = Color.FromArgb(206, 66, 48);
        foreach (int side in new[] { 1, -1 }) {
            PointF P(float x, float y) => new(cx + side * x * s, cy + y * s);
            using (var gold = new SolidBrush(Ui.Hot))
                g.FillPolygon(gold, new[] { P(-12.5f, -13.5f), P(-9.2f, -12f), P(7.6f, 5.4f), P(5.4f, 7.6f), P(-11.4f, -10f) });
            using (var line = new Pen(Color.FromArgb(150, Ui.Ink), .8f * s))
                g.DrawLine(line, P(-10f, -11f), P(6f, 6f));
            using (var guard = new Pen(red, 2.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                g.DrawLine(guard, P(2.8f, 9.8f), P(9.8f, 2.8f));
                g.DrawLine(guard, P(7.6f, 7.6f), P(11.4f, 11.8f));
            }
            using (var end = new SolidBrush(Ui.Hot)) {
                var c = P(12.6f, 13f);
                g.FillEllipse(end, c.X - 1.7f * s, c.Y - 1.7f * s, 3.4f * s, 3.4f * s);
            }
        }
    }

    public static void PaintMark(DataGridViewCellPaintingEventArgs e, float k) {
        var g = e.Graphics;
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = e.CellBounds.X + e.CellBounds.Width / 2f, cy = e.CellBounds.Y + e.CellBounds.Height / 2f;
        Draw(g, cx, cy, 10 * k);
        g.SmoothingMode = was;
        e.Handled = true;
    }
}

// What a mark means: which mods, which files and lines, who wins, and the ways out
public class ConflictWindow : Form {
    public Func<Task> Chosen;   // what the person picked; it runs after the window closes

    public ConflictWindow(Mod m, List<Clash> list, List<Mod> order, Action<Mod, Spot> open, Func<Mod, Mod, Task> win, Func<Mod, Task> off) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Conflicts of " + m.Name;
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MaximizeBox = MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        int U(int x) => LogicalToDeviceUnits(x);
        var rows = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            Padding = new(U(18), U(12), U(18), U(12))
        };
        int wide = U(620), room = wide - U(40);
        Label Line(string t, bool dim, float size = 10f, bool bold = false, int left = 0) {
            var l = Ui.Txt(t, dim, size, bold);
            l.MaximumSize = new(room - left, 0);
            l.Margin = new(left, 0, 0, U(3));
            rows.Controls.Add(l);
            return l;
        }
        LinkLabel At(Mod who, Spot p) {
            var l = new LinkLabel {
                AutoSize = true, MaximumSize = new(room - U(14), 0), UseMnemonic = false, LinkColor = Ui.Hot, ActiveLinkColor = Ui.Fg,
                LinkBehavior = LinkBehavior.HoverUnderline, Margin = new(U(14), 0, 0, U(3))
            };
            var file = Path.GetRelativePath(who.Dir, p.File) + ", line " + p.Line;
            var head = who.Name + ":  ";
            l.Text = head + file
                + (p.Uses.Count == 0 ? "" : "   uses " + string.Join(", ", p.Uses.Take(4)) + (p.Uses.Count > 4 ? " and " + (p.Uses.Count - 4) + " more" : ""));
            l.LinkArea = new(head.Length, file.Length);
            l.LinkClicked += (_, _) => open(who, p);
            rows.Controls.Add(l);
            return l;
        }
        int Place(Mod x) => order.FindIndex(q => q.Dir.Equals(x.Dir, StringComparison.OrdinalIgnoreCase));
        rows.Controls.Add(new ClashHead(m.Name) { Size = new(wide, U(62)), Margin = new(0, 0, 0, U(8)) });
        var page = rows;
        foreach (var g in list.GroupBy(c => c.Other.Dir)) {
            var o = g.First().Other;
            bool mine = Place(m) > Place(o);
            var things = g.Where(c => c.Kind == "mesh").ToList();
            rows = new InkCard {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new(wide, 0), Padding = new(U(20), U(14), U(20), U(10)), Margin = new(0, 0, 0, U(12))
            };
            page.Controls.Add(rows);
            var h = Line("Clashes with " + o.Name, false, 14f);
            h.Font = new Font(Ui.Serif, 15f);
            h.ForeColor = Ui.Hot;
            h.Margin = new(0, 0, 0, U(8));
            foreach (var c in g.Take(8)) {
                Line(c.Kind switch {
                    "mesh" => "Same mesh: " + c.What,
                    "shader" => "Same shader: " + c.What,
                    _ => "Same key: " + c.What
                }, false);
                At(m, c.Mine);
                var last = At(o, c.Theirs);
                last.Margin = new(U(14), 0, 0, U(9));
            }
            if (g.Count() > 8)
                Line("and " + (g.Count() - 8) + " more places", true);
            if (things.Any(c => c.Both))
                Line("Two models in one place. Keep one on.", false).ForeColor = Ui.Bad;
            else if (things.Count > 0)
                Line((mine ? m.Name : o.Name) + " wins", false).ForeColor = Ui.Good;
            var loser = mine ? o : m;
            var bar = Ui.Bar();
            bar.Dock = DockStyle.None;
            if (things.Count > 0 && !things.Any(c => c.Both))
                bar.Controls.Add(Ui.Btn("Let " + Short(loser.Name) + " win", (_, _) => { Chosen = () => win(loser, mine ? m : o); Close(); }, true));
            foreach (var x in new[] { m, o })
                bar.Controls.Add(Ui.Btn("Turn off " + Short(x.Name), (_, _) => { Chosen = () => off(x); Close(); }));
            bar.MaximumSize = new(room, 0);
            bar.BackColor = Color.Transparent;
            rows.Controls.Add(bar);
        }
        rows = page;
        Controls.Add(rows);
        ClientSize = new(wide + U(54), U(300));
        rows.PerformLayout();
        int tall = rows.Controls.Cast<Control>().Sum(c => c.Height + c.Margin.Vertical) + U(34);
        ClientSize = new(wide + U(54), Math.Min(Math.Max(tall, U(200)), Screen.PrimaryScreen.WorkingArea.Height - 100));
    }

    static string Short(string n) => n.Length > 22 ? IniText.Cut(n, 21) + "…" : n;
}

public class ClashHead : Control {
    public ClashHead(string name) {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Text = name;
        BackColor = Ui.Bg;
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        Conflicts.Draw(g, 23 * k, 24 * k, 20 * k);
        using var font = new Font(Ui.Serif, 19f);
        TextRenderer.DrawText(g, Text, font, new Rectangle((int)(56 * k), 0, Width - (int)(56 * k), (int)(48 * k)), Ui.Fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var rule = new RectangleF(0, Height - 8 * k, Width, k);
        using var fade = new LinearGradientBrush(rule, Ui.Hot, Color.FromArgb(0, Ui.Hot), LinearGradientMode.Horizontal);
        g.FillRectangle(fade, rule);
    }
}

public class InkCard : FlowLayoutPanel {
    public InkCard() {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Ui.Card;
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.Clear(Ui.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(k, k, Width - 2 * k - 1, Height - 2 * k - 1);
        if (r.Width < 30 || r.Height < 30)
            return;
        using (var path = PlayButton.Frame(r, 10 * k))
        using (var fill = new SolidBrush(Ui.Card))
        using (var edge = new Pen(Color.FromArgb(200, Ui.Hot), 1.3f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        using (var path = PlayButton.Frame(RectangleF.Inflate(r, -4 * k, -4 * k), 8 * k))
        using (var thin = new Pen(Color.FromArgb(60, Ui.Hot), k))
            g.DrawPath(thin, path);
    }
}
