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
