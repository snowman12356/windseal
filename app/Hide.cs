using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
namespace WwmTool;

// Hiding a whole thing, or some pieces of it. The pieces go by blanking their triangles in a copy of the index buffer: every draw
// keeps its own range, so this also works where the loader can't tell a mesh's parts apart
public static class Hiding {
    // Of: which piece the triangle that starts at this index belongs to, -1 for none. Part: which part of the mesh a piece is in
    public class Thing {
        public GameMesh M;
        public int[] Of;
        public List<int> Part = new();
        public int Pieces => Part.Count;
    }

    // a part is a stretch the game draws by itself; a piece is what hangs together inside a part
    public static Thing Split(GameMesh m) {
        var t = new Thing { M = m, Of = new int[m.Index.Length] };
        Array.Fill(t.Of, -1);
        var weld = new Dictionary<Vector3, int>();
        var at = new int[m.Count];
        for (int v = 0; v < m.Count; v++) {
            var p = m.Pos(v);
            if (!weld.TryGetValue(p, out at[v]))
                weld[p] = at[v] = weld.Count;
        }
        var up = new int[weld.Count];
        int Top(int x) {
            while (up[x] != x)
                x = up[x] = up[up[x]];
            return x;
        }
        int part = 0;
        foreach (var (from, to) in Stretches(m)) {
            for (int i = 0; i < up.Length; i++)
                up[i] = i;
            bool Real(int i) => m.Index[i] < m.Count && m.Index[i + 1] < m.Count && m.Index[i + 2] < m.Count;
            for (int i = from; i + 2 < to; i += 3)
                if (Real(i)) {
                    int a = Top(at[m.Index[i]]);
                    up[Top(at[m.Index[i + 1]])] = a;
                    up[Top(at[m.Index[i + 2]])] = Top(a);
                }
            var piece = new Dictionary<int, int>();
            for (int i = from; i + 2 < to; i += 3)
                if (Real(i)) {
                    int r = Top(at[m.Index[i]]);
                    if (!piece.TryGetValue(r, out var n)) {
                        piece[r] = n = t.Pieces;
                        t.Part.Add(part);
                    }
                    t.Of[i] = n;
                }
            part++;
        }
        return t;
    }

    // some draws cover the whole mesh and others only a part of it, so cut at every start and end
    static IEnumerable<(int from, int to)> Stretches(GameMesh m) {
        foreach (var g in m.Ranges) {
            var cuts = new SortedSet<int> { g.First, g.First + g.Count / 3 * 3 };
            foreach (var r in m.AllRanges)
                foreach (int c in new[] { r.First, r.First + r.Count })
                    if (c > g.First && c < g.First + g.Count / 3 * 3 && (c - g.First) % 3 == 0)
                        cuts.Add(c);
            var l = cuts.ToList();
            for (int i = 0; i + 1 < l.Count; i++)
                yield return (l[i], l[i + 1]);
        }
    }

    // what's hidden is kept with the set: mesh ID → piece numbers
    static string Note(string set) => Path.Combine(set, "hidden.json");

    public static Dictionary<string, HashSet<int>> Load(string set) {
        try {
            if (set != null && File.Exists(Note(set)))
                return JsonSerializer.Deserialize<Dictionary<string,
                    HashSet<int>>>(File.ReadAllText(Note(set)))?.Where(x => x.Value is { Count: > 0 }).ToDictionary(x => x.Key, x => x.Value) ?? new();
        } catch (Exception e) when (e is JsonException or IOException) { Log.Once("Couldn't read the hidden parts of " + set, e); }
        return new();
    }

    public static void Save(string set, Dictionary<string, HashSet<int>> l) {
        if (l.Values.All(x => x.Count == 0))
            File.Delete(Note(set));
        else
            SafeFile.Write(Note(set), JsonSerializer.Serialize(l.Where(x => x.Value.Count > 0).ToDictionary(x => x.Key, x => x.Value.Order())));
    }

