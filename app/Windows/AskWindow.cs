using System.Drawing.Drawing2D;
namespace WwmTool;

// Every small question: a centred title, the boxes to fill in and the buttons, in the Play button's cut-corner gold frame
public class AskWindow : Form {
    // given instead of a list to choose from: a command with a button to pick a program, and a box for DLLs, one per line
    public static readonly string[] Program = { "Programs|*.exe;*.bat;*.cmd" }, Dlls = { "DLLs|*.dll" };
    readonly List<Control> boxes = new();
    readonly int wide;
    public string[] Answers => boxes.Select(b => b.Text.Trim()).ToArray();
    int U(float x) => LogicalToDeviceUnits((int)x);

    // warn: a risk to accept, one paragraph each, in red; Enter doesn't accept it
    readonly bool risk;
    readonly int seal;
    Color Edge => risk ? Ui.Bad : Ui.Hot;

    public AskWindow(string title, string ok, (string label, string val, string[] pick)[] ask, string[] warn = null, string say = null, string cancel = "Cancel", bool careful = false, bool warning = false) {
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
        wide = U(ask.Any(q => q.pick == Program || q.pick == Dlls) || say?.Length > 220 ? 620 : 460);
        int inner = wide - U(64), left = U(32), y = U(24);
        Label Words(string t, Font f, Color c, int below) {
            int h = TextRenderer.MeasureText(t, f, new Size(inner, 9999), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
            var l = new Label {
                Text = t, Font = f, ForeColor = c, BackColor = Color.Transparent, UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new(left, y, inner, h)
            };
            l.MouseDown += Grab;
            Controls.Add(l);
            y += h + U(below);
            return l;
        }
        // only a risk is stamped with a seal; a plain question stays short
        if (risk) {
            seal = y + U(26);
            y += U(62);
        }
        Words(title, TitleFont.At(19f), risk || warning ? Ui.Bad : Ui.Hot, 26);
        line = y - U(14);
        for (int i = 0; i < (warn?.Length ?? 0); i++)
            Words(warn[i], new Font("Segoe UI", i == 0 ? 12f : 10f), i == 0 ? Ui.Fg : Ui.Dim, 14);
        if (say != null)
            Saying(say);
        // a list of many files can be taller than the screen: then it scrolls
        void Saying(string t) {
            var f = new Font("Segoe UI", 10.5f);
            int most = Screen.PrimaryScreen.WorkingArea.Height - U(260);
            if (TextRenderer.MeasureText(t, f, new Size(inner, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height <= most) {
                Words(t, f, Ui.Fg, 18);
                return;
            }
            var box = new TextBox {
                Text = t.ReplaceLineEndings("\r\n"), Font = f, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None, BackColor = Ui.Bg, ForeColor = Ui.Fg, TabStop = false, Bounds = new(left, y, inner, most)
            };
            box.HandleCreated += (_, _) => SetWindowTheme(box.Handle, "DarkMode_Explorer", null);
            Controls.Add(box);
            y += most + U(18);
        }
        // as in a Windows box: Ctrl+C takes the words along
        if (say != null)
            KeyDown += (_, e) => {
                if (e.Control && e.KeyCode == Keys.C && ActiveControl is not TextBoxBase)
                    try { Clipboard.SetText(say); } catch (System.Runtime.InteropServices.ExternalException) { }
            };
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
                field.Controls.Add(Finder((TextBox)t, label, pick[0], dlls, new(inner - U(76), (h - U(28)) / 2, U(70), U(28))));
            Controls.Add(field);
            boxes.Add(t);
            y += h + U(18);
        }
        var yes = Ui.InkBtn(ok, null, true);
        yes.Click += (_, _) => DialogResult = DialogResult.OK;
        var no = Ui.Btn(cancel ?? "", (_, _) => DialogResult = DialogResult.Cancel);
        foreach (var b in cancel == null ? new[] { yes } : new[] { yes, no }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0);
            b.Size = new(Math.Max(U(b == yes ? 170 : 130), TextRenderer.MeasureText(b.Text, b.Font).Width + U(56)), U(44));
            Controls.Add(b);
        }
        y += U(4);
        if (cancel == null)
            yes.Location = new((wide - yes.Width) / 2, y);
        else {
            no.Location = new((wide - yes.Width - no.Width - U(12)) / 2, y);
            yes.Location = new(no.Right + U(12), y);
        }
        if (!risk && !careful)
            AcceptButton = yes;
        else
            ActiveControl = no;
        ClientSize = new(wide, y + yes.Height + U(26));
        MouseDown += Grab;
        Shown += (_, _) => { if (boxes.Count == 0) return; boxes[0].Focus(); if (boxes[0] is TextBox { Multiline: false } b) b.SelectAll(); };
    }

    readonly int line;
    [System.Runtime.InteropServices.DllImport("uxtheme", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(nint h, string app, string ids);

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
        b.Radius = U(14);
        b.Cursor = Cursors.Hand;
        b.AccessibleName = "Pick: " + label;
        return b;
    }

    // cancel: null when there's nothing to choose
    public static bool Say(IWin32Window o, string head, string words, string ok, string cancel) {
        using var w = new AskWindow(head, ok, Array.Empty<(string, string, string[])>(), say: words, cancel: cancel);
        return w.ShowDialog(o) == DialogResult.OK;
    }

    // asked once, before mods can be in the game: by Set up, or before the first start with mods
    public static bool Risk(IWin32Window o, Settings s) {
        if (s.Warned)
            return true;
        using var w = new AskWindow("Before you play with mods", "I accept the risk",
            Array.Empty<(string, string, string[])>(), new[] {
                "Mods can get your account banned.",
                "Using mods can break the game's rules. A ban can be permanent, and you could lose your character, progress and anything you've paid for.",
                "Windseal doesn't hide mods from anti-cheat. You use them at your own risk." });
        if (w.ShowDialog(o) != DialogResult.OK)
            return false;
        s.Warned = true;
        s.Save();
        return true;
    }

    void Grab(object o, MouseEventArgs e) => Frameless.Drag(this, e);

    protected override CreateParams CreateParams {
        get {
            var p = base.CreateParams;
            p.ClassStyle |= 0x20000;
            return p;
        }
    }   // a soft shadow

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        Frameless.CutCorners(this);
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        Paper(g, ClientRectangle, k, Edge, line);
        if (risk)
            Seal(g, k, Width / 2f, seal, "危");
    }

    // the dark paper in a double gold frame, with a rule under the title; other windows of ours use it too
    public static void Paper(Graphics g, Rectangle all, float k, Color frame, float line) {
        using (var ink = new LinearGradientBrush(new Rectangle(0, 0, all.Width, all.Height + 1), Color.FromArgb(34, 35, 38), Ui.Bg, 90f))
            g.FillRectangle(ink, all);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int cut = (int)(Frameless.Cut * k);
        var r = new RectangleF(1.2f * k, 1.2f * k, all.Width - 2.4f * k, all.Height - 2.4f * k);
        using (var path = PlayButton.Frame(r, cut))
        using (var edge = new Pen(frame, 1.8f * k))
            g.DrawPath(edge, path);
        using (var path = PlayButton.Frame(RectangleF.Inflate(r, -5 * k, -5 * k), cut * .8f))
        using (var thin = new Pen(Color.FromArgb(70, frame), k))
            g.DrawPath(thin, path);
        float mid = all.Width / 2f, half = all.Width * .34f;
        foreach (int side in new[] { -1, 1 }) {
            var a = new PointF(mid + side * 9 * k, line);
            var b = new PointF(mid + side * half, line);
            using var fade = new LinearGradientBrush(new PointF(a.X - side, a.Y), new PointF(b.X + side, b.Y), Ui.Hot, Color.FromArgb(0, Ui.Hot));
            using var pen = new Pen(fade, 1.2f * k);
            g.DrawLine(pen, a, b);
        }
        using var gold = new SolidBrush(Ui.Hot);
        g.FillPolygon(gold, new[] { new PointF(mid - 4 * k, line), new PointF(mid, line - 4 * k), new PointF(mid + 4 * k, line), new PointF(mid, line + 4 * k) });
    }

    // a red seal with one character stamped on it
    public static void Seal(Graphics g, float k, float x, float y, string word) {
        float half = 24 * k;
        var box = new RectangleF(x - half, y - half, half * 2, half * 2);
        using (var path = PlayButton.Frame(box, 7 * k))
        using (var red = new SolidBrush(Ui.Cinnabar))
        using (var rim = new Pen(Ui.Hot, 1.4f * k)) {
            g.FillPath(red, path);
            g.DrawPath(rim, path);
        }
        using var font = new Font("Microsoft YaHei", 19f, FontStyle.Bold);
        TextRenderer.DrawText(g, word, font, Rectangle.Round(box), Ui.Fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    // Windows draws a white edge and button on a drop-down; this paints them dark with a gold arrow
    internal sealed class InkCombo : ComboBox {
        public InkCombo() {
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Ui.Bg;
            ForeColor = Ui.Fg;
        }

        // a dim gold bar on the one that's picked, in place of Windows' blue
        protected override void OnDrawItem(DrawItemEventArgs e) {
            bool on = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using var fill = new SolidBrush(on ? Color.FromArgb(70, 56, 34) : BackColor);
            e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, e.Bounds, ForeColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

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
