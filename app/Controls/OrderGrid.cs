using System.Drawing.Drawing2D;
namespace WwmTool;

// A list whose lines can be dragged up and down, once something listens to Moved.
public class OrderGrid : DataGridView {
    public event Action<int, int> Moved;
    public event Action<int> Nudged;
    public Func<int, bool> CanDrag = _ => true;
    public Func<int, string> Held = _ => "";
    int from = -1, line = -1;
    bool dragging;

    Point start, mouse;

    readonly System.Windows.Forms.Timer edge = new() { Interval = 90 };
    public bool Dragging => dragging;

    public OrderGrid() {
        edge.Tick += (_, _) => {
            if (!dragging || RowCount == 0)
                return;
            var p = PointToClient(Cursor.Position);
            int f = FirstDisplayedScrollingRowIndex;
            if (p.Y < ColumnHeadersHeight + 14 && f > 0)
                FirstDisplayedScrollingRowIndex = f - 1;
            else if (p.Y > Height - 14 && f + DisplayedRowCount(false) < RowCount)
                FirstDisplayedScrollingRowIndex = f + 1;
            else
                return;
            mouse = p;
            Aim(p.Y);
            Invalidate();
        };
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        from = -1;
        if (Moved == null || e.Button != MouseButtons.Left || e.Clicks > 1)
            return;
        var h = HitTest(e.X, e.Y);
        if (h.RowIndex >= 0 && h.ColumnIndex >= 0 && CanDrag(h.ColumnIndex)) {
            from = h.RowIndex;
            start = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        if (from >= 0 && e.Button == MouseButtons.Left) {
            if (!dragging && Math.Abs(e.Y - start.Y) >= SystemInformation.DragSize.Height) {
                dragging = true;
                Cursor = Cursors.SizeNS;
                edge.Start();
            }
            if (dragging) {
                mouse = e.Location;
                Aim(e.Y);
                Invalidate();
            }
            return;
        }
        base.OnMouseMove(e);
    }

    // where the mod would land: the gap nearest to the mouse
    void Aim(int y) {
        int to = RowCount;
        for (int i = Math.Max(0, FirstDisplayedScrollingRowIndex); i < RowCount; i++) {
            var r = GetRowDisplayRectangle(i, false);
            if (r.Height == 0) {
                to = i;
                break;
            }
            if (y < r.Y + r.Height / 2) {
                to = i;
                break;
            }
        }
        if (to != line) {
            line = to;
            Invalidate();
        }
    }

    void Stop() {
        dragging = false;
        from = line = -1;
        edge.Stop();
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        bool was = dragging;
        int a = from, b = line;
        Stop();
        base.OnMouseUp(e);
        if (was && b >= 0) {
            int to = b > a ? b - 1 : b;
            if (to != a)
                Moved?.Invoke(a, to);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if (dragging && !Capture)
            Stop();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k) {
        if (dragging && k == Keys.Escape) {
            Stop();
            return true;
        }
        if (Moved != null && CurrentRow != null && k is (Keys.Alt | Keys.Up) or (Keys.Alt | Keys.Down)) {
            Nudged?.Invoke(k == (Keys.Alt | Keys.Up) ? -1 : 1);
            return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (!dragging || line < 0)
            return;
        float k = DeviceDpi / 96f;
        int y = line < RowCount && GetRowDisplayRectangle(line, false) is { Height: > 0 } r ? r.Top
            : GetRowDisplayRectangle(Math.Min(line, RowCount) - 1, false).Bottom;
        y = Math.Clamp(y, ColumnHeadersHeight, Height - 2);
        if (from < RowCount) {
            var q = GetRowDisplayRectangle(from, true);
            using var veil = new SolidBrush(Color.FromArgb(150, Ui.Bg));
            e.Graphics.FillRectangle(veil, q);
        }
        using var pen = new Pen(Ui.Hot, 3 * k);
        e.Graphics.DrawLine(pen, 6 * k, y, Width - 6 * k, y);
        using var dot = new SolidBrush(Ui.Hot);
        e.Graphics.FillPolygon(dot, new[] { new PointF(0, y - 6 * k), new PointF(9 * k, y), new PointF(0, y + 6 * k) });
        Bar(e.Graphics, k);
    }

    // the mod in hand: a bar that hangs on the mouse, with the number it would get if dropped here
    void Bar(Graphics g, float k) {
        if (from >= RowCount)
            return;
        int place = (line > from ? line - 1 : line) + 1;
        using var font = new Font("Segoe UI Semibold", 11f);
        using var digits = new Font("Segoe UI Semibold", 12.5f);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        var name = Held(from);
        int h = (int)(42 * k), left = (int)(58 * k),
            w = Math.Min(Math.Clamp(TextRenderer.MeasureText(g, name, font, Size.Empty, flags).Width + left + (int)(30 * k), (int)(260 * k), (int)(520 * k)),
                Width - 4);
        int x = Math.Clamp(mouse.X - (int)(26 * k), 2, Math.Max(2, Width - w - 2)), y = Math.Clamp(mouse.Y - h / 2, 2, Math.Max(2, Height - h - 2));
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(x, y, w, h);
        for (int i = 3; i > 0; i--)
            using (var path = PlayButton.Frame(RectangleF.Inflate(new(r.X + 2 * k, r.Y + 4 * k, r.Width, r.Height), i * 1.5f * k, i * 1.5f * k), 9 * k))
            using (var shade = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
                g.FillPath(shade, path);
        using (var path = PlayButton.Frame(r, 9 * k))
        using (var fill = new LinearGradientBrush(r, Color.FromArgb(150, 44, 34), Color.FromArgb(92, 26, 22), 90f))
        using (var edge = new Pen(Ui.Hot, 1.6f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        using (var dots = new SolidBrush(Color.FromArgb(170, Ui.Hot)))
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 3; b++)
                    g.FillEllipse(dots, x + (12 + 5 * a) * k, y + h / 2f + (6 * b - 7.2f) * k, 2.4f * k, 2.4f * k);
        TextRenderer.DrawText(g, place.ToString(), digits, new Rectangle(x + (int)(26 * k), y, left - (int)(26 * k), h), Ui.Hot, flags);
        TextRenderer.DrawText(g, name, font, new Rectangle(x + left, y, w - left - (int)(14 * k), h), Color.FromArgb(255, 240, 212), flags);
        g.SmoothingMode = was;
    }

    protected override void Dispose(bool d) {
        if (d)
            edge.Dispose();
        base.Dispose(d);
    }
}