    // returns the ini lines and writes the new index buffer; tex = the lines that swap its pictures
    public static (string over, string res) Build(Thing t, HashSet<int> gone, string tex, string dir, string id) {
        if (Enumerable.Range(0, t.Pieces).All(gone.Contains))
            return ("handling = skip\n", "");
        var ib = new uint[t.M.Index.Length];
        for (int i = 0; i < ib.Length; i++)
            ib[i] = t.M.Index[i] - (uint)t.M.Base;
        for (int i = 0; i + 2 < ib.Length; i++)
            if (t.Of[i] >= 0 && gone.Contains(t.Of[i]))
                ib[i + 1] = ib[i + 2] = ib[i];   // three times the same point draws nothing
        var f = t.M.Id + "_kept.ib";
        File.WriteAllBytes(Path.Combine(dir, f), MemoryMarshal.AsBytes(ib.AsSpan()).ToArray());
        return ("handling = skip\n" + tex + "ib = Resource_" + id + "_kept\ndraw = from_caller\n",
            "\n[Resource_" + id + "_kept]\ntype = Buffer\nformat = DXGI_FORMAT_R32_UINT\nfilename = " + f + "\n");
    }

    public static string Make(Settings s, string name, List<uint> l) {
        Mods.Ready();
        name = Mods.Clean(name);
        Free(s, l);
        var id = Mods.Id(name);
        var ini = new StringBuilder("; made with Windseal\n");
        foreach (var m in l) {
            var x = m.ToString("x8");
            ini.Append("\n" + (s.Names.TryGetValue(x, out var n) ? "; " + n + "\n" : "") + "[TextureOverride_" + (l.Count == 1 ? id : id + "_" + x) + "]\nhash = "
                + x + "\nhandling = skip\n");
        }
        var tmp = Directory.CreateTempSubdirectory("wwmhide").FullName;
        try {
            var src = Path.Combine(tmp, name);
            Directory.CreateDirectory(src);
            IniText.Write(Path.Combine(src, id + ".ini"), ini.ToString());
            return Mods.Install(s, src, "").names.Single();
        } finally { SafeFile.Remove(tmp); }
    }

    public static void Free(Settings s, IEnumerable<uint> l) {
        var on = Mods.List(s).Where(m => m.On).ToList();
        foreach (var m in l)
            if (on.FirstOrDefault(o => o.Meshes.Contains(m)) is { } use)
                throw new Exception("\"" + use.Name + "\" already changes " + s.Label(m) + ", and two mods on one mesh clash. Turn that one off in My mods first.");
    }
}

// The thing itself, to turn around and click on. Striped is what was clicked: red when it will be hidden, gold when whole things are picked
public class PartView : Control {
    class Item {
        public Hiding.Thing T;
        public Vector3[] P;
        public Vector2[] Uv;
        public byte[] Tex;
        public int Tw, Th, First;
    }

    readonly List<Item> items = new();

    readonly List<(string id, int piece,
        int part)> all = new();

    public readonly HashSet<int> Gone = new();
    public event Action Changed;
    int[] ids = Array.Empty<int>();
    byte[] rgb = Array.Empty<byte>();
    Bitmap shown;

    float yaw = .45f, pitch = .12f, zoom = 1,
        size = 1;

    Vector3 mid;
    int over = -1;
    Point down;
    bool dragging, pressed;
    bool small, without;
    readonly bool pick;

    public bool Small {
        get => small; set {
            small = value;
            Tint();
        }
    }

    public bool Without {
        get => without; set {
            without = value;
            Redraw();
        }
    }

    public int Parts => all.Select(x => x.part).Distinct().Count();
    public int Pieces => all.Count;
    // how many things to click are hidden, counted the way they're picked now
    public int Hidden => small ? Gone.Count : Gone.Select(x => all[x].part).Distinct().Count();

