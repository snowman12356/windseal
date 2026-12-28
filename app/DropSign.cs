using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
namespace WwmTool;

// Covers the page while something is dragged over the window, and says what will happen when it's let go.
public class DropSign : Control {
    string head = "", more = "";
    bool good;

    public DropSign() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Visible = false;
        BackColor = Ui.Bg;
    }

    public string Words => head;

    public void Say(string h, string m, bool ok) {
        head = h;
        more = m;
        good = ok;
        Visible = true;
        BringToFront();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var c = good ? Ui.Hot : Ui.Bad;
        var r = new RectangleF(24 * k, 24 * k, Width - 48 * k, Height - 48 * k);
        if (r.Width < 10 || r.Height < 10)
            return;
        using (var path = Shapes2D.Round(r, 10 * k))
        using (var fill = new SolidBrush(Ui.Card))
        using (var pen = new Pen(c, 2.5f * k) { DashStyle = DashStyle.Dash }) {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        float x = Width / 2f, y = Height / 2f - 78 * k;
        using (var pen = new Pen(c, 4 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) {
            if (good) {
                g.DrawLine(pen, x, y, x, y + 40 * k);
                g.DrawLines(pen, new[] { new PointF(x - 15 * k, y + 26 * k), new PointF(x, y + 41 * k), new PointF(x + 15 * k, y + 26 * k) });
                g.DrawLine(pen, x - 28 * k, y + 56 * k, x + 28 * k, y + 56 * k);
            } else {
                g.DrawLine(pen, x - 18 * k, y + 8 * k, x + 18 * k, y + 44 * k);
                g.DrawLine(pen, x + 18 * k, y + 8 * k, x - 18 * k, y + 44 * k);
            }
        }
        var f = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        int w = (int)r.Width - (int)(40 * k), at = (int)(r.X + 20 * k);
        using var big = new Font(Ui.Serif, 22f);
        using var small = new Font("Segoe UI", 10.5f);
        TextRenderer.DrawText(g, head, big, new Rectangle(at, (int)(y + 74 * k), w, (int)(44 * k)), Ui.Fg, f);
        TextRenderer.DrawText(g, more, small, new Rectangle(at, (int)(y + 122 * k), w, (int)(80 * k)), Ui.Dim, f);
    }
}

public partial class MainForm {
    readonly DropSign sign = new() { Dock = DockStyle.None };
    static bool IsMod(string f) => Directory.Exists(f) || Regex.IsMatch(f, @"\.(zip|rar|7z)$", RegexOptions.IgnoreCase);
    static bool IsPicture(string f) => Regex.IsMatch(f, @"\.(png|jpe?g|bmp)$", RegexOptions.IgnoreCase);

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
            sign.Say(mods.Count == 1 ? "Drop your mod here"
                : "Drop your " + mods.Count + " mods here",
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

// The place to drop mods that's always there on My mods; clicking it picks a file instead.
public class DropArea : Control {
    bool over;

    public DropArea(Action click) {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
        Text = "Drop mods here";
        Click += (_, _) => click();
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
        if (e.KeyCode is Keys.Enter or Keys.Space)
            OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        bool lit = over || Focused;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(2 * k, 12 * k, Width - 4 * k, Height - 16 * k);
        if (r.Width < 10 || r.Height < 10)
            return;
        using (var path = Shapes2D.Round(r, 8 * k))
        using (var fill = new SolidBrush(lit ? Color.FromArgb(52, 44, 32) : Ui.Card))
        using (var pen = new Pen(lit ? Ui.Hot : Color.FromArgb(150, Ui.Hot), 2 * k) { DashStyle = DashStyle.Dash }) {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        using var big = new Font(Ui.Serif, 15f);
        using var small = new Font("Segoe UI", 9.5f);
        const string more = ".zip, .rar, .7z or a folder";
        var no = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        var a = TextRenderer.MeasureText(g, Text, big, Size.Empty, no);
        var b = TextRenderer.MeasureText(g, more, small, Size.Empty, no);
        float icon = 30 * k, gap = 16 * k, x = r.X + (r.Width - icon - gap - Math.Max(a.Width, b.Width)) / 2, mid = r.Y + r.Height / 2, c = x + icon / 2;
        using (var pen = new Pen(Ui.Hot, 2.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) {
            g.DrawLine(pen, c, mid - 15 * k, c, mid + 6 * k);
            g.DrawLines(pen, new[] { new PointF(c - 8 * k, mid - 2 * k), new PointF(c, mid + 6 * k), new PointF(c + 8 * k, mid - 2 * k) });
            g.DrawLine(pen, x, mid + 14 * k, x + icon, mid + 14 * k);
        }
        int tx = (int)(x + icon + gap), ty = (int)(mid - (a.Height + b.Height) / 2f);
        TextRenderer.DrawText(g, Text, big, new Point(tx, ty), Ui.Fg, no);
        TextRenderer.DrawText(g, more, small, new Point(tx, ty + a.Height), Ui.Dim, no);
    }
}
