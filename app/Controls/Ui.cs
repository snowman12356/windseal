using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Button = AntdUI.Button;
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

static partial class Ui {
    public static readonly Color Bg = Color.FromArgb(18, 19, 21), Card = Color.FromArgb(28, 29, 32), Line = Color.FromArgb(78, 68, 49),
        Fg = Color.FromArgb(233, 225, 207), Dim = Color.FromArgb(164, 156, 140), Hot = Color.FromArgb(204, 172, 112), Good = Color.FromArgb(104, 190, 130),
        Bad = Color.FromArgb(232, 116, 104);

    public const string Serif = "Constantia";
    public static readonly Color Cinnabar = Color.FromArgb(164, 48, 38);
    public static readonly Color Ink = Color.FromArgb(28, 22, 8);

    public static void Look() {
        AntdUI.Config.IsDark = true;
        AntdUI.Config.Animation = false;
        AntdUI.Config.TextRenderingHighQuality = true;
        AntdUI.Style.SetPrimary(Hot);
        Thumbs.Back = Bg;
    }

    public static Button Btn(string t, EventHandler f, bool main = false) => Dress(new Button(), t, f, main);
    public static Button InkBtn(string t, EventHandler f, bool main = false) => Dress(new InkButton(), t, f, main);

    static Button Dress(Button b, string t, EventHandler f, bool main) {
        b.Text = t;
        b.Font = new Font("Segoe UI Semibold", 10.5f);
        b.Radius = 3;
        b.BorderWidth = 1;
        b.WaveSize = 0;
        b.DefaultBack = Card;
        b.DefaultBorderColor = Line;
        b.Padding = new(6, 0, 6, 0);
        b.Margin = new(0, 0, 8, 8);
        b.Cursor = Cursors.Hand;
        b.AutoSizeMode = AntdUI.TAutoSize.Auto;
        Primary(b, main);
        if (f != null)
            b.Click += f;
        return b;
    }

    public static void Primary(Button b, bool main) {
        b.Type = main ? AntdUI.TTypeMini.Primary : AntdUI.TTypeMini.Default;
        b.ForeColor = main ? Ink : Fg;
    }

    // an on/off switch drawn in a list cell, shaped like the Play button: red and gold when on, dark ink when off; the cell still holds the words On and Off
    public static void PaintSwitch(DataGridViewCellPaintingEventArgs e, bool on, float k) {
        var g = e.Graphics;
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = 44 * k, h = 20 * k, x = e.CellBounds.X + (e.CellBounds.Width - w) / 2, y = e.CellBounds.Y + (e.CellBounds.Height - h) / 2;
        using (var path = PlayButton.Frame(new RectangleF(x, y, w, h), 5 * k))
        using (var fill = new SolidBrush(on ? Cinnabar : Bg))
        using (var edge = new Pen(on ? Hot : Line, 1.3f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        float cx = on ? x + w - 11 * k : x + 11 * k, cy = y + h / 2, r = 7 * k;
        using (var gem = new SolidBrush(on ? Hot : Dim))
            g.FillPolygon(gem, new[] { new PointF(cx - r, cy), new PointF(cx, cy - r), new PointF(cx + r, cy), new PointF(cx, cy + r) });
        g.SmoothingMode = was;
        e.Handled = true;
    }

    public static Label Txt(string t, bool dim = false, float size = 10.5f, bool bold = false) =>
        new() {
            Text = t, AutoSize = true, ForeColor = dim ? Dim : Fg, Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size), Margin = new(0, 0, 0, 6),
            MaximumSize = new(900, 0), UseMnemonic = false
        };

    public static FlowLayoutPanel Bar(params Control[] c) {
        var p = new FlowLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, WrapContents = true, Margin = new(0),
            Padding = new(0, 4, 0, 4)
        };
        p.Controls.AddRange(c);
        return p;
    }

    public static DataGridView Grid(params (string head, int weight)[] cols) {
        var g = new OrderGrid {
            Dock = DockStyle.Fill, BackgroundColor = Card, BorderStyle = BorderStyle.None, GridColor = Line, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            ReadOnly = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, EnableHeadersVisualStyles = false,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None
        };
        g.DefaultCellStyle = new() {
            BackColor = Card, ForeColor = Fg, SelectionBackColor = Color.FromArgb(74, 64, 40), SelectionForeColor = Color.White, Padding = new(6, 0, 6, 0),
            Font = new Font("Segoe UI", 10.5f)
        };
        g.ColumnHeadersDefaultCellStyle = new() {
            BackColor = Bg, ForeColor = Dim, SelectionBackColor = Bg, SelectionForeColor = Dim, Padding = new(6, 5, 6, 5), Font = new Font("Segoe UI", 9f)
        };
        g.RowTemplate.Height = 40;
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(g, true);
        foreach (var (h, w) in cols)
            g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = w, SortMode = DataGridViewColumnSortMode.NotSortable });
        return g;
    }

    // the title bar in the window's own dark colour, where Windows can do that
    [System.Runtime.InteropServices.DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint h, int what, ref int v, int size);

    public static int DarkBar(Form f) {
        int Set(int what, int v) => DwmSetWindowAttribute(f.Handle, what, ref v, 4);
        static int Bgr(Color c) => c.R | c.G << 8 | c.B << 16;
        int r = Set(20, 1);
        Set(35, Bgr(Card));
        Set(36, Bgr(Dim));
        return r;
    }
}
