using System.Drawing.Drawing2D;
namespace WwmTool;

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
