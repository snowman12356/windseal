using System.Drawing.Drawing2D;
namespace WwmTool;

// a key drawn like a keyboard key, with what it does under it
public class KeyRow : Control {
    readonly ModKey key;

    readonly Font cap = new("Segoe UI Semibold", 10.5f), title = new("Segoe UI Semibold", 10.5f), small = new("Segoe UI", 9.5f);

    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    const string Waiting = "Press a key…";
    bool waiting, over;
    Keys lone;
    public event Action<string> Picked;
    float K => DeviceDpi / 96f;
    string CapText => waiting ? Waiting : key.Press;

    int CapW =>
        Math.Min(Width,
            Math.Max((int)(34 * K),
                TextRenderer.MeasureText(CapText, cap, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + (int)(20 * K)));

    int CapH => (int)(28 * K);

    // the words go beside the key when there's room, and under it when there isn't
    bool Beside => Width - CapW - (int)(12 * K) > (int)(110 * K);

    Rectangle Words => Beside ? new(CapW + (int)(12 * K), 0, Width - CapW - (int)(12 * K), 9999) : new(0, CapH + (int)(5 * K), Width, 9999);

    public KeyRow(ModKey k, int w) {
        key = k;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        BackColor = Ui.Card;
        Width = w;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = k.Press + ": " + k.Title + ". " + k.How;
        var r = Words;
        Height = Math.Max(CapH + 2, r.Y + Tall(key.Title, title, r.Width) + Tall(key.How, small, r.Width) + (int)(4 * K));
    }

    bool OnCap(Point p) => new Rectangle(0, 0, CapW, CapH).Contains(p);

    public void Begin() {
        Focus();
        waiting = true;
        lone = Keys.None;
        Invalidate();
    }

    void End() {
        if (!waiting)
            return;
        waiting = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        bool o = OnCap(e.Location);
        if (o != over) {
            over = o;
            Cursor = o ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        over = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && OnCap(e.Location) && !waiting)
            Begin();
        else
            End();
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        End();
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) {
        base.OnGotFocus(e);
        Invalidate();
    }

    // while it waits, every key press comes here first, so shortcuts of the window don't get in the way
    protected override bool ProcessCmdKey(ref Message msg, Keys k) {
        if (!waiting) {
            if (k is Keys.Enter or Keys.Space) {
                Begin();
                return true;
            }
            return base.ProcessCmdKey(ref msg, k);
        }
        var code = k & Keys.KeyCode;
        if (code == Keys.Escape) {
            End();
            return true;
        }
        if (code is Keys.ControlKey or Keys.ShiftKey or Keys.Menu) {
            lone = code;
            return true;
        }
        if (k == (Keys.Alt | Keys.F4) || KeyNames.Raw(k, Loose) is not { } raw)
            return true;
        Take(raw);
        return true;
    }

    // Ctrl, Alt or Shift by itself counts when it's let go without another key
    protected override void OnKeyUp(KeyEventArgs e) {
        base.OnKeyUp(e);
        if (waiting && lone != Keys.None && e.KeyCode == lone) {
            e.Handled = true;
            Take(KeyNames.Raw(lone));
        }
    }

    bool Loose => !key.Raw.Contains(' ');

    void Take(string raw) {
        End();
        if (!raw.Equals(key.Raw, StringComparison.OrdinalIgnoreCase))
            Picked?.Invoke(raw);
    }

    static int Tall(string t, Font f, int w) => TextRenderer.MeasureText(t, f, new Size(w, 9999), Wrap).Height;

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var c = new RectangleF(1, 1, CapW - 2, CapH - 2);
        using (var path = Shapes2D.Round(c, 4 * K))
        using (var fill = new LinearGradientBrush(new RectangleF(0, 0, CapW, CapH), waiting ? Color.FromArgb(172, 54, 42) : over || Focused
            ? Color.FromArgb(92, 78, 50) : Color.FromArgb(62, 54, 40), waiting ? Color.FromArgb(112, 30, 24) : over || Focused ? Color.FromArgb(58, 50, 36)
            : Color.FromArgb(38, 34, 28), 90f))
        using (var edge = new Pen(Ui.Hot, (over || waiting || Focused ? 1.8f : 1.2f) * K)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        TextRenderer.DrawText(g, CapText, cap, new Rectangle(0, 0, CapW, CapH), Ui.Fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        var r = Words;
        int h = Tall(key.Title, title, r.Width);
        TextRenderer.DrawText(g, key.Title, title, new Rectangle(r.X, r.Y, r.Width, h), Ui.Fg, Wrap);
        TextRenderer.DrawText(g, waiting ? "Esc cancels" : key.How, small, new Rectangle(r.X, r.Y + h, r.Width, Height - r.Y - h), Ui.Dim, Wrap);
    }

    protected override void Dispose(bool d) {
        if (d) {
            cap.Dispose();
            title.Dispose();
            small.Dispose();
        }
        base.Dispose(d);
    }
}
