using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace WwmTool;

// The page area, with a dimmed picture behind it. The pictures are whatever .jpg or .png
// files are in the Backgrounds folder next to the tool, one per page in name order.
// With no folder or no pictures, the plain colour shows.
public class Backdrop : Panel {
    const int Dim = 220;   // how much of the dark colour covers the picture, out of 255
    readonly string[] files;
    Size shown;          // size of the picture now held for copying
    IntPtr dc, bitmap, before;
    Image source;          // the decoded picture for this page, so resizing doesn't reread the file
    int current = -1;

    public Backdrop() {
        DoubleBuffered = true;
        ResizeRedraw = true;
        var dir = Path.Combine(Settings.Home, "Backgrounds");
        files = Directory.Exists(dir)
            ? Directory.GetFiles(dir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png").Order(StringComparer.OrdinalIgnoreCase)
            .ToArray()
            : Array.Empty<string>();
    }

    public void Show(int page) {
        int next = files.Length == 0 ? -1 : page % files.Length;
        if (next == current)
            return;
        current = next;
        Free();
        source?.Dispose();
        source = null;
        Invalidate(true);
    }

    // scaled to fill the area and darkened once, so repainting is only a copy
    Bitmap Render(Size size) {
        try {
            source ??= Image.FromFile(files[current]);
            var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);   // this format draws many times faster
            using var g = Graphics.FromImage(result);
            g.InterpolationMode = InterpolationMode.Bilinear;
            float scale = Math.Max((float)size.Width / source.Width, (float)size.Height / source.Height);
            float w = source.Width * scale, h = source.Height * scale;
            g.DrawImage(source, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
            var all = new Rectangle(0, 0, size.Width, size.Height);
            if (current == 0) {
                // the front page shows its picture: lighter at the top, fading to dark under the text
                using var fade = new LinearGradientBrush(all, Color.Black, Color.Black, LinearGradientMode.Vertical);
                fade.InterpolationColors = new ColorBlend {
                    Positions = new[] { 0f, .3f, .62f, 1f },
                    Colors = new[] { Color.FromArgb(120, Ui.Bg), Color.FromArgb(95, Ui.Bg), Color.FromArgb(185, Ui.Bg), Color.FromArgb(232, Ui.Bg) }
                };
                g.FillRectangle(fade, all);
            } else {
                using var shade = new SolidBrush(Color.FromArgb(Dim, Ui.Bg));
                g.FillRectangle(shade, all);
            }
            return result;
        } catch (Exception e) when (e is IOException or OutOfMemoryException or ExternalException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    // every see-through control repaints its own patch of the picture, so the copy has to be cheap: plain GDI, not GDI+
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int op);
    const int SrcCopy = 0x00CC0020;

    void Free() {
        if (dc != IntPtr.Zero) {
            SelectObject(dc, before);
            DeleteDC(dc);
            DeleteObject(bitmap);
            dc = bitmap = IntPtr.Zero;
        }
        shown = Size.Empty;
    }

    bool Ready() {
        if (shown == ClientSize)
            return true;
        Free();
        using var picture = Render(ClientSize);
        if (picture == null)
            return false;
        dc = CreateCompatibleDC(IntPtr.Zero);
        bitmap = picture.GetHbitmap();
        before = SelectObject(dc, bitmap);
        shown = picture.Size;
        return true;
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        if (current < 0 || ClientSize.Width < 1 || ClientSize.Height < 1 || !Ready()) {
            base.OnPaintBackground(e);
            return;
        }
        var part = Rectangle.Intersect(e.ClipRectangle, new Rectangle(Point.Empty, shown));
        var hdc = e.Graphics.GetHdc();
        try {
            BitBlt(hdc, part.X, part.Y, part.Width, part.Height, dc, part.X, part.Y, SrcCopy);
        } finally { e.Graphics.ReleaseHdc(hdc); }
    }

    protected override void Dispose(bool disposing) {
        Free();
        if (disposing)
            source?.Dispose();
        base.Dispose(disposing);
    }

    // a see-through area that scrolls must repaint, or the picture smears
    public static void KeepClean(Control root) {
        if (root is ScrollableControl { AutoScroll: true } s) {
            s.Scroll += (_, _) => s.Invalidate(true);
            s.MouseWheel += (_, _) => s.Invalidate(true);
        }
        foreach (Control c in root.Controls)
            KeepClean(c);
    }
}
