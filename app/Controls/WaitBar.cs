using System.Drawing.Drawing2D;
namespace WwmTool;

// What Windseal is busy with, or waiting for: a ring that keeps turning, so nobody takes it for frozen, what to do meanwhile, and how
// far it is. Gone when there's nothing to wait for
public class WaitBar : Control {
    readonly System.Windows.Forms.Timer turn = new() { Interval = 40 };
    readonly long start = Environment.TickCount64;
    int at, of;
    bool turning;
    public bool On { get; private set; }
    public int Below;   // room left free under it, at 96 dpi

    public WaitBar() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = false;
        Visible = false;
        Font = new Font("Segoe UI Semibold", 11.5f);
        turn.Tick += (_, _) => Invalidate();
    }

    // at, of: how many are done, of how many; without them only the ring turns. going: false = it waits for something the person has to do first
    public void Say(string text, int at = 0, int of = 0, bool going = true) {
        if (On && Text == text && this.at == at && this.of == of && turning == going)
            return;
        (this.at, this.of, turning, On) = (at, of, going, true);
        Text = AccessibleName = text;
        Tall();
        Visible = true;
        Clock();
        Invalidate();
    }

    public void Done() {
        On = false;
        Visible = false;
        Clock();
    }

    void Clock() => turn.Enabled = On && turning && Visible;

    protected override void OnVisibleChanged(EventArgs e) {
        base.OnVisibleChanged(e);
        Clock();
    }

    float K => DeviceDpi / 96f;
    int Wide => Math.Min(Width, (int)(760 * K));
    string Count => of > 0 ? at + " of " + of : "";
    int CountWide => of > 0 ? TextRenderer.MeasureText(Count, Font).Width + (int)(14 * K) : 0;
    int Room => Math.Max(40, Wide - (int)(60 * K) - CountWide);
    const TextFormatFlags Lines = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    // as high as its words need: in the overlay they take two lines or more
    void Tall() {
        if (Width < 60 || Text == "")
            return;
        int h = Math.Max((int)(50 * K), TextRenderer.MeasureText(Text, Font, new Size(Room, 9999), Lines).Height + (int)(24 * K)) + (int)(Below * K);
        if (Height != h)
            Height = h;
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        Tall();
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = K;
        var r = new RectangleF(.7f * k, .7f * k, Wide - 1.4f * k - 1, Height - (int)(Below * k) - 1.4f * k - 1);
        if (r.Width < 40 * k || r.Height < 20 * k)
            return;
        double t = (Environment.TickCount64 - start) / 1000.0;
        using (var back = new SolidBrush(Ui.Card))
            g.FillRectangle(back, r);
        // how far it is along the bottom; when that isn't known, a piece that runs across
        float line = 4 * k, y = r.Bottom - line;
        using (var rail = new SolidBrush(Ui.Line))
            g.FillRectangle(rail, r.X, y, r.Width, line);
        using (var gold = new SolidBrush(Ui.Hot))
            if (of > 0)
                g.FillRectangle(gold, r.X, y, r.Width * Math.Clamp((float)at / of, 0, 1), line);
            else if (turning) {
                float part = r.Width * .25f, x = (float)(t * .45 % 1) * (r.Width + part) - part;
                g.FillRectangle(gold, r.X + Math.Max(0, x), y, Math.Min(r.Width, x + part) - Math.Max(0, x), line);
            }
        using (var edge = new Pen(Ui.Hot, 1.4f * k))
            g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float mid = r.Y + (r.Height - line) / 2, d = 20 * k;
        var ring = new RectangleF(r.X + 16 * k, mid - d / 2, d, d);
        using (var dim = new Pen(Ui.Line, 3 * k))
            g.DrawEllipse(dim, ring);
        if (turning)
            using (var bright = new Pen(Ui.Hot, 3 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(bright, ring, (float)(t * 330 % 360), 100);
        int left = (int)(ring.Right + 14 * k), high = (int)(r.Height - line);
        var size = TextRenderer.MeasureText(Text, Font, new Size(Room, 9999), Lines);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(left, (int)r.Y + (high - size.Height) / 2, Room, size.Height), Ui.Fg, Lines);
        if (of > 0)
            TextRenderer.DrawText(g, Count, Font, new Rectangle((int)r.Right - CountWide, (int)r.Y, CountWide, high), Ui.Hot,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing) {
        if (disposing)
            turn.Dispose();
        base.Dispose(disposing);
    }
}
