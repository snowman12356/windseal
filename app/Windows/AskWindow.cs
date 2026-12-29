using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
namespace WwmTool;

// Every small question: a centred title, the boxes to fill in and the buttons, in the Play button's cut-corner gold frame
public class AskWindow : Form {
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern nint SendMessage(nint h, int m, nint w, nint l);
    // given instead of a list to choose from: a command with a button to pick a program, and a box for DLLs, one per line
    public static readonly string[] Program = { "Programs|*.exe;*.bat;*.cmd" }, Dlls = { "DLLs|*.dll" };
    readonly List<Control> boxes = new();
    readonly int wide;
    public string[] Answers => boxes.Select(b => b.Text.Trim()).ToArray();
    int U(float x) => LogicalToDeviceUnits((int)x);
    static float Cut => 12;

    // warn: a risk to accept, one paragraph each, in red; Enter doesn't accept it
    readonly bool risk;
    readonly int seal;
    Color Edge => risk ? Ui.Bad : Ui.Hot;

    public AskWindow(string title, string ok, (string label, string val, string[] pick)[] ask, string[] warn = null) {
        risk = warn != null;
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = Ui.Card;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
        wide = U(ask.Any(q => q.pick == Program || q.pick == Dlls) ? 620 : 460);
        int inner = wide - U(64), left = U(32), y = U(24);
        Label Words(string t, Font f, Color c, int below) {
            int h = TextRenderer.MeasureText(t, f, new Size(inner, 9999), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            var l = new Label {
                Text = t, Font = f, ForeColor = c, BackColor = Color.Transparent, UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new(left, y, inner, h)
            };
            l.MouseDown += Grab;
            Controls.Add(l);
            y += h + U(below);
            return l;
        }
        if (risk) {
            seal = y + U(26);
            y += U(66);
        }
        Words(title, new Font(Ui.Serif, 17f), risk ? Ui.Bad : Ui.Hot, 26);
        line = y - U(14);
        for (int i = 0; i < (warn?.Length ?? 0); i++)
            Words(warn[i], new Font("Segoe UI", i == 0 ? 12f : 10f), i == 0 ? Ui.Fg : Ui.Dim, 14);
        foreach (var (label, val, pick) in ask) {
            if (label != "")
                Words(label, new Font("Segoe UI", 10f), Ui.Dim, 7);
            bool dlls = pick == Dlls, file = dlls || pick == Program;
            Control t = file ? new TextBox { Text = val, BorderStyle = BorderStyle.None, Multiline = dlls, AcceptsReturn = dlls, WordWrap = false } : pick == null
                ? new TextBox { Text = val, BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center }
                : new InkCombo { Text = val, FlatStyle = FlatStyle.Flat };
            if (t is ComboBox c)
                c.Items.AddRange(pick);
            t.Font = new Font("Segoe UI", file ? 10f : 11.5f);
            t.BackColor = Ui.Bg;
            t.ForeColor = Ui.Fg;
            t.AccessibleName = label;
            int h = U(dlls ? 96 : 38), room = file ? U(78) : 0;
            var field = new Field(t) { Bounds = new(left, y, inner, h) };
            t.Bounds = dlls ? new(U(10), U(9), inner - U(20) - room, h - U(18))
                : new(U(10), (h - t.PreferredSize.Height) / 2, inner - U(20) - room, t.PreferredSize.Height);
            field.Controls.Add(t);
            if (file)
                field.Controls.Add(Finder((TextBox)t, label, pick[0], dlls, new(inner - U(76), U(5), U(70), U(28))));
            Controls.Add(field);
            boxes.Add(t);
            y += h + U(18);
        }
        var yes = Ui.Btn(ok, null, true);
        yes.Click += (_, _) => DialogResult = DialogResult.OK;
        var no = Ui.Btn("Cancel", (_, _) => DialogResult = DialogResult.Cancel);
        foreach (var b in new[] { yes, no }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0);
            b.Size = new(Math.Max(U(120), TextRenderer.MeasureText(b.Text, b.Font).Width + U(36)), U(40));
            Controls.Add(b);
        }
        y += U(4);
        int both = yes.Width + no.Width + U(12);
        no.Location = new((wide - both) / 2, y);
        yes.Location = new(no.Right + U(12), y);
        if (!risk)
            AcceptButton = yes;
        else
            ActiveControl = no;
        ClientSize = new(wide, y + yes.Height + U(26));
        MouseDown += Grab;
        Shown += (_, _) => { if (boxes.Count == 0) return; boxes[0].Focus(); if (boxes[0] is TextBox { Multiline: false } b) b.SelectAll(); };
    }

    readonly int line;