    public PartView(IEnumerable<(Hiding.Thing t, string png)> things, Dictionary<string, HashSet<int>> gone,
        List<Matrix4x4> at = null) {   // at: whole things are picked, and where each of them stands
        pick = at != null;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        BackColor = Ui.Bg;
        Cursor = Cursors.Hand;
        int part = 0;
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var (t, png) in things) {
            var i = new Item { T = t, First = all.Count, P = Enumerable.Range(0, t.M.Count).Select(t.M.Pos).ToArray() };
            if (pick)
                for (int v = 0; v < i.P.Length; v++)
                    i.P[v] = Vector3.Transform(i.P[v], at[items.Count]);
            items.Add(i);
            if (png != null && t.M.El("TEXCOORD") != null)
                try {
                    i.Tex = Library.Pixels(png, out i.Tw, out i.Th);
                    i.Uv = Enumerable.Range(0, t.M.Count).Select(v => t.M.Uv(v, 0)).ToArray();
                } catch (Exception e) when (e is ArgumentException or IOException or ExternalException) { i.Tex = null; }
            for (int k = 0; k < t.Pieces; k++) {
                if (gone.TryGetValue(t.M.Id, out var g) && g.Contains(k))
                    Gone.Add(all.Count);
                all.Add((t.M.Id, k, part + (pick ? 0 : t.Part[k])));
            }
            part += t.Pieces == 0 ? 0 : pick ? 1 : t.Part[^1] + 1;
            for (int k = 0; k + 2 < t.Of.Length; k++)
                if (t.Of[k] >= 0)
                    for (int c = 0; c < 3; c++) {
                        var p = i.P[t.M.Index[k + c]];
                        if (float.IsFinite(p.LengthSquared())) {
                            lo = Vector3.Min(lo, p);
                            hi = Vector3.Max(hi, p);
                        }
                    }
        }
        if (all.Count > 0) {
            mid = (lo + hi) / 2;
            var d = hi - lo;
            size = Math.Max(Math.Max(d.X, Math.Max(d.Y, d.Z)) * 1.12f, 1e-6f);
        }
    }

    public Dictionary<string, HashSet<int>> Result() => Gone.GroupBy(x => all[x].id).ToDictionary(g => g.Key, g => g.Select(x => all[x].piece).ToHashSet());

    public void Toggle(int piece) {
        var l = Together(piece);
        if (l.All(Gone.Contains))
            Gone.ExceptWith(l);
        else
            Gone.UnionWith(l);
        if (without)
            Redraw();
        else
            Tint();
        Changed?.Invoke();
    }

    public void Clear() {
        Gone.Clear();
        Redraw();
        Changed?.Invoke();
    }

    List<int> Together(int x) => small ? new() { x } : Enumerable.Range(0, all.Count).Where(k => all[k].part == all[x].part).ToList();
    public int At(Point p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height && ids.Length == Width * Height ? ids[p.Y * Width + p.X] : -1;

    void Redraw() {
        int w = Width, h = Height;
        if (w < 8 || h < 8)
            return;
        ids = new int[w * h];
        Array.Fill(ids, -1);
        rgb = new byte[w * h * 3];
        var depth = new float[w * h];
        Array.Fill(depth, float.MinValue);
        var turn = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);
        float k = Math.Min(w, h) * .98f / size * zoom;
        var light = Vector3.Normalize(new(.35f, .55f, 1));
        foreach (var i in items) {
            var s = new Vector3[i.P.Length];
            for (int v = 0; v < s.Length; v++) {
                var p = Vector3.Transform(i.P[v] - mid, turn);
                s[v] = new(p.X * k + w / 2f, h / 2f - p.Y * k, p.Z * k);
            }
            var x = i.T.M.Index;
            for (int q = 0; q + 2 < x.Length; q++) {
                int of = i.T.Of[q];
                if (of < 0)
                    continue;
                int id = i.First + of;
                if (without && Gone.Contains(id))
                    continue;
                Vector3 A = s[x[q]], B = s[x[q + 1]], C = s[x[q + 2]];
                float area = (B.X - A.X) * (C.Y - A.Y) - (C.X - A.X) * (B.Y - A.Y);
                if (!(Math.Abs(area) > 1e-9f))
                    continue;
                var no = Vector3.Cross(B - A, C - A);
                no.Y = -no.Y;
                float len = no.Length(), lit = len > 0 ? .38f + .72f * Math.Abs(Vector3.Dot(no / len, light)) : .6f;
                int x0 = Math.Max(0, (int)Math.Min(A.X, Math.Min(B.X, C.X))), x1 = Math.Min(w - 1, (int)Math.Max(A.X, Math.Max(B.X, C.X)) + 1),
                    y0 = Math.Max(0, (int)Math.Min(A.Y, Math.Min(B.Y, C.Y))), y1 = Math.Min(h - 1, (int)Math.Max(A.Y, Math.Max(B.Y, C.Y)) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int z = x0; z <= x1; z++) {
                        float fx = z + .5f, fy = y + .5f, wa = ((B.X - fx) * (C.Y - fy) - (C.X - fx) * (B.Y - fy)) / area,
                            wb = ((C.X - fx) * (A.Y - fy) - (A.X - fx) * (C.Y - fy)) / area, wc = 1 - wa - wb;
                        if (wa < 0 || wb < 0 || wc < 0)
                            continue;
                        float d = wa * A.Z + wb * B.Z + wc * C.Z;
                        int at = y * w + z;
                        if (d <= depth[at])
                            continue;
                        depth[at] = d;
                        ids[at] = id;
                        float cr = 176, cg = 170, cb = 158;
                        if (i.Tex != null) {
                            var u = i.Uv[x[q]] * wa + i.Uv[x[q + 1]] * wb + i.Uv[x[q + 2]] * wc;
                            if (float.IsFinite(u.X) && float.IsFinite(u.Y)) {
                                int tx = (int)((u.X - MathF.Floor(u.X)) * i.Tw) % i.Tw, ty = (int)((u.Y - MathF.Floor(u.Y)) * i.Th) % i.Th, c = (ty * i.Tw + tx) * 3;
                                cb = i.Tex[c];
                                cg = i.Tex[c + 1];
                                cr = i.Tex[c + 2];
                            }
                        }
                        rgb[3 * at] = (byte)Math.Min(255, cb * lit);
                        rgb[3 * at + 1] = (byte)Math.Min(255, cg * lit);
                        rgb[3 * at + 2] = (byte)Math.Min(255, cr * lit);
                    }
            }
        }
        Tint();
    }

    // stripes over what goes, because plain red is hard to see on red silk; gold over what the mouse is on
    void Tint() {
        int w = Width, h = Height;
        if (ids.Length != w * h || ids.Length == 0)
            return;
        var near = over >= 0 ? Together(over).ToHashSet() : new();
        var mix = new (float k, Color c)[all.Count];
        for (int i = 0; i < mix.Length; i++)
            mix[i] = (near.Contains(i) ? .4f : Gone.Contains(i) ? .8f : 0, Gone.Contains(i) && !pick ? near.Contains(i) ? Color.FromArgb(235, 120, 90)
                : Color.FromArgb(200, 50, 36) : Ui.Hot);
        if (shown == null || shown.Width != w || shown.Height != h) {
            shown?.Dispose();
            shown = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        }
        var line = new byte[w * 3];
        int wide = Math.Max(3, LogicalToDeviceUnits(5));
        var b = shown.LockBits(new(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        for (int y = 0; y < h; y++) {
            for (int x = 0; x < w; x++) {
                int at = y * w + x, id = ids[at];
                if (id < 0) {
                    line[3 * x] = Ui.Bg.B;
                    line[3 * x + 1] = Ui.Bg.G;
                    line[3 * x + 2] = Ui.Bg.R;
                    continue;
                }
                var (k, c) = mix[id];
                if (k > .5f && (x + y) / wide % 2 == 0)
                    c = Color.FromArgb(24, 20, 20);
                line[3 * x] = (byte)(rgb[3 * at] * (1 - k) + c.B * k);
                line[3 * x + 1] = (byte)(rgb[3 * at + 1] * (1 - k) + c.G * k);
                line[3 * x + 2] = (byte)(rgb[3 * at + 2] * (1 - k) + c.R * k);
            }
            Marshal.Copy(line, 0, b.Scan0 + y * b.Stride, line.Length);
        }
        shown.UnlockBits(b);
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        Redraw();
    }

    protected override void OnPaint(PaintEventArgs e) {
        if (shown != null)
            e.Graphics.DrawImageUnscaled(shown, 0, 0);
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left)
            return;
        down = e.Location;
        pressed = true;
        dragging = false;
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if (pressed) {
            if (!dragging && Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) < LogicalToDeviceUnits(5))
                return;
            dragging = true;
            over = -1;
            yaw += (e.X - down.X) * .01f;
            pitch = Math.Clamp(pitch + (e.Y - down.Y) * .01f, -1.5f, 1.5f);
            down = e.Location;
            Redraw();
            return;
        }
        int now = At(e.Location);
        if (now == over)
            return;
        bool same = now >= 0 && over >= 0 && !small && all[now].part == all[over].part;
        over = now;
        if (!same)
            Tint();
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !pressed)
            return;
        pressed = false;
        if (!dragging && At(e.Location) is >= 0 and var x)
            Toggle(x);
    }

    protected override void OnMouseLeave(EventArgs e) {
        base.OnMouseLeave(e);
        if (over >= 0) {
            over = -1;
            Tint();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        base.OnMouseWheel(e);
        zoom = Math.Clamp(zoom * MathF.Pow(1.0015f, e.Delta), .5f, 12);
        Redraw();
    }

    protected override void Dispose(bool disposing) {
        if (disposing)
            shown?.Dispose();
        base.Dispose(disposing);
    }
}

