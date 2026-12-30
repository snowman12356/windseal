using System.Drawing.Drawing2D;
namespace WwmTool;

// the next thing to press is shaped like the Play button; the others are plain
public class InkButton : AntdUI.Button {
    bool over;

    // in the overlay a button is a line of a list, or a tab over it
    public enum Shape { Frame, Row, Tab }
    Shape shape;
    bool picked;
    public Shape As {
        get => shape;
        set { shape = value; Invalidate(); }
    }
    public bool Picked {
        get => picked;
        set { picked = value; Invalidate(); }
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
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        Invalidate();
    }

    void PaintFlat(Graphics g) {
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Ui.Bg);
        bool lit = Enabled && (over || Focused), main = Enabled && Type == AntdUI.TTypeMini.Primary;
        var dim = Color.FromArgb(110, 106, 98);
        if (shape == Shape.Tab) {
            using var head = new Font("Segoe UI Semibold", 11f);
            TextRenderer.DrawText(g, Text, head, ClientRectangle, picked ? Ui.Hot : lit ? Ui.Fg : Ui.Dim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (picked) {
                using var under = new SolidBrush(Ui.Hot);
                g.FillRectangle(under, 8 * k, Height - 3 * k, Width - 16 * k, 2 * k);
            }
            return;
        }
        var r = new RectangleF(0, k, Width - k, Height - 2 * k);
        if (main || lit) {
            using var path = new GraphicsPath();
            float d = 12 * k;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            using var fill = new SolidBrush(main ? Color.FromArgb(lit ? 160 : 110, Ui.Cinnabar) : Color.FromArgb(18, 255, 255, 255));
            g.FillPath(fill, path);
        }
        if (main) {
            using var mark = new SolidBrush(Color.FromArgb(214, 80, 62));
            g.FillRectangle(mark, 0, r.Y + 8 * k, 3 * k, r.Height - 16 * k);
        }
        using var font = new Font("Segoe UI", 10.5f);
        var color = Enabled ? Ui.Fg : dim;
        TextRenderer.DrawText(g, Text, font, new Rectangle((int)(14 * k), 0, Width - (int)(40 * k), Height), color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "›", font, new Rectangle(Width - (int)(26 * k), 0, (int)(18 * k), Height), Ui.Dim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }

    protected override void OnPaint(PaintEventArgs e) {
        if (shape != Shape.Frame) {
            PaintFlat(e.Graphics);
            return;
        }
        if (Type != AntdUI.TTypeMini.Primary || !Enabled) {
            base.OnPaint(e);
            return;
        }
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool main = Type == AntdUI.TTypeMini.Primary, lit = Enabled && (over || Focused);
        var r = new RectangleF(1.5f * k, 1.5f * k, Width - 3 * k, Height - 3 * k);
        if (r.Width < 16 * k || r.Height < 16 * k)
            return;
        using (var path = PlayButton.Frame(r, 7 * k))
        using (var fill = new LinearGradientBrush(r, !Enabled ? Ui.Card : main ? (lit ? Color.FromArgb(196, 62, 46) : Ui.Cinnabar) : lit
            ? Color.FromArgb(52, 44, 32) : Ui.Card, !Enabled ? Ui.Card : main ? Color.FromArgb(96, 24, 20) : Ui.Card, LinearGradientMode.Vertical))
        using (var edge = new Pen(Color.FromArgb(!Enabled ? 50 : main || lit ? 255 : 115, Ui.Hot), 1.3f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        using var font = new Font(Ui.Serif, 11.5f);
        TextRenderer.DrawText(g, Text, font, ClientRectangle, Enabled ? Ui.Fg : Color.FromArgb(110, 106, 98),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}
