using System.Drawing.Drawing2D;
namespace WwmTool;

// The big Play button: cinnabar lacquer with a double gold frame, cut corners, a diamond at
// each end and a pair of auspicious clouds. All of it is drawn here; no game artwork is used.
public class PlayButton : Control {
    bool over, down;
    public bool Quiet;   // the smaller second button: ink, one thin gold frame, no ornament

    public PlayButton(string text, Action click) {
        Text = text;
        Cursor = Cursors.Hand;
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Click += (_, _) => click();
    }

    protected override void OnMouseEnter(EventArgs e) {
        over = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e) {
        over = down = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        down = true;
        Focus();
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        down = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnGotFocus(EventArgs e) {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e) {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e) {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.KeyCode is Keys.Enter or Keys.Space)
            OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    // a rectangle with its corners cut inwards
    internal static GraphicsPath Frame(RectangleF r, float c) {
        var p = new GraphicsPath();
        p.AddLines(new[] {
            new PointF(r.X + c, r.Y), new PointF(r.Right - c, r.Y), new PointF(r.Right - c, r.Y + c * .6f), new PointF(r.Right, r.Y + c),
            new PointF(r.Right, r.Bottom - c), new PointF(r.Right - c, r.Bottom - c * .6f), new PointF(r.Right - c, r.Bottom), new PointF(r.X + c, r.Bottom),
            new PointF(r.X + c, r.Bottom - c * .6f), new PointF(r.X, r.Bottom - c), new PointF(r.X, r.Y + c), new PointF(r.X + c, r.Y + c * .6f) });
        p.CloseFigure();
        return p;
    }

    // an auspicious cloud: curled heads over a trailing tail; side is -1 for the left, 1 for the right
    static void Cloud(Graphics g, Pen pen, float x, float y, float side, float k) {
        PointF P(float dx, float dy) => new(x + side * dx * k, y + dy * k);
        void C(PointF a, PointF b, PointF c, PointF d) => g.DrawBezier(pen, a, b, c, d);
        C(P(0, 6), P(16, 6), P(26, 8), P(34, 4));
        C(P(34, 4), P(46, 6), P(48, -8), P(38, -9));
        C(P(38, -9), P(30, -10), P(30, 0), P(37, -1));
        C(P(37, -9), P(36, -18), P(20, -18), P(20, -8));
        C(P(20, -8), P(20, -2), P(28, -2), P(27, -8));
        C(P(20, -8), P(12, -10), P(6, -4), P(10, 0));
        C(P(10, 0), P(14, 3), P(18, -2), P(14, -3));
    }

    // stays solid and readable over the picture, even while it can't be pressed
    void PaintQuiet(Graphics g, float k, bool lit) {
        var r = new RectangleF(k, k, Width - 2 * k, Height - 2 * k);
        using (var path = Frame(r, 9 * k))
        using (var fill = new SolidBrush(lit ? Color.FromArgb(52, 44, 32) : Ui.Card))
        using (var edge = new Pen(Color.FromArgb(Enabled ? 230 : 150, Ui.Hot), 1.3f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        using var font = new Font(Ui.Serif, 12.5f * Math.Clamp(Height / (46 * k), 1, 1.5f));
        using var ink = new SolidBrush(Enabled ? Ui.Fg : Color.FromArgb(196, 188, 170));
        using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Text, font, ink, new RectangleF(0, down ? k : 0, Width, Height), centre);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        bool lit = Enabled && (over || Focused);
        if (Quiet) {
            PaintQuiet(g, k, lit);
            return;
        }
        var gold = Enabled ? Ui.Hot : Color.FromArgb(120, Ui.Dim);
        var r = new RectangleF(1.5f * k, 1.5f * k, Width - 3 * k, Height - 3 * k);

        using (var path = Frame(r, 12 * k))
        using (var fill = new LinearGradientBrush(r, Enabled ? (lit ? Color.FromArgb(196, 62, 46) : Ui.Cinnabar) : Color.FromArgb(70, 46, 44), Enabled
            ? Color.FromArgb(96, 24, 20) : Color.FromArgb(40, 30, 30), down ? 270f : 90f))
        using (var edge = new Pen(gold, 1.8f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        using (var path = Frame(RectangleF.Inflate(r, -5 * k, -5 * k), 9 * k))
        using (var thin = new Pen(Color.FromArgb(lit ? 190 : 105, gold), k))
            g.DrawPath(thin, path);

        float mid = Height / 2f;
        using (var mark = new SolidBrush(gold))
            foreach (var x in new[] { 17 * k, Width - 17 * k })
                g.FillPolygon(mark, new[] { new PointF(x - 4 * k, mid), new PointF(x, mid - 6 * k), new PointF(x + 4 * k, mid), new PointF(x, mid + 6 * k) });

        using var font = new Font(Ui.Serif, 17f * Math.Clamp(Height / (82 * k), 1, 1.5f), FontStyle.Bold);
        var size = g.MeasureString(Text, font);
        using var ink = new SolidBrush(!Enabled ? Ui.Dim : lit ? Color.FromArgb(255, 236, 190) : Ui.Fg);
        float tx = (Width - size.Width) / 2, ty = (Height - size.Height) / 2 + (down ? k : 0);
        g.DrawString(Text, font, ink, tx, ty);

        using var wind = new Pen(Color.FromArgb(lit ? 245 : 190, gold), 1.3f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float room = tx - 30 * k;
        float scale = Math.Min(k, room / 50f);
        if (scale > .4f * k) {
            Cloud(g, wind, tx - 4 * k, mid + 3 * k, -1, scale);
            Cloud(g, wind, tx + size.Width + 4 * k, mid + 3 * k, 1, scale);
        }
    }
}
