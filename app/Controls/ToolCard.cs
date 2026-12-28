using System.Drawing.Drawing2D;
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
