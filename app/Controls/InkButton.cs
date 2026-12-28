using System.Drawing.Drawing2D;
namespace WwmTool;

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
        TextRenderer.DrawText(g, Text, font, ClientRectangle, Enabled ? Ui.Fg : Color.FromArgb(110, 106, 98),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}
