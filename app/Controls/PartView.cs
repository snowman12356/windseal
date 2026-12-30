using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
namespace WwmTool;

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

    readonly List<(string id, int piece, int part)> all = new();

    public readonly HashSet<int> Gone = new();
    public event Action Changed;
    int[] ids = Array.Empty<int>();
    byte[] rgb = Array.Empty<byte>();
    Bitmap shown;

    float yaw = .45f, pitch = .12f, zoom = 1, size = 1;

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
                    i.Tex = Thumbs.Pixels(png, out i.Tw, out i.Th);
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

    // right-clicked: not wanted, and red until it's right-clicked again. Only where whole things are picked
    readonly HashSet<int> not = new();
    public List<string> LeftOut => not.Select(x => all[x].id).Distinct().ToList();

    public void Leave(int piece) {
        if (!pick)
            return;
        var l = Together(piece);
        if (l.All(not.Contains))
            not.ExceptWith(l);
        else {
            not.UnionWith(l);
            Gone.ExceptWith(l);
        }
        Tint();
        Changed?.Invoke();
    }

    public void Toggle(int piece) {
        var l = Together(piece);
        not.ExceptWith(l);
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

    public void All() {
        Gone.UnionWith(Enumerable.Range(0, all.Count).Where(x => !not.Contains(x)));
        Redraw();
        Changed?.Invoke();
    }

    public void Clear() {
        Gone.Clear();
        not.Clear();
        Redraw();
        Changed?.Invoke();
    }

    List<int> Together(int x) => small ? new() { x } : Enumerable.Range(0, all.Count).Where(k => all[k].part == all[x].part).ToList();
    public int At(Point p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height && ids.Length == Width * Height ? ids[p.Y * Width + p.X] : -1;

    public bool LookOnly;   // to turn around, not to click on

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
            mix[i] = not.Contains(i) ? (near.Contains(i) ? .45f : .7f, Color.FromArgb(215, 30, 24)) : (near.Contains(i) ? .4f : Gone.Contains(i) ? .8f : 0, Gone.Contains(i) && !pick ? near.Contains(i) ? Color.FromArgb(235, 120, 90)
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
                if (k > .75f && (x + y) / wide % 2 == 0)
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
        int now = LookOnly ? -1 : At(e.Location);
        if (now == over)
            return;
        bool same = now >= 0 && over >= 0 && !small && all[now].part == all[over].part;
        over = now;
        if (!same)
            Tint();
    }

    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right && !LookOnly && !pressed && At(e.Location) is >= 0 and var no) {
            Leave(no);
            return;
        }
        if (e.Button != MouseButtons.Left || !pressed)
            return;
        pressed = false;
        if (!dragging && !LookOnly && At(e.Location) is >= 0 and var x)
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
