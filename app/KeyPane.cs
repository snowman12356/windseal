using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace WwmTool;

public record ModKey(string Press, string Title, string How, string File, int Line, string Raw);

public static class ModKeys {
    public static List<ModKey> Read(Settings s, Mod m) {
        var all = new List<ModKey>();
        List<Choice> saved;
        try {
            saved = Presets.Read(s, m);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { saved = new(); }
        foreach (var f in m.Inis) {
            string[] l;
            try {
                l = IniText.Lines(f);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            string sec = null, type = "";
            var press = new List<(string nice, string raw, int line)>();
            int at = 0;
            var vars = new List<(string name, string[] values)>();
            void End() {
                if (sec != null && press.Count > 0) {
                    var title = Presets.Title(sec, m.Name, vars.Count > 0 ? vars[0].name : "Key").Trim();
                    if (title == "")
                        title = "Key";
                    title = char.ToUpper(title[0]) + title[1..];
                    var values = vars.Count > 0 ? vars[0].values : Array.Empty<string>();
                    var set = saved.FirstOrDefault(c => vars.Any(v => c.UserName.EndsWith("\\" + v.name, StringComparison.OrdinalIgnoreCase)
                        && c.Values.SequenceEqual(v.values)));
                    var now = set == null ? null : Presets.Current(s, set);
                    bool two = values.Length == 2 && values.Contains("0") && values.Contains("1");
                    var how = type switch {
                        "hold" => "Hold",
                        "toggle" => "On / off",
                        "cycle" when two => "On / off" + (now == null ? "" : now == "0" ? " (now off)" : " (now on)"),
                        "cycle" when values.Length > 1 => string.Join(" / ", values) + (now == null ? "" : " (now " + now + ")"),
                        _ => "Press"
                    };
                    for (int i = 0; i < press.Count; i++)
                        all.Add(new ModKey(press[i].nice, title, i == 0 ? how : "Same as above", f, press[i].line, press[i].raw));
                }
                sec = null;
                type = "";
                press.Clear();
                vars.Clear();
            }
            foreach (var raw in l) {
                at++;
                var t = raw.Trim();
                if (t == "" || t.StartsWith(';'))
                    continue;
                if (t.StartsWith('[')) {
                    End();
                    if (t.StartsWith("[Key", StringComparison.OrdinalIgnoreCase))
                        sec = t.Trim('[', ']')[3..];
                    continue;
                }
                var i = t.IndexOf('=');
                if (sec == null || i < 1)
                    continue;
                var k = t[..i].Trim();
                var v = t[(i + 1)..].Trim();
                if (v == "")
                    continue;
                if (k.Equals("key", StringComparison.OrdinalIgnoreCase)) {
                    if (Mods.Nice(v) is { Length: > 0 } n)
                        press.Add((n, v, at));
                } else if (k.Equals("type", StringComparison.OrdinalIgnoreCase))
                    type = v.ToLowerInvariant();
                else if (k.StartsWith('$'))
                    vars.Add((k[1..], v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
            }
            End();
        }
        return all;
    }

    // changes that one line and nothing else; the file as it was goes to Ini history
    public static void Change(Mod m, ModKey k, string raw) {
        Mods.Ready();
        var text = IniText.Read(k.File);
        var l = text.Split('\n');
        int i = k.Line - 1;
        var x = i < l.Length ? Regex.Match(l[i], @"^(\s*key\s*=\s*)(.*?)(\s*)$", RegexOptions.IgnoreCase) : Match.Empty;
        if (!x.Success || x.Groups[2].Value != k.Raw)
            throw new Exception("The mod's .ini has changed since this list was made. Click the mod again, then try once more.");
        File.Copy(k.File, IniText.NewCopy(m, k.File), true);
        l[i] = x.Groups[1].Value + raw + x.Groups[3].Value;
        IniText.Write(k.File, string.Join("\n", l));
    }
}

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
        foreach (var f in files.Where(IsPicture).OrderBy(f => Path.GetRelativePath(m.Dir, f).Count(c => c == Path.DirectorySeparatorChar))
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
                    Ui.Open(f);
                } catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { MessageBox.Show(FindForm(), e.Message, "Windseal"); }
            };
            hint.SetToolTip(box, Path.GetFileName(f));
            rows.Controls.Add(box);
            return;
        }
    }

    // an _alpha picture is only the see-through part of another one
    static bool IsPicture(string f) =>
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

// a key drawn like a keyboard key, with what it does under it
public class KeyRow : Control {
    readonly ModKey key;

    readonly Font cap = new("Segoe UI Semibold", 10.5f), title = new("Segoe UI Semibold", 10.5f),
        small = new("Segoe UI", 9.5f);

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

    Rectangle Words => Beside ? new(CapW + (int)(12 * K), 0, Width - CapW - (int)(12 * K), 9999)
        : new(0, CapH + (int)(5 * K), Width, 9999);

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

public partial class MainForm {
    readonly KeyPane pane = new();

    // opens on a click; while it's open it follows whichever mod is selected
    void ShowKeys(bool open) {
        if (!open && !pane.Visible)
            return;
        if (mg.CurrentRow?.Tag is Mod m)
            pane.Show(m, ModKeys.Read(s, m));
        else
            pane.Shut();
    }

    async Task ChangeKey(ModKey k, string raw) {
        var m = mods.FirstOrDefault(x => x.Dir.Equals(pane.Shown, StringComparison.OrdinalIgnoreCase));
        if (m == null)
            return;
        var press = Mods.Nice(raw);
        var used = mods.Where(o => o.On && o != m && o.RawKeys.Contains(press, StringComparer.OrdinalIgnoreCase)).Select(o => "\"" + o.Name + "\"").ToList();
        if (ModKeys.Read(s, m).Any(x => (x.File != k.File || x.Line != k.Line) && x.Press.Equals(press, StringComparison.OrdinalIgnoreCase)))
            used.Insert(0, "another setting of this mod");
        if (used.Count > 0 && !Ask(press + " is already used by " + string.Join(" and ", used) + ". Use it anyway?"))
            return;
        await Work(() => ModKeys.Change(m, k, raw));
        await Reload();
        pane.Note(m.Dir, "Saved" + (KeyNames.Common(raw) ? ". The game may use " + press + " too." : ""));
        LoadMods(m.Dir);
    }
}
