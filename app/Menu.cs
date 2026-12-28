using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace WwmTool;

public static class Shapes2D {
    public static GraphicsPath Round(RectangleF r, float radius) {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

// The lettering for the menu and the page titles: ZCOOL XiaoWei, packed inside the program. Without it the usual serif is used.
public static class TitleFont {
    [System.Runtime.InteropServices.DllImport("gdi32")] static extern nint AddFontMemResourceEx(nint data, int size, nint none, ref int count);
    static readonly PrivateFontCollection own = new();
    static readonly FontFamily family = Load();

    static FontFamily Load() {
        using var s = typeof(TitleFont).Assembly.GetManifestResourceStream("ZCOOLXiaoWei-Regular.ttf");
        if (s == null)
            return null;
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        // kept for as long as the program runs; both ways Windows draws text need to be told about it
        var at = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(bytes.Length);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, at, bytes.Length);
        own.AddMemoryFont(at, bytes.Length);
        int n = 0;
        AddFontMemResourceEx(at, bytes.Length, 0, ref n);
        return own.Families.FirstOrDefault();
    }

    public static Font At(float size) => family == null ? new Font(Ui.Serif, size) : new Font(family, size);
}

public class NavItem : Control {
    static readonly string IconFont = new InstalledFontCollection().Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    readonly string glyph;
    bool selected, over;

    public NavItem(string text, string icon, Action click) {
        Text = text;
        glyph = icon;
        Cursor = Cursors.Hand;
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable,
            true);
        Font = TitleFont.At(13.5f);
        Click += (_, _) => click();
    }

    public bool Selected {
        get => selected; set {
            selected = value;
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
        if (e.KeyCode is Keys.Enter or Keys.Space)
            OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.Clear(Ui.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new RectangleF(0, 0, Width - 1, Height - 1);
        if (selected || over || Focused) {
            using var wash = new LinearGradientBrush(box, Color.FromArgb(selected ? 150 : 55, Ui.Cinnabar), Color.FromArgb(0, Ui.Cinnabar),
                LinearGradientMode.Horizontal);
            g.FillRectangle(wash, box);
        }
        if (selected) {
            using var fade = new LinearGradientBrush(box, Ui.Hot, Color.FromArgb(0, Ui.Hot), LinearGradientMode.Horizontal);
            g.FillRectangle(fade, 0, Height - 2 * k, Width, 1.4f * k);
        }
        var color = selected ? Ui.Hot : over ? Ui.Fg : Color.FromArgb(178, 182, 190);
        var left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        using var icons = new Font(IconFont, 13f);
        TextRenderer.DrawText(g, glyph, icons, new Rectangle((int)(18 * k), 0, (int)(30 * k), Height), color, left);
        TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(54 * k), 0, Width - (int)(54 * k), Height), color, left);
    }
}

public class Brand : Control {
    public Brand() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.Clear(Ui.Card);
        var flags = TextFormatFlags.Left | TextFormatFlags.NoPadding;
        float at = 64 * k, room = Width - at, size = 23f;
        var big = new Font(Ui.Serif, size, FontStyle.Bold);
        while (size > 10 && TextRenderer.MeasureText(g, "Windseal", big, Size.Empty, flags).Width > room) {
            big.Dispose();
            big = new Font(Ui.Serif, size -= .5f, FontStyle.Bold);
        }
        using var small = new Font("Segoe UI Semibold", 8.5f);
        var tall = TextRenderer.MeasureText(g, "Windseal", big, Size.Empty, flags).Height;
        TextRenderer.DrawText(g, "Windseal", big, new Point((int)at, (int)(34 * k - tall)), Ui.Hot, flags);
        int under = (int)at + Foot(big);
        big.Dispose();
        Seal.Draw(g, new RectangleF(16 * k, 8 * k, 40 * k, 40 * k), k);
        TextRenderer.DrawText(g, "M O D   T O O L", small, new Point(under, (int)(35 * k)), Ui.Dim, flags);
        using var line = new Pen(Ui.Line);
        g.DrawLine(line, 16 * k, Height - 10 * k, Width - k, Height - 10 * k);
    }

    // how far in the W touches the line it stands on
    static int Foot(Font f) {
        using var b = new Bitmap(120, 120);
        using (var g = Graphics.FromImage(b)) {
            g.Clear(Color.Black);
            TextRenderer.DrawText(g, "W", f, Point.Empty, Color.White, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }
        for (int y = b.Height - 1; y >= 0; y--)
            for (int x = 0; x < b.Width; x++)
                if (b.GetPixel(x, y).R > 110)
                    return x;
        return 0;
    }
}

public class Heading : Control {
    public Heading(string text) {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Text = text;
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        using var font = TitleFont.At(21f);
        TextRenderer.DrawText(g, Text, font, new Point(0, 0), Ui.Fg, TextFormatFlags.NoPadding);
        float y = Height - 10 * k;
        var rule = new RectangleF(0, y - .5f * k, Math.Max(1, Width * .6f), k);
        using var fade = new LinearGradientBrush(rule, Ui.Hot, Color.FromArgb(0, Ui.Hot), LinearGradientMode.Horizontal);
        g.FillRectangle(fade, rule);
    }
}

// who the game belongs to, what this tool is, and the risk; at the bottom of the menu on every page
public class SmallPrint : Control {
    static readonly (string text, bool warn)[] Lines = {
        ("Unofficial fan-made tool.", false),
        ("Game assets belong to their creators.", false),
        ("Mods can get you banned.", true) };

    public SmallPrint() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.StaticText;
        AccessibleName = string.Join(" ", Lines.Select(l => l.text));
    }

    // how tall the words are at this width, so nothing is cut off
    public int Needed(Graphics g) {
        using var font = new Font("Segoe UI", 7.5f);
        float k = DeviceDpi / 96f;
        return Lines.Sum(l => TextRenderer.MeasureText(g, l.text, font, new Size(Width - (int)(34 * k), 9999), Flags).Height + (int)(5 * k)) + (int)(20 * k);
    }

    const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        using var g = CreateGraphics();
        Height = Needed(g);
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.Clear(Ui.Card);
        int x = (int)(17 * k), w = Width - (int)(34 * k), y = (int)(12 * k);
        using var font = new Font("Segoe UI", 7.5f);
        var rule = new RectangleF(x, 2 * k, w, k);
        using (var fade = new LinearGradientBrush(rule, Ui.Line, Color.FromArgb(0, Ui.Line), LinearGradientMode.Horizontal))
            g.FillRectangle(fade, rule);
        foreach (var (text, warn) in Lines) {
            int h = TextRenderer.MeasureText(g, text, font, new Size(w, 9999), Flags).Height;
            TextRenderer.DrawText(g, text, font, new Rectangle(x, y, w, h), warn ? Ui.Hot : Color.FromArgb(136, 130, 118), Flags);
            y += h + (int)(5 * k);
        }
    }
}
