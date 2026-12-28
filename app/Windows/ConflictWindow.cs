using System.Drawing.Drawing2D;
namespace WwmTool;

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
        ClashMark.Draw(g, 23 * k, 24 * k, 20 * k);
        using var font = new Font(Ui.Serif, 19f);
        TextRenderer.DrawText(g, Text, font, new Rectangle((int)(56 * k), 0, Width - (int)(56 * k), (int)(48 * k)), Ui.Fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        var rule = new RectangleF(0, Height - 8 * k, Width, k);
        using var fade = new LinearGradientBrush(rule, Ui.Hot, Color.FromArgb(0, Ui.Hot), LinearGradientMode.Horizontal);
        g.FillRectangle(fade, rule);
    }
}
