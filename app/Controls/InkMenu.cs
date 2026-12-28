using System.Drawing.Drawing2D;
namespace WwmTool;

// The look of a menu: ink, a thin gold edge, and a wash of cinnabar on the line under the mouse
public class InkMenu : ToolStripRenderer {
    static float K(ToolStrip t) => t.DeviceDpi / 96f;
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Ui.Card);

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) {
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
        var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        using var pen = new Pen(Color.FromArgb(170, 144, 94));
        e.Graphics.DrawRectangle(pen, r);
        using var thin = new Pen(Color.FromArgb(52, 46, 36));
        r.Inflate(-3, -3);
        e.Graphics.DrawRectangle(thin, r);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
        if (!e.Item.Selected && !(e.Item is ToolStripMenuItem { DropDown.Visible: true }) || !e.Item.Enabled)
            return;
        float k = K(e.ToolStrip);
        var r = new RectangleF(5 * k, 0, e.Item.Width - 10 * k, e.Item.Height);
        if (r.Width < 4)
            return;
        using (var wash = new LinearGradientBrush(r, Color.FromArgb(150, Ui.Cinnabar), Color.FromArgb(18, Ui.Cinnabar), LinearGradientMode.Horizontal))
            e.Graphics.FillRectangle(wash, r);
        using var gold = new SolidBrush(Ui.Hot);
        e.Graphics.FillRectangle(gold, r.X, r.Y, 2 * k, r.Height);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
        float k = K(e.ToolStrip);
        var r = new RectangleF(12 * k, e.Item.Height / 2f, e.Item.Width - 24 * k, 1);
        if (r.Width < 4)
            return;
        using var fade = new LinearGradientBrush(r, Color.FromArgb(120, Ui.Hot), Color.FromArgb(0, Ui.Hot), LinearGradientMode.Horizontal);
        e.Graphics.FillRectangle(fade, r);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) {
        e.ArrowColor = e.Item.Enabled ? Ui.Hot : Ui.Line;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
        bool title = e.Item.Name == "title", keys = e.Text != e.Item.Text;
        e.TextColor = title ? Ui.Hot : !e.Item.Enabled ? Color.FromArgb(104, 100, 92) : keys ? Ui.Dim : e.Item.Name == "remove" ? Ui.Bad : e.Item.Selected
            ? Color.FromArgb(255, 240, 212) : Ui.Fg;
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height), e.TextColor,
            (e.TextFormat & ~(TextFormatFlags.Bottom | TextFormatFlags.WordBreak)) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) {
        if (e.Image == null)
            return;
        var at = e.ImageRectangle;
        at.X += (int)(5 * K(e.ToolStrip));
        at.Y = (e.Item.Height - at.Height) / 2;
        if (e.Item.Enabled) {
            e.Graphics.DrawImage(e.Image, at);
            return;
        }
        using var a = new System.Drawing.Imaging.ImageAttributes();
        a.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = .3f });
        e.Graphics.DrawImage(e.Image, at, 0, 0, e.Image.Width, e.Image.Height, GraphicsUnit.Pixel, a);
    }

    public static Bitmap Icon(string glyph, int size, Color c) {
        var b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(b);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using var f = new Font("Segoe MDL2 Assets", size * .8f, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(c);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, f, ink, new RectangleF(0, size * .12f, size, size), mid);
        return b;
    }

    public static Bitmap Swords(int size) {
        var b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(b);
        ClashMark.Draw(g, size / 2f, size / 2f, size * .46f);
        return b;
    }
}