public class HideWindow : Form {
    public readonly PartView View;
    readonly Label info = Ui.Txt("", true, 10f);

    public HideWindow(string set) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Hide parts";
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimizeBox = ShowIcon = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        var l = Shapes.Load(set);
        if (l.Count == 0)
            throw new Exception("There's no shape in this set. Get the thing again in step 1.");
        View = new PartView(l.Select(m => (Hiding.Split(m), Path.Combine(set, m.Id + "_t00.png") is var p && File.Exists(p) ? p : null)).ToList(),
            Hiding.Load(set)) {
            Dock = DockStyle.Fill
        };
        AntdUI.Checkbox Tick(string t, Action<bool> go) {
            var c = new AntdUI.Checkbox {
                Text = t, AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI", 10.5f),
                Margin = new(4, 7, 14, 0)
            };
            c.CheckedChanged += (_, _) => { go(c.Checked); Count(); };
            return c;
        }
        var tiny = Tick("Smaller pieces", on => View.Small = on);
        var bare = Tick("See it without them", on => View.Without = on);
        tiny.Visible = View.Pieces > View.Parts;
        tiny.Checked = View.Parts == 1 && View.Pieces > 1;
        var head = Ui.Txt("Click what to hide", false, 17f);
        head.Font = new Font(Ui.Serif, 17f);
        head.ForeColor = Ui.Hot;
        var top = new FlowLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new(14, 10, 14, 4)
        };
        top.Controls.Add(head);
        top.Controls.Add(info);
        var ok = Ui.Btn("Done", (_, _) => DialogResult = DialogResult.OK, true);
        var foot = Ui.Bar(ok, Ui.Btn("Hide nothing", (_, _) => View.Clear()), tiny, bare);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        Controls.Add(View);
        Controls.Add(top);
        Controls.Add(foot);
        View.Changed += Count;
        Count();
        var room = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new(Math.Min(LogicalToDeviceUnits(640), room.Width - 60), Math.Min(LogicalToDeviceUnits(760), room.Height - 80));
        MinimumSize = LogicalToDeviceUnits(new Size(460, 420));
    }

    void Count() => info.Text = View.Pieces <= 1 ? "It's all one piece. To cut something off, use Blender." : View.Hidden == 0 ? "Drag to turn it, scroll to zoom."
        : View.Hidden + " hidden (striped). Click one again to keep it.";
}