    AntdUI.Button Finder(TextBox t, string label, string filter, bool many, Rectangle at) {
        var b = Ui.Btn("Pick…", (_, _) => {
            using var d = new OpenFileDialog { Filter = filter, Title = label, Multiselect = many };
            if (d.ShowDialog(this) != DialogResult.OK)
                return;
            t.Text = many
                ? string.Join("\r\n", t.Text.Split('\n').Select(x => x.Trim()).Where(x => x != "").Concat(d.FileNames).Distinct(StringComparer.OrdinalIgnoreCase))
                : "\"" + d.FileName + "\"";
            t.Focus();
            t.Select(t.TextLength, 0);
        });
        b.AutoSizeMode = AntdUI.TAutoSize.None;
        b.Font = new Font("Segoe UI Semibold", 9f);
        b.Margin = b.Padding = new(0);
        b.Bounds = at;
        b.Cursor = Cursors.Hand;
        b.AccessibleName = "Pick: " + label;
        return b;
    }

    // there's no title bar, so any empty spot moves it
    void Grab(object o, MouseEventArgs e) {
        if (e.Button != MouseButtons.Left)
            return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, 2, 0);
    }

    protected override CreateParams CreateParams {
        get {
            var p = base.CreateParams;
            p.ClassStyle |= 0x20000;
            return p;
        }
    }   // a soft shadow

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        if (Width < 40 || Height < 40)
            return;
        using var path = PlayButton.Frame(new RectangleF(0, 0, Width, Height), U(Cut));
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        using (var ink = new LinearGradientBrush(new Rectangle(0, 0, Width, Height + 1), Color.FromArgb(34, 35, 38), Ui.Bg, 90f))
            g.FillRectangle(ink, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(1.2f * k, 1.2f * k, Width - 2.4f * k, Height - 2.4f * k);
        using (var path = PlayButton.Frame(r, U(Cut)))
        using (var edge = new Pen(Edge, 1.8f * k))
            g.DrawPath(edge, path);
        using (var path = PlayButton.Frame(RectangleF.Inflate(r, -5 * k, -5 * k), U(Cut) * .8f))
        using (var thin = new Pen(Color.FromArgb(70, Edge), k))
            g.DrawPath(thin, path);
        float mid = Width / 2f, half = Width * .34f;
        foreach (int side in new[] { -1, 1 }) {
            var a = new PointF(mid + side * 9 * k, line);
            var b = new PointF(mid + side * half, line);
            using var fade = new LinearGradientBrush(new PointF(a.X - side, a.Y), new PointF(b.X + side, b.Y), Ui.Hot, Color.FromArgb(0, Ui.Hot));
            using var pen = new Pen(fade, 1.2f * k);
            g.DrawLine(pen, a, b);
        }
        using var gold = new SolidBrush(Ui.Hot);
        g.FillPolygon(gold, new[] { new PointF(mid - 4 * k, line), new PointF(mid, line - 4 * k), new PointF(mid + 4 * k, line), new PointF(mid, line + 4 * k) });
        if (!risk)
            return;
        // a red seal stamped with "danger"
        float half2 = U(24);
        var box = new RectangleF(mid - half2, seal - half2, half2 * 2, half2 * 2);
        using (var path = PlayButton.Frame(box, U(7)))
        using (var red = new SolidBrush(Ui.Cinnabar))
        using (var rim = new Pen(Ui.Hot, 1.4f * k)) {
            g.FillPath(red, path);
            g.DrawPath(rim, path);
        }
        using var font = new Font("Microsoft YaHei", 19f, FontStyle.Bold);
        TextRenderer.DrawText(g, "危", font, Rectangle.Round(box), Ui.Fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    // Windows draws a white edge and button on a drop-down; this paints them dark with a gold arrow
    sealed class InkCombo : ComboBox {
        protected override void WndProc(ref Message m) {
            base.WndProc(ref m);
            bool print = m.Msg is 0x317 or 0x318;
            if (!print && m.Msg is not (0xF or 0x85) || Width < 30)
                return;
            float k = DeviceDpi / 96f;
            using var g = print ? Graphics.FromHdc(m.WParam) : Graphics.FromHwnd(Handle);
            using var ink = new SolidBrush(BackColor);
            int b = SystemInformation.VerticalScrollBarWidth + 2;
            using (var pen = new Pen(BackColor, 3))
                g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            g.FillRectangle(ink, Width - b, 0, b, Height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = Width - b / 2f, y = Height / 2f;
            using var gold = new Pen(Ui.Hot, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(gold, new[] { new PointF(x - 5 * k, y - 2.5f * k), new PointF(x, y + 2.5f * k), new PointF(x + 5 * k, y - 2.5f * k) });
        }
    }

    // the dark box around something to fill in; its edge turns gold while you're in it
    sealed class Field : Panel {
        readonly Control box;

        public Field(Control c) {
            box = c;
            DoubleBuffered = true;
            BackColor = Ui.Bg;
            Cursor = Cursors.IBeam;
            c.GotFocus += (_, _) => Invalidate();
            c.LostFocus += (_, _) => Invalidate();
            Click += (_, _) => c.Focus();
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            float k = DeviceDpi / 96f;
            using var pen = new Pen(box.ContainsFocus ? Ui.Hot : Ui.Line, 1.4f * k);
            e.Graphics.DrawRectangle(pen, .7f * k, .7f * k, Width - 1.4f * k - 1, Height - 1.4f * k - 1);
        }
    }
}
