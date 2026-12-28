using System.Drawing.Drawing2D;
namespace WwmTool;

// The little gold ink pictures on the cards, all drawn here on a 40 by 40 square around the middle.
public static class InkArt {
    public static void Draw(Graphics g, string what, float x, float y, float size) {
        var was = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(x, y);
        g.ScaleTransform(size / 40f, size / 40f);
        using var pen = new Pen(Ui.Hot, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var thin = new Pen(Ui.Hot, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var ink = new SolidBrush(Ui.Hot);
        void Line(Pen p, params float[] v) {
            var at = new PointF[v.Length / 2];
            for (int i = 0; i < at.Length; i++)
                at[i] = new(v[2 * i], v[2 * i + 1]);
            g.DrawLines(p, at);
        }
        void Curve(Pen p, params float[] v) {
            var at = new PointF[v.Length / 2];
            for (int i = 0; i < at.Length; i++)
                at[i] = new(v[2 * i], v[2 * i + 1]);
            g.DrawCurve(p, at);
        }
        void Brush(float dx, float dy, float s = 1) {   // a writing brush, its tip at dx, dy
            PointF P(float a, float b) => new(dx + a * s, dy + b * s);
            using (var handle = new Pen(Ui.Hot, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(handle, P(29, -33), P(13, -15));
            g.FillClosedCurve(ink, new[] { P(14, -17), P(7, -11), P(0, 0), P(10, -6), P(17, -13) });
        }
        switch (what) {
            case "add":     // something dropping into a box
                Line(pen, -16, 2, -16, 16, 16, 16, 16, 2);
                g.DrawLine(pen, 0, -17, 0, 6);
                Line(pen, -7, -1, 0, 6, 7, -1);
                break;
            case "check":   // a looking glass
                g.DrawEllipse(pen, -15, -15, 23, 23);
                Line(pen, 5, 5, 16, 16);
                g.DrawArc(thin, -10.5f, -10.5f, 14, 14, 185, 75);
                break;
            case "new":     // a brush making its first stroke
                Brush(-12, 12);
                Curve(pen, -17, 16, -7, 19, 5, 13, 17, 15);
                break;
            case "log":     // a scroll of writing
                g.DrawRectangle(pen, -10, -13, 20, 26);
                g.DrawEllipse(pen, -15, -18, 30, 6);
                g.DrawEllipse(pen, -15, 12, 30, 6);
                foreach (var d in new[] { -6f, 0, 6 })
                    g.DrawLine(thin, -5, d, 5, d);
                break;
            case "todds":   // a painting wrapped up, ready for the game
                Line(pen, -15, -6, 0, -13, 15, -6, 15, 10, 0, 17, -15, 10, -15, -6, 0, 1, 15, -6);
                g.DrawLine(pen, 0, 1, 0, 17);
                Line(thin, -7.5f, -9.5f, 7.5f, -2.5f, 7.5f, 3);
                break;
            case "topng":   // a fan to paint on
                g.DrawArc(pen, -19, -14, 38, 38, 205, 130);
                g.DrawArc(thin, -9, -4, 18, 18, 205, 130);
                Line(pen, -17.2f, -3, 0, 14, 17.2f, -3);
                foreach (var (a, b) in new[] { (-9f, -11.5f), (0f, -14f), (9f, -11.5f) })
                    g.DrawLine(thin, 0, 14, a, b);
                break;
            case "play":    // a gong on its stand, struck when it starts
                Line(pen, -17, 17, -17, -15, 17, -15, 17, 17);
                g.DrawEllipse(pen, -10, -8, 20, 20);
                g.FillEllipse(ink, -3, -1, 6, 6);
                g.DrawLine(thin, -5, -15, -5, -7);
                g.DrawLine(thin, 5, -15, 5, -7);
                break;
            case "mods":    // a stitched book
                g.DrawRectangle(pen, -13, -17, 26, 34);
                g.DrawLine(thin, -7, -17, -7, 17);
                foreach (var d in new[] { -11f, -3, 5, 12 })
                    g.DrawLine(thin, -13, d, -7, d);
                g.DrawRectangle(thin, 0, -12, 8, 17);
                break;
            case "pictures":   // a hanging scroll with mountains
                g.DrawLine(pen, -15, -15, 15, -15);
                g.DrawLine(pen, -15, 15, 15, 15);
                g.DrawRectangle(thin, -11, -15, 22, 30);
                Line(thin, -11, 9, -3, -2, 2, 5, 6, 0, 11, 7);
                g.DrawEllipse(thin, 2, -10, 5, 5);
                break;
            case "library":    // rolled scrolls stacked on a shelf
                foreach (var (a, b) in new[] { (-16f, 2f), (-5.5f, 2f), (5f, 2f), (-10.75f, -8.5f), (-.25f, -8.5f) }) {
                    g.DrawEllipse(pen, a, b, 10.5f, 10.5f);
                    g.FillEllipse(ink, a + 3.75f, b + 3.75f, 3, 3);
                }
                g.DrawLine(pen, -18, 16, 18, 16);
                break;
            case "backups":    // a brushed circle that comes back round
                g.DrawArc(pen, -15, -15, 30, 30, 250, 305);
                Line(pen, -12, -17, -5, -14.5f, -9, -7.5f);
                Line(thin, 0, -7, 0, 0, 6, 4);
                break;
            case "removed":    // a woven basket
                g.DrawEllipse(pen, -15, -14, 30, 8);
                Line(pen, -14, -8, -10, 16, 10, 16, 14, -8);
                Curve(thin, -12.5f, 1, 0, 5, 12.5f, 1);
                Curve(thin, -11, 9, 0, 12, 11, 9);
                break;
            case "game":       // a gate with a sweeping roof
                Curve(pen, -19, -12, -9, -9, 0, -13, 9, -9, 19, -12);
                g.DrawLine(pen, -13, -3, 13, -3);
                g.DrawLine(pen, -10, -9, -10, 16);
                g.DrawLine(pen, 10, -9, 10, 16);
                g.DrawLine(thin, 0, -12, 0, -3);
                break;
            case "paint":      // an inkstone and brush
                g.DrawEllipse(pen, -17, 3, 34, 14);
                g.FillEllipse(ink, -8, 7, 14, 5);
                Brush(-3, 8, .68f);
                break;
            case "blender":    // a block to shape
                Line(pen, 0, -17, 15, -8.5f, 15, 8.5f, 0, 17, -15, 8.5f, -15, -8.5f, 0, -17);
                Line(pen, -15, -8.5f, 0, 0, 15, -8.5f);
                g.DrawLine(pen, 0, 0, 0, 17);
                break;
        }
        g.Restore(was);
    }
}
