using System.Drawing.Drawing2D;
namespace WwmTool;

public static class ClashMark {
    // the mark: two crossed swords, gold blades with cinnabar guards and grips
    public static void Draw(Graphics g, float cx, float cy, float r) {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = r / 14f;
        var red = Color.FromArgb(206, 66, 48);
        foreach (int side in new[] { 1, -1 }) {
            PointF P(float x, float y) => new(cx + side * x * s, cy + y * s);
            using (var gold = new SolidBrush(Ui.Hot))
                g.FillPolygon(gold, new[] { P(-12.5f, -13.5f), P(-9.2f, -12f), P(7.6f, 5.4f), P(5.4f, 7.6f), P(-11.4f, -10f) });
            using (var line = new Pen(Color.FromArgb(150, Ui.Ink), .8f * s))
                g.DrawLine(line, P(-10f, -11f), P(6f, 6f));
            using (var guard = new Pen(red, 2.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                g.DrawLine(guard, P(2.8f, 9.8f), P(9.8f, 2.8f));
                g.DrawLine(guard, P(7.6f, 7.6f), P(11.4f, 11.8f));
            }
            using (var end = new SolidBrush(Ui.Hot)) {
                var c = P(12.6f, 13f);
                g.FillEllipse(end, c.X - 1.7f * s, c.Y - 1.7f * s, 3.4f * s, 3.4f * s);
            }
        }
    }

    public static void PaintMark(DataGridViewCellPaintingEventArgs e, float k) {
        var g = e.Graphics;
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = e.CellBounds.X + e.CellBounds.Width / 2f, cy = e.CellBounds.Y + e.CellBounds.Height / 2f;
        Draw(g, cx, cy, 10 * k);
        g.SmoothingMode = was;
        e.Handled = true;
    }
}
