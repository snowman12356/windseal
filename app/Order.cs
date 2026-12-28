using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
namespace WwmTool;

// The order mods load in. The loader runs everything that matches a mesh by match_priority and then by folder name, and
// the last one wins. The list in My mods is that order. A priority is written into a mod only where two mods that are on
// change the same mesh and the loader would otherwise take them the wrong way round; it's taken out again when it isn't needed.
public static class Order {
    const string Mark = "; load order, set by ", Sign = Mark + "Windseal";   // Mark alone also finds lines written under the tool's old name

    static readonly Regex Head = new(@"^\s*\[([^\]]+)\]"), Hash = new(@"^\s*hash\s*=\s*([0-9a-fA-F]{8})\s*$", RegexOptions.IgnoreCase),
        Pri = new(@"^\s*match_priority\s*=\s*(-?\d+)\s*$", RegexOptions.IgnoreCase), Space = new(@"^\s*namespace\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);

    public static string Key(string group, string name) => group == "" ? name : group + "\\" + name;
    public static string Key(Mod m) => Key(m.Group, m.Name);

    // the saved order first; mods it doesn't know come after, the way the loader sorts them by itself
    public static List<Mod> Sort(Settings s, List<Mod> l) {
        var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in s.Order)
            at.TryAdd(k, at.Count);
        return l.OrderBy(m => at.GetValueOrDefault(Key(m), int.MaxValue)).ThenBy(Key, StringComparer.Ordinal).ToList();
    }

