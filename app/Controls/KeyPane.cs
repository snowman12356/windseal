using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
namespace WwmTool;

public class KeyPane : Panel {
    readonly FlowLayoutPanel rows = new() {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        BackColor = Ui.Card
    };

    readonly Label shut = new() {
        Text = "✕", ForeColor = Ui.Dim, BackColor = Ui.Card, Cursor = Cursors.Hand,
        TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 11f)
    };

    readonly ToolTip hint = new();
    public string Shown { get; private set; }

    public event Action<ModKey, string> Picked;
    public event Action AddOne, Rename;
    public event Action<Control> More;
    string note, noteFor;

    // a line under the heading after a change; it goes away with the next mod
    public void Note(string dir, string text) {
        noteFor = dir;
        note = text;
    }

    public KeyPane() {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Visible = false;
        Dock = DockStyle.Right;
        BackColor = Ui.Bg;
        Controls.Add(rows);
        Controls.Add(shut);
        shut.BringToFront();
        shut.Click += (_, _) => Shut();
        shut.MouseEnter += (_, _) => shut.ForeColor = Ui.Fg;
        shut.MouseLeave += (_, _) => shut.ForeColor = Ui.Dim;
    }

    int U(float x) => (int)(x * DeviceDpi / 96f);

    public void Shut() {
        if (!Visible)
            return;
        Visible = false;
        Shown = null;
    }

    protected override void OnLayout(LayoutEventArgs e) {
        Padding = new(U(28), U(16), U(10), U(16));
        base.OnLayout(e);
        shut.Bounds = new(Width - U(42), U(12), U(28), U(28));
    }

    public void Show(Mod m, List<ModKey> keys) {
        Shown = m.Dir;
        rows.SuspendLayout();
        while (rows.Controls.Count > 0)
            rows.Controls[0].Dispose();
        int w = Width - U(28) - U(10) - SystemInformation.VerticalScrollBarWidth - U(2);
        Label Line(string t, Font f, Color c, int below, int cut = 0) {
            var l = new Label {
                Text = t, Font = f, ForeColor = c, AutoSize = true, UseMnemonic = false, MaximumSize = new(w - cut, 0),
                Margin = new(0, 0, 0, U(below))
            };
            rows.Controls.Add(l);
            return l;
        }
        var name = Line(m.Name, new Font(Ui.Serif, 15f), Ui.Hot, 2, U(56));
        void Click(object o, EventArgs e) => BeginInvoke(() => Rename?.Invoke());
        var both = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new(0), BackColor = Ui.Card };
        rows.Controls.Remove(name);
        both.Controls.Add(name);
        var pencil = new Label {
            Name = "pencil", Text = "\uE70F", Font = new Font("Segoe MDL2 Assets", 10.5f), ForeColor = Ui.Dim, AutoSize = true,
            Cursor = Cursors.Hand, Margin = new(U(4), U(6), 0, 0), AccessibleName = "Rename"
        };
        both.Controls.Add(pencil);
        rows.Controls.Add(both);
        name.Cursor = Cursors.Hand;
        name.Click += Click;
        pencil.Click += Click;
        hint.SetToolTip(name, "Rename (F2)");
        hint.SetToolTip(pencil, "Rename (F2)");
        pencil.MouseEnter += (_, _) => pencil.ForeColor = Ui.Hot;
        pencil.MouseLeave += (_, _) => pencil.ForeColor = Ui.Dim;
        both.Margin = new(0, 0, 0, U(14));
        if (noteFor != m.Dir)
            note = null;
        if (note != null)
            Line(note, new Font("Segoe UI", 9.5f), Ui.Good, 12);
        AddPicture(m, w);
        if (keys.Count == 0) {
            Line("No keys", new Font("Segoe UI", 10f), Ui.Dim, 12);
            rows.Controls.Add(Ui.Btn("Add an on/off key…", (_, _) => BeginInvoke(() => AddOne?.Invoke())));
        } else {
            if (!m.On)
                Line("Mod is off", new Font("Segoe UI", 9.5f), Ui.Bad, 10);
            foreach (var k in keys) {
                var row = new KeyRow(k, w) { Margin = new(0, 0, 0, U(12)) };
                row.Picked += raw => BeginInvoke(() => Picked?.Invoke(k, raw));
                rows.Controls.Add(row);
            }
        }
        var more = Ui.Btn("More  ▾", null);
        more.Margin = new(0, U(6), 0, 0);
        more.Click += (_, _) => More?.Invoke(more);
        rows.Controls.Add(more);
        rows.ResumeLayout();
        Visible = true;
    }

    // the mod's screenshot: the first PNG or JPEG in its folder, the top folder before the ones inside it. A click opens it full size
    void AddPicture(Mod m, int w) {
        string[] files;
        try {
            files = Directory.GetFiles(m.Dir, "*", SearchOption.AllDirectories);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var f in files.Where(IsPreview).OrderBy(f => Path.GetRelativePath(m.Dir, f).Count(c => c == Path.DirectorySeparatorChar))
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)) {
            if (Small(f, w, U(240)) is not { } image)
                continue;
            var box = new PictureBox {
                Image = image, Size = image.Size, Margin = new((w - image.Width) / 2, 0, 0, U(14)), Cursor = Cursors.Hand,
                AccessibleName = "Picture of " + m.Name
            };
            box.Disposed += (_, _) => image.Dispose();
            box.Click += (_, _) => {
                try {
                    Shell.Open(f);
                } catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) {
                    Log.Told(e);
                    MessageBox.Show(FindForm(), Plain.Words(e), "Windseal");
                }
            };
            hint.SetToolTip(box, Path.GetFileName(f));
            rows.Controls.Add(box);
            return;
        }
    }

    // an _alpha picture is only the see-through part of another one
    static bool IsPreview(string f) =>
        Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg"
            && !Path.GetFileNameWithoutExtension(f).EndsWith("_alpha", StringComparison.OrdinalIgnoreCase);

    // a copy no bigger than the space for it, so the file itself is never held open
    static Bitmap Small(string file, int w, int h) {
        try {
            using var all = new MemoryStream(File.ReadAllBytes(file));
            using var i = Image.FromStream(all);
            float k = Math.Min(1, Math.Min((float)w / i.Width, (float)h / i.Height));
            var b = new Bitmap(Math.Max(1, (int)(i.Width * k)), Math.Max(1, (int)(i.Height * k)));
            using var g = Graphics.FromImage(b);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(i, 0, 0, b.Width, b.Height);
            return b;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException or ExternalException) { return null; }
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        var g = e.Graphics;
        float k = DeviceDpi / 96f;
        g.Clear(Ui.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(13 * k, k, Width - 15 * k, Height - 3 * k);
        if (r.Width < 30 || r.Height < 30)
            return;
        using var path = PlayButton.Frame(r, 10 * k);
        using var fill = new SolidBrush(Ui.Card);
        using var edge = new Pen(Color.FromArgb(200, Ui.Hot), 1.3f * k);
        g.FillPath(fill, path);
        g.DrawPath(edge, path);
    }
}
