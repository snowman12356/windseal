using System.Drawing.Drawing2D;
namespace WwmTool;

// One page's background in small: click it to pick another, and the cross in its corner takes your own one away
public sealed class PictureTile : Control {
    public event Action Cleared;
    Image picture;
    bool own, over, unused;

    public PictureTile(string name) {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable
            | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Text = name;
        AccessibleName = "Background: " + name;
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
    }

    // takes over the picture; null shows the plain colour
    public void Set(Image p, bool mine) {
        picture?.Dispose();
        picture = p;
        own = mine;
        AccessibleDescription = mine ? "Your own picture. Delete takes it away" : "Click to pick your own picture";
        Invalidate();
    }

    // a page that shows no picture has its tile dimmed
    public bool Unused { set { unused = value; Invalidate(); } }

    int Words => (int)(22 * DeviceDpi / 96f);
    Rectangle Cross {
        get {
            int n = (int)(22 * DeviceDpi / 96f);
            return new(Width - n - n / 6, n / 6, n, n);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !ClientRectangle.Contains(e.Location))
            return;
        if (own && Cross.Contains(e.Location))
            Cleared?.Invoke();
        else
            Picked?.Invoke();
    }

    public event Action Picked;

    protected override bool IsInputKey(Keys k) => k == Keys.Enter || base.IsInputKey(k);   // or it would press Save

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
            Picked?.Invoke();
        else if (e.KeyCode == Keys.Delete && own)
            Cleared?.Invoke();
    }

    protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        var box = new RectangleF(k, k, Width - 2 * k - 1, Height - Words - 2 * k);
        bool lit = over || Focused;
        using (var fill = new SolidBrush(Ui.Bg))
            g.FillRectangle(fill, box);
        if (picture != null) {
            // the middle of it, as the page shows it
            float s = Math.Max(box.Width / picture.Width, box.Height / picture.Height), w = box.Width / s, h = box.Height / s;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(picture, box, new RectangleF((picture.Width - w) / 2, (picture.Height - h) / 2, w, h), GraphicsUnit.Pixel);
        }
        if (unused)
            using (var shade = new SolidBrush(Color.FromArgb(190, Ui.Bg)))
                g.FillRectangle(shade, box);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var edge = new Pen(lit ? Ui.Hot : Ui.Line, 1.4f * k))
            g.DrawRectangle(edge, box.X, box.Y, box.Width, box.Height);
        if (own) {
            var c = Cross;
            using var back = new SolidBrush(Color.FromArgb(215, Ui.Bg));
            using var pen = new Pen(lit ? Ui.Hot : Ui.Fg, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.FillRectangle(back, c);
            float i = c.Width * .32f;
            g.DrawLine(pen, c.Left + i, c.Top + i, c.Right - i, c.Bottom - i);
            g.DrawLine(pen, c.Right - i, c.Top + i, c.Left + i, c.Bottom - i);
        }
        using var small = new Font("Segoe UI", 9f);
        TextRenderer.DrawText(g, Text, small, new Rectangle(0, Height - Words, Width, Words), lit ? Ui.Fg : Ui.Dim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing) {
        if (disposing)
            picture?.Dispose();
        base.Dispose(disposing);
    }
}