    public static void Move(Settings s, Mod m, int to) {
        Mods.Ready();
        var l = Mods.List(s);
        int from = l.FindIndex(x => x.Dir.Equals(m.Dir, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
            throw new Exception("That mod isn't there any more.");
        to = Math.Clamp(to, 0, l.Count - 1);
        if (to == from)
            return;
        var x = l[from];
        l.RemoveAt(from);
        l.Insert(to, x);
        s.Order = l.Select(Key).ToList();
        s.Save();
        Apply(s);
    }

    public static void Renamed(Settings s, string from, string to) {
        int i = s.Order.FindIndex(k => k.Equals(from, StringComparison.OrdinalIgnoreCase));
        if (i < 0 || from == to)
            return;
        s.Order.RemoveAll(k => k.Equals(to, StringComparison.OrdinalIgnoreCase) && !k.Equals(from, StringComparison.OrdinalIgnoreCase));
        i = s.Order.FindIndex(k => k.Equals(from, StringComparison.OrdinalIgnoreCase));
        s.Order[i] = to;
        s.Save();
    }

    public static void Gone(Settings s, string key) => s.Order.RemoveAll(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));

    // the file as its maker wrote it
    public static string Strip(string text) {
        if (!text.Contains(Mark))
            return text;
        var o = new List<string>();
        var l = text.Split('\n');
        for (int i = 0; i < l.Length; i++) {
            if (!l[i].TrimStart().StartsWith(Mark)) {
                o.Add(l[i]);
                continue;
            }
            var was = Regex.Match(l[i], @"\(was (-?\d+)\)");
            if (i + 1 < l.Length && Pri.IsMatch(l[i + 1].TrimEnd('\r'))) {
                i++;
                if (was.Success)
                    o.Add("match_priority = " + was.Groups[1].Value + (l[i].EndsWith('\r') ? "\r" : ""));
            }
        }
        return string.Join("\n", o);
    }

    class Part {
        public uint Mesh;
        public int Line, PriLine = -1, Own;
        public string Space;
    }

    class File1 {
        public string Path, Raw;
        public string[] Lines;
        public List<Part> Parts = new();
    }

    static List<File1> Files(Settings s, Mod m) {
        var r = new List<File1>();
        foreach (var f in m.Inis) {
            var raw = IniText.Read(f);
            var file = new File1 { Path = f, Raw = raw, Lines = Strip(raw).Split('\n') };
            string space = null;
            bool first = true;
            Part p = null;
            bool tex = false;
            int pri = -1, own = 0;
            var name = string.Join("\\", Path.GetRelativePath(s.ModsDir, f).Split('\\').Select(Mods.Bare));
            void End() {
                if (p != null) {
                    p.PriLine = pri;
                    p.Own = own;
                    file.Parts.Add(p);
                }
                p = null;
                pri = -1;
                own = 0;
            }
            for (int i = 0; i < file.Lines.Length; i++) {
                var t = file.Lines[i].TrimEnd('\r');
                if (t.TrimStart().StartsWith(';'))
                    continue;
                var h = Head.Match(t);
                if (h.Success) {
                    End();
                    first = false;
                    tex = Regex.IsMatch(h.Groups[1].Value, "^TextureOverride", RegexOptions.IgnoreCase);
                    continue;
                }
                if (first && Space.Match(t) is { Success: true } q)
                    space = q.Groups[1].Value;
                if (!tex)
                    continue;
                if (p == null && Hash.Match(t) is { Success: true } x)
                    p = new Part { Mesh = Convert.ToUInt32(x.Groups[1].Value, 16), Line = i, Space = space ?? name };
                if (Pri.Match(t) is { Success: true } y && int.TryParse(y.Groups[1].Value, out var v)) {
                    pri = i;
                    own = v;
                }
            }
            End();
            r.Add(file);
        }
        return r;
    }

    // makes the files agree with the list; returns how many files changed
    public static int Apply(Settings s) {
        var all = Mods.List(s);
        var on = all.Where(m => m.On).Select(m => (m, at: all.IndexOf(m) + 1, files: Files(s, m))).ToList();
        int changed = 0;
        // meshes where the loader's own order differs from the list
        var wrong = new HashSet<uint>();
        foreach (var g in on.SelectMany(x => x.files.SelectMany(f => f.Parts).Select(p => (x.at, p))).Where(x => x.p.Mesh != 0).GroupBy(x => x.p.Mesh)) {
            var by = g.GroupBy(x => x.at).OrderBy(x => x.Key).Select(x => x.Select(y => y.p).ToList()).ToList();
            static int Compare(Part a, Part b) => a.Own != b.Own ? a.Own.CompareTo(b.Own) : string.CompareOrdinal(a.Space, b.Space);
            for (int i = 1; i < by.Count; i++)
                if (by[i - 1].Any(a => by[i].Any(b => Compare(a, b) >= 0))) {
                    wrong.Add(g.Key);
                    break;
                }
        }
        foreach (var (m, at, files) in on)
            foreach (var f in files) {
                var l = f.Lines.ToList();
                bool cr = f.Raw.Contains("\r\n");
                string end = cr ? "\r" : "";
                foreach (var p in f.Parts.Where(p => wrong.Contains(p.Mesh)).OrderByDescending(p => Math.Max(p.Line, p.PriLine))) {
                    var sign = Sign + (p.PriLine >= 0 ? " (was " + p.Own + ")" : "") + end;
                    var line = "match_priority = " + (at * 1000 + Math.Clamp(p.Own, -499, 499)) + end;
                    if (p.PriLine >= 0) {
                        l[p.PriLine] = line;
                        l.Insert(p.PriLine, sign);
                    } else if (p.Line == l.Count - 1) {
                        l[p.Line] = l[p.Line].TrimEnd('\r') + end;
                        l.Add(sign);
                        l.Add(line.TrimEnd('\r'));
                    } else {
                        l.Insert(p.Line + 1, line);
                        l.Insert(p.Line + 1, sign);
                    }
                }
                var text = string.Join("\n", l);
                if (text == f.Raw)
                    continue;
                IniText.Keep(m, f.Path);
                IniText.Write(f.Path, text);
                changed++;
            }
        // mods that are off go back to how their maker wrote them
        foreach (var m in all.Where(m => !m.On))
            foreach (var f in m.Inis) {
                var raw = IniText.Read(f);
                var t = Strip(raw);
                if (t != raw) {
                    IniText.Keep(m, f);
                    IniText.Write(f, t);
                    changed++;
                }
            }
        return changed;
    }
}

// A list whose lines can be dragged up and down, once something listens to Moved.
public class OrderGrid : DataGridView {
    public event Action<int, int> Moved;
    public event Action<int> Nudged;
    public Func<int, bool> CanDrag = _ => true;
    public Func<int, string> Held = _ => "";
    int from = -1, line = -1;
    bool dragging;

    Point start,
        mouse;

    readonly System.Windows.Forms.Timer edge = new() { Interval = 90 };
    public bool Dragging => dragging;