public partial class MainForm {
    // whole things, straight from step 1
    async Task HideIt(List<uint> l) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        Found(l);
        Hiding.Free(s, l);
        var named = l.Count == 1 && s.Names.TryGetValue(l[0].ToString("x8"), out var n) ? n : l.Count == 1 ? l[0].ToString("x8") : l.Count + " things";
        var a = AskFor(this, "Hide " + named, "Hide it", ("Name for the mod", "Hide " + named, null));
        if (a == null)
            return;
        string got = null;
        await Work(() => got = Hiding.Make(s, a[0], l));
        finder = null;
        blink.Clear();
        if (live)
            hunter.Blink(_ => false);
        Mark(new());
        await Changed();
        Tick();
        Say("Hidden. To get it back, turn off \"" + (got.Length > 30 ? IniText.Cut(got, 29) + "…" : got) + "\".");
    }

    // some pieces, in step 2
    void HideParts() {
        if (setDir == null)
            return;
        using var w = new HideWindow(setDir);
        if (w.ShowDialog(this) != DialogResult.OK)
            return;
        Hiding.Save(setDir, w.View.Result());
        LookAtHidden();
    }

    void LookAtHidden() {
        int n = Hiding.Load(setDir).Count;
        hideParts.Text = n > 0 ? "Hide parts…  (on)" : "Hide parts…";
        hideParts.ForeColor = n > 0 ? Ui.Hot : Ui.Fg;
    }
}
