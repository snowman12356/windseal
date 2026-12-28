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
        Conflicts.Draw(g, size / 2f, size / 2f, size * .46f);
        return b;
    }
}

public partial class MainForm {
    // what you can do with one mod, most used first. The right mouse button and the More button both open it
    ContextMenuStrip ModMenu() {
        int px = LogicalToDeviceUnits(18);
        var m = new ContextMenuStrip {
            Renderer = new InkMenu(), ShowImageMargin = true, ImageScalingSize = new(px, px), BackColor = Ui.Card, ForeColor = Ui.Fg,
            Font = new Font("Segoe UI", 10.5f), Padding = new(4, 6, 4, 6)
        };
        ToolStripMenuItem Item(ToolStripItemCollection to, string icon, string text, Func<Task> act, string keys = null, string name = null) {
            var i = new ToolStripMenuItem(text) {
                Image = icon == null ? InkMenu.Swords(px) : InkMenu.Icon(icon, px, name == "remove" ? Ui.Bad : Ui.Hot),
                Padding = new(0, LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(4)), ShortcutKeyDisplayString = keys, Name = name ?? ""
            };
            if (act != null)
                i.Click += (_, _) => TryAsync(act);
            to.Add(i);
            return i;
        }
        Task Now(Action a) {
            a();
            return Task.CompletedTask;
        }
        void Bar(ToolStripItemCollection to) => to.Add(new ToolStripSeparator());
        var title = new ToolStripMenuItem("") {
            Name = "title", Enabled = false, Font = new Font(Ui.Serif, 13f),
            Padding = new(0, LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(2))
        };
        m.Items.Add(title);
        Bar(m.Items);

        var flip = Item(m.Items, "\uE7E8", "Turn on or off", Flip);
        Item(m.Items, "\uE8AC", "Rename…", RenameMod, "F2");
        var presets = Item(m.Items, "\uE9E9", "Presets…", () => Now(OpenPresets));
        Item(m.Items, "\uE765", "Keys", () => Now(() => { Sel(); ShowKeys(true); }));
        Bar(m.Items);
        var clash = Item(m.Items, null, "Show conflicts", () => ShowClashes(Sel()));
        var up = Item(m.Items, "\uE74A", "Move up", () => Step1(-1), "Alt+Up");
        var down = Item(m.Items, "\uE74B", "Move down", () => Step1(1), "Alt+Down");
        Item(m.Items, "\uE8F4", "Group…", PutInGroup);
        Bar(m.Items);
        Item(m.Items, "\uEB9F", "Edit pictures", EditPictures);
        Item(m.Items, "\uE8A5", "Edit .ini", () => Now(() => Edit(Sel())));
        Item(m.Items, "\uE838", "Open folder", () => Now(() => Ui.Open(Sel().Dir)));
        var more = Item(m.Items, "\uE712", "More", null);
        var d = more.DropDown;
        d.Renderer = m.Renderer;
        d.BackColor = Ui.Card;
        d.Font = m.Font;
        ((ToolStripDropDownMenu)d).ImageScalingSize = m.ImageScalingSize;
        d.Padding = m.Padding;
        Item(more.DropDownItems, "\uE710", "Add an on/off key…", AddKeyTo);
        Item(more.DropDownItems, "\uE73E", "Check for mistakes", () => Now(CheckOne));
        Item(more.DropDownItems, "\uE8C8", "Make a copy…", CopyMod);
        Item(more.DropDownItems, "\uE72D", "Pack to share…", PackMod);
        Item(more.DropDownItems, "\uE90F", "Fix its mesh ID…", FixId);
        Bar(m.Items);
        Item(m.Items, "\uE74D", "Remove", RemoveMod, null, "remove");

        m.Opening += (_, e) => {
            if (m.SourceControl == mg && missed) {
                missed = false;
                e.Cancel = true;
                return;
            }
            var x = mg.CurrentRow?.Tag as Mod;
            int at = x == null ? -1 : mods.IndexOf(x);
            title.Text = x == null ? "No mod selected" : x.Name.Length > 34 ? IniText.Cut(x.Name, 33) + "…" : x.Name;
            foreach (var i in m.Items.OfType<ToolStripMenuItem>())
                if (i != title)
                    i.Enabled = x != null;
            if (x == null)
                return;
            flip.Text = x.On ? "Turn off" : "Turn on";
            up.Enabled = at > 0;
            down.Enabled = at >= 0 && at < mods.Count - 1;
            var with = clashes.TryGetValue(x.Dir, out var c) ? c.Select(q => q.Other.Name).Distinct().ToList() : null;
            clash.Enabled = with != null;
            clash.Text = with == null ? "No conflicts" : with.Count == 1 && with[0].Length < 24 ? "Conflicts with " + with[0]
                : "Conflicts with " + with.Count + (with.Count == 1 ? " mod" : " mods");
            try {
                presets.Enabled = Presets.Read(s, x).Count > 0;
            } catch (Exception q) when (q is IOException or UnauthorizedAccessException) { presets.Enabled = false; }
        };
        return m;
    }

    bool missed;   // the last right click wasn't on a mod

    void OpenPresets() {
        using var w = new PresetWindow(s, Sel(), Reload);
        w.ShowDialog(this);
    }

    async Task EditPictures() {
        var m = Sel();
        string d = null;
        var left = new List<string>();
        await Work(() => d = Tex_.OpenMod(s, m, left));
        OpenSet(d);
        if (left.Count > 0)
            Say("Can't be read:\n" + string.Join("\n", left.Take(12)));
    }

    void CheckOne() {
        var m = Sel();
        var r = Mods.Check(s, m);
        Say(r.Count == 0 ? "No mistakes found" : m.Name + ":\n\n• " + string.Join("\n• ", r.Take(25)));
    }

    async Task PutInGroup() {
        var m = Sel();
        var a = AskFor(this, "Group for " + m.Name, "Move it", ("", m.Group, Mods.Groups(s).ToArray()));
        if (a == null)
            return;
        await Changed(Mods.Move(s, m, a[0], m.Name, m.On));
    }

    async Task CopyMod() {
        var m = Sel();
        var a = AskFor(this, "Copy " + m.Name, "Copy", ("", m.Name + " copy", null));
        if (a == null)
            return;
        await Work(() => Mods.Duplicate(s, m, a[0]));
        LoadMods();
    }

    async Task PackMod() {
        var m = Sel();
        using var d = new SaveFileDialog { FileName = m.Name + ".zip", Filter = "Zip|*.zip" };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        await Work(() => Mods.Pack(m, d.FileName));
        Say("Packed");
    }

    async Task RemoveMod() {
        var m = Sel();
        if (!Ask("Remove \"" + m.Name + "\"?"))
            return;
        await Work(() => Mods.Remove(s, m));
        await Changed();
    }
}
