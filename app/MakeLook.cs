using System.Drawing.Drawing2D;
namespace WwmTool;

// The three steps of Make a mod as one slim line: 1 Pick it, 2 Change it, 3 Make it. The one you're on is gold and underlined
public class StepBar : Control {
    static readonly string[] Steps = { "Pick it", "Change it", "Make it" };
    int current, over = -1;
    public event Action<int> Picked;

    public int Current {
        get => current; set {
            if (current == value)
                return;
            current = value;
            Invalidate();
        }
    }

    public StepBar() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        TabStop = true;
        AccessibleName = "Steps";
    }

    float K => DeviceDpi / 96f;
    RectangleF Place(int i) => new(i * 170 * K, 0, 130 * K, Height - 8 * K);

    int At(Point p) {
        for (int i = 0; i < 3; i++)
            if (Place(i).Contains(p))
                return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        int i = At(e.Location);
        if (i == over)
            return;
        over = i;
        Cursor = i < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        over = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        int i = At(e.Location);
        if (e.Button == MouseButtons.Left && i >= 0)
            Picked?.Invoke(i);
    }

    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        int i = current + (e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0);
        if (i != current && i is >= 0 and < 3)
            Picked?.Invoke(i);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = K;
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        using var font = new Font(Ui.Serif, 12.5f);
        for (int i = 0; i < 3; i++) {
            var r = Place(i);
            bool on = i == current;
            TextRenderer.DrawText(g, (i + 1) + "   " + Steps[i], font, Rectangle.Round(r), on ? Ui.Hot : i == over ? Ui.Fg : Ui.Dim, flags);
            using var line = new SolidBrush(on ? Ui.Hot : Ui.Line);
            float h = on ? 2 * k : k;
            g.FillRectangle(line, r.X, Height - 6 * k - h, r.Width, h);
        }
    }
}

// the next thing to press is shaped like the Play button; the others are plain
public class InkButton : AntdUI.Button {
    bool over;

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

    protected override void OnPaint(PaintEventArgs e) {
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
        TextRenderer.DrawText(g, Text, font, ClientRectangle, Enabled ? Ui.Fg
            : Color.FromArgb(110, 106, 98),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}