    public OrderGrid() {
        edge.Tick += (_,
            _) => {
                if (!dragging
                || RowCount == 0)
                    return;
                var p = PointToClient(Cursor.Position);
                int f = FirstDisplayedScrollingRowIndex;
                if (p.Y < ColumnHeadersHeight + 14
                && f > 0)
                    FirstDisplayedScrollingRowIndex = f - 1;
                else if (p.Y > Height - 14
                && f + DisplayedRowCount(false) < RowCount)
                    FirstDisplayedScrollingRowIndex = f
                + 1;
                else
                    return;
                mouse = p;
                Aim(p.Y);
                Invalidate();
            };
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        from = -1;
        if (Moved == null || e.Button != MouseButtons.Left || e.Clicks > 1)
            return;
        var h = HitTest(e.X, e.Y);
        if (h.RowIndex >= 0 && h.ColumnIndex >= 0 && CanDrag(h.ColumnIndex)) {
            from = h.RowIndex;
            start = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        if (from >= 0 && e.Button == MouseButtons.Left) {
            if (!dragging && Math.Abs(e.Y - start.Y) >= SystemInformation.DragSize.Height) {
                dragging = true;
                Cursor = Cursors.SizeNS;
                edge.Start();
            }
            if (dragging) {
                mouse = e.Location;
                Aim(e.Y);
                Invalidate();
            }
            return;
        }
        base.OnMouseMove(e);
    }

    // where the mod would land: the gap nearest to the mouse
    void Aim(int y) {
        int to = RowCount;
        for (int i = Math.Max(0, FirstDisplayedScrollingRowIndex); i < RowCount; i++) {
            var r = GetRowDisplayRectangle(i, false);
            if (r.Height == 0) {
                to = i;
                break;
            }
            if (y < r.Y + r.Height / 2) {
                to = i;
                break;
            }
        }
        if (to != line) {
            line = to;
            Invalidate();
        }
    }

    void Stop() {
        dragging = false;
        from = line = -1;
        edge.Stop();
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        bool was = dragging;
        int a = from, b = line;
        Stop();
        base.OnMouseUp(e);
        if (was && b >= 0) {
            int to = b > a ? b - 1 : b;
            if (to != a)
                Moved?.Invoke(a, to);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if (dragging && !Capture)
            Stop();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k) {
        if (dragging && k == Keys.Escape) {
            Stop();
            return true;
        }
        if (Moved != null && CurrentRow != null && k is (Keys.Alt | Keys.Up) or (Keys.Alt | Keys.Down)) {
            Nudged?.Invoke(k == (Keys.Alt | Keys.Up) ? -1 : 1);
            return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (!dragging || line < 0)
            return;
        float k = DeviceDpi / 96f;
        int y = line < RowCount && GetRowDisplayRectangle(line, false) is { Height: > 0 } r ? r.Top
            : GetRowDisplayRectangle(Math.Min(line, RowCount) - 1, false).Bottom;
        y = Math.Clamp(y, ColumnHeadersHeight, Height - 2);
        if (from < RowCount) {
            var q = GetRowDisplayRectangle(from, true);
            using var veil = new SolidBrush(Color.FromArgb(150, Ui.Bg));
            e.Graphics.FillRectangle(veil, q);
        }
        using var pen = new Pen(Ui.Hot, 3 * k);
        e.Graphics.DrawLine(pen, 6 * k, y, Width - 6 * k, y);
        using var dot = new SolidBrush(Ui.Hot);
        e.Graphics.FillPolygon(dot, new[] { new PointF(0, y - 6 * k), new PointF(9 * k, y), new PointF(0, y + 6 * k) });
        Bar(e.Graphics, k);
    }

    // the mod in hand: a bar that hangs on the mouse, with the number it would get if dropped here
    void Bar(Graphics g, float k) {
        if (from >= RowCount)
            return;
        int place = (line > from ? line - 1 : line) + 1;
        using var font = new Font("Segoe UI Semibold", 11f);
        using var digits = new Font("Segoe UI Semibold", 12.5f);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        var name = Held(from);
        int h = (int)(42 * k), left = (int)(58 * k),
            w = Math.Min(Math.Clamp(TextRenderer.MeasureText(g, name, font, Size.Empty, flags).Width + left + (int)(30 * k), (int)(260 * k), (int)(520 * k)),
                Width - 4);
        int x = Math.Clamp(mouse.X - (int)(26 * k), 2, Math.Max(2, Width - w - 2)), y = Math.Clamp(mouse.Y - h / 2, 2, Math.Max(2, Height - h - 2));
        var was = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(x, y, w, h);
        for (int i = 3; i > 0; i--)
            using (var path = PlayButton.Frame(RectangleF.Inflate(new(r.X + 2 * k, r.Y + 4 * k, r.Width, r.Height), i * 1.5f * k, i * 1.5f * k), 9 * k))
            using (var shade = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
                g.FillPath(shade, path);
        using (var path = PlayButton.Frame(r, 9 * k))
        using (var fill = new LinearGradientBrush(r, Color.FromArgb(150, 44, 34), Color.FromArgb(92, 26, 22), 90f))
        using (var edge = new Pen(Ui.Hot, 1.6f * k)) {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
        }
        using (var dots = new SolidBrush(Color.FromArgb(170, Ui.Hot)))
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 3; b++)
                    g.FillEllipse(dots, x + (12 + 5 * a) * k, y + h / 2f + (6 * b - 7.2f) * k, 2.4f * k, 2.4f * k);
        TextRenderer.DrawText(g, place.ToString(), digits, new Rectangle(x + (int)(26 * k), y, left - (int)(26 * k), h), Ui.Hot, flags);
        TextRenderer.DrawText(g, name, font, new Rectangle(x + left, y, w - left - (int)(14 * k), h), Color.FromArgb(255, 240, 212), flags);
        g.SmoothingMode = was;
    }

    protected override void Dispose(bool d) {
        if (d)
            edge.Dispose();
        base.Dispose(d);
    }
}
