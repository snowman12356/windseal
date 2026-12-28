using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;

// One thing collected from the game: <library>\<id>\ holds its pictures, its shape and a small picture of it.
public class Asset {
    public string Id, Dir;

    public int Triangles,
        Pictures;

    public DateTime Added;
    public uint Ib => Convert.ToUInt32(Id, 16);
    public string Thumb => Path.Combine(Dir, "thumb.png");
}

// Everything the game has drawn while collecting. Nothing is read from the game's own files, and what's in here is
// never edited: using a thing copies it to the pictures folder first.
public static class Library {
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string file, nint none);
    const string Shared = ".pictures";   // each different picture is kept once here; the things that use it only point to it
    public const long KeepFree = 5L << 30;

    public static List<Asset> List(Settings s) {
        var list = new List<Asset>();
        if (Directory.Exists(s.Library))
            foreach (var d in Directory.GetDirectories(s.Library))
                if (Read(d) is { } a)
                    list.Add(a);
        return list.OrderByDescending(a => a.Added).ToList();
    }

    static Asset Read(string d) {
        if (!Regex.IsMatch(Path.GetFileName(d), "^[0-9a-f]{8}$"))
            return null;
        try {
            using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(d, "item.json")));
            var e = j.RootElement;
            return new Asset {
                Id = Path.GetFileName(d), Dir = d, Triangles = e.GetProperty("triangles").GetInt32(), Pictures = e.GetProperty("pictures").GetInt32(),
                Added = e.GetProperty("added").GetDateTime()
            };
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    public static bool Room(Settings s) {
        try {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(s.Library))).AvailableFreeSpace > KeepFree;
        } catch (Exception e) when (e is IOException or ArgumentException) { return true; }
    }

    // turns what the loader wrote into one finished thing; it appears in the library only when it's complete
    public static Asset Add(Settings s, uint ib, string part) {
        var id = ib.ToString("x8");
        var shared = Path.Combine(s.Library, Shared);
        Directory.CreateDirectory(shared);
        int n = Tex_.ConvertShared(part, id, shared, Link);
        Shapes.Keep(part, part, id);
        GameMesh m = null;
        try {
            m = Shapes.Load(part).FirstOrDefault();
        } catch (Exception) { }   // an unusual shape still leaves its pictures
        if (n == 0 && m == null)
            return null;
        var pic = Colour(part, id);
        using (var small = Render(m, pic) ?? Flat(pic))
            small.Save(Path.Combine(part, "thumb.png"), ImageFormat.Png);
        File.WriteAllText(Path.Combine(part, "item.json"), JsonSerializer.Serialize(new {
            triangles = m == null ? 0 : m.Ranges.Sum(r => r.Count) / 3, pictures = n, added = DateTime.Now
        }));
        var to = Path.Combine(s.Library, id);
        if (Directory.Exists(to))
            Mods.Delete(to);
        Directory.Move(part, to);
        return Read(to);
    }

    static void Link(string file, string to) {
        if (!CreateHardLink(to, file, 0))
            File.Copy(file, to);
    }

    // the main colour picture: the biggest one in slot 0
    public static string Colour(string dir, string id) =>
        Directory.GetFiles(dir, id + "_t00*.png").Where(p => !p.EndsWith("_alpha.png") && File.Exists(Path.ChangeExtension(p, ".json")))
            .OrderByDescending(p => { var (w, h) = Size(p); return (long)w * h; }).ThenBy(p => p.Length).FirstOrDefault();

    public static (int w, int h) Size(string png) {
        using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
        return (j.RootElement.GetProperty("w").GetInt32(), j.RootElement.GetProperty("h").GetInt32());
    }

    public static string Use(Settings s, List<Asset> list, string set) {
        try {
            Directory.CreateDirectory(set);
            foreach (var a in list) {
                foreach (var f in Directory.GetFiles(a.Dir))
                    if (Path.GetFileName(f).StartsWith(a.Id))
                        File.Copy(f, Path.Combine(set, Path.GetFileName(f)));
                var shape = Path.Combine(a.Dir, "shape", a.Id + ".wwmmesh");
                if (File.Exists(shape)) {
                    Directory.CreateDirectory(Path.Combine(set, "shape"));
                    File.Copy(shape, Path.Combine(set, "shape", a.Id + ".wwmmesh"));
                }
            }
            Shapes.Write(s, set);
            return set;
        } catch { if (Directory.Exists(set)) Mods.Delete(set); throw; }
    }

    public static void Delete(Settings s, List<Asset> list) {
        foreach (var a in list)
            if (Directory.Exists(a.Dir))
                Mods.Delete(a.Dir);
        Sweep(s);
    }

    // pictures nothing points to any more, and what a stopped run left behind
    public static void Sweep(Settings s) {
        if (!Directory.Exists(s.Library))
            return;
        foreach (var d in Directory.GetDirectories(s.Library, "*.part"))
            try {
                Mods.Delete(d);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var shared = Path.Combine(s.Library, Shared);
        if (Directory.Exists(shared))
            foreach (var f in Directory.GetFiles(shared))
                if (Links(f) == 1)
                    try {
                        File.Delete(f);
                    } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [DllImport("kernel32", SetLastError = true)] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, [Out] byte[] info);

    static uint Links(string f) {
        try {
            using var h = File.OpenHandle(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[52];
            return GetFileInformationByHandle(h, b) ? BitConverter.ToUInt32(b, 40) : 2;
        } catch (IOException) { return 2; }
    }

    // a picture file from the person, put on a thing: a one-picture mod, or the picture inside the mod that already does it
    public static string Swap(Settings s, Asset a, string picture, Mod into) {
        var old = Colour(a.Dir, a.Id) ?? throw new Exception("This has no colour picture to swap. Press Use it to see what it has.");
        var (w, h) = Size(old);
        var tmp = Directory.CreateTempSubdirectory("wwmswap").FullName;
        try {
            var png = Path.Combine(tmp, a.Id + "_t00.png");
            Tex_.Fit(picture, png, w, h);
            File.Copy(Path.ChangeExtension(old, ".json"), Path.ChangeExtension(png, ".json"));
            var alpha = old[..^4] + "_alpha.png";
            if (File.Exists(alpha))
                File.Copy(alpha, png[..^4] + "_alpha.png");
            if (into != null) {
                Mods.Ready();
                var dds = Path.Combine(into.Dir, "t00.dds");
                using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
                Tex_.KeepOriginal(s, dds, true);
                Tex_.ToDds(png, png[..^4] + "_alpha.png", j.RootElement.GetProperty("srgb").GetBoolean(), dds);
                return into.Name;
            }
            var name = Mods.Clean(s.Names.TryGetValue(a.Id, out var n) ? n : "Picture for " + a.Id);
            var used = Mods.List(s).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var free = name;
            for (int i = 2; used.Contains(free); i++)
                free = name + " " + i;
            return Tex_.MakeMod(s, free, "", a.Ib, new[] { png });
        } finally { try { Mods.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    // ---------- small pictures: the thing itself with its colours on, not just its flat texture
    const int Px = 192;

    static Bitmap Flat(string png) {
        var b = new Bitmap(Px, Px, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(b);
        g.Clear(Ui.Bg);
        if (png == null)
            return b;
        using var i = new Bitmap(png);
        float k = Math.Min((float)Px / i.Width, (float)Px / i.Height);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(i, (Px - i.Width * k) / 2, (Px - i.Height * k) / 2, i.Width * k, i.Height * k);
        return b;
    }

    public static Bitmap Render(GameMesh m, string png) {
        if (m == null)
            return null;
        int n = m.Count;
        var p = new Vector3[n];
        var turn = Matrix4x4.CreateRotationY(.45f) * Matrix4x4.CreateRotationX(.22f);
        var used = new HashSet<uint>();
        foreach (var r in m.Ranges)
            for (int i = r.First; i < r.First + r.Count; i++)
                if (m.Index[i] < n)
                    used.Add(m.Index[i]);
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var i in used) {
            p[i] = Vector3.Transform(m.Pos((int)i), turn);
            if (!float.IsFinite(p[i].LengthSquared())) {
                p[i] = default;
                continue;
            }
            lo = Vector3.Min(lo, p[i]);
            hi = Vector3.Max(hi, p[i]);
        }
        float size = Math.Max(hi.X - lo.X, hi.Y - lo.Y);
        if (used.Count < 3 || !(size > 1e-6f))
            return null;
        float k = (Px - 12) / size;
        var mid = (lo + hi) / 2;
        int tw = 0, th = 0;
        byte[] tex = png == null ? null : Pixels(png, out tw, out th);
        bool uv = tex != null && m.El("TEXCOORD") != null;
        var depth = new float[Px * Px];
        Array.Fill(depth, float.MinValue);
        var o = new byte[Px * Px * 3];
        for (int i = 0; i < Px * Px; i++) {
            o[3 * i] = Ui.Bg.B;
            o[3 * i + 1] = Ui.Bg.G;
            o[3 * i + 2] = Ui.Bg.R;
        }
        var light = Vector3.Normalize(new(.35f, .55f, 1));
        int hit = 0;
        foreach (var r in m.Ranges)
            for (int i = r.First; i + 2 < r.First + r.Count; i += 3) {
                uint a = m.Index[i], b = m.Index[i + 1], c = m.Index[i + 2];
                if (a >= n || b >= n || c >= n || a == b || b == c || a == c)
                    continue;
                Vector3 S(uint v) => new((p[v].X - mid.X) * k + Px / 2f, Px / 2f - (p[v].Y - mid.Y) * k, p[v].Z);
                Vector3 A = S(a), B = S(b), C = S(c);
                float area = (B.X - A.X) * (C.Y - A.Y) - (C.X - A.X) * (B.Y - A.Y);
                if (Math.Abs(area) < 1e-9f)
                    continue;
                var no = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
                float len = no.Length();
                float lit = len > 0 ? .38f + .72f * Math.Abs(Vector3.Dot(no / len, light)) : .6f;
                Vector2 ua = default, ub = default, uc = default;
                if (uv) {
                    ua = m.Uv((int)a, 0);
                    ub = m.Uv((int)b, 0);
                    uc = m.Uv((int)c, 0);
                }
                int x0 = Math.Max(0, (int)Math.Min(A.X, Math.Min(B.X, C.X))), x1 = Math.Min(Px - 1, (int)Math.Max(A.X, Math.Max(B.X, C.X)) + 1),
                    y0 = Math.Max(0, (int)Math.Min(A.Y, Math.Min(B.Y, C.Y))), y1 = Math.Min(Px - 1, (int)Math.Max(A.Y, Math.Max(B.Y, C.Y)) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++) {
                        float fx = x + .5f, fy = y + .5f, wa = ((B.X - fx) * (C.Y - fy) - (C.X - fx) * (B.Y - fy)) / area,
                            wb = ((C.X - fx) * (A.Y - fy) - (A.X - fx) * (C.Y - fy)) / area, wc = 1 - wa - wb;
                        if (wa < 0 || wb < 0 || wc < 0)
                            continue;
                        float z = wa * A.Z + wb * B.Z + wc * C.Z;
                        int at = y * Px + x;
                        if (z <= depth[at])
                            continue;
                        depth[at] = z;
                        hit++;
                        float cr = 176, cg = 170, cb = 158;
                        if (uv) {
                            var t = ua * wa + ub * wb + uc * wc;
                            if (float.IsFinite(t.X) && float.IsFinite(t.Y)) {
                                int tx = (int)((t.X - MathF.Floor(t.X)) * tw) % tw, ty = (int)((t.Y - MathF.Floor(t.Y)) * th) % th;
                                int q = (ty * tw + tx) * 3;
                                cb = tex[q];
                                cg = tex[q + 1];
                                cr = tex[q + 2];
                            }
                        }
                        o[3 * at] = (byte)Math.Min(255, cb * lit);
                        o[3 * at + 1] = (byte)Math.Min(255, cg * lit);
                        o[3 * at + 2] = (byte)Math.Min(255, cr * lit);
                    }
            }
        if (hit < 12)
            return null;
        var bm = new Bitmap(Px, Px, PixelFormat.Format24bppRgb);
        var d = bm.LockBits(new(0, 0, Px, Px), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        for (int y = 0; y < Px; y++)
            Marshal.Copy(o, y * Px * 3, d.Scan0 + y * d.Stride, Px * 3);
        bm.UnlockBits(d);
        return bm;
    }

    internal static byte[] Pixels(string png, out int w, out int h) {
        using var i = new Bitmap(png);
        float k = Math.Min(1, 512f / Math.Max(i.Width, i.Height));
        w = Math.Max(1, (int)(i.Width * k));
        h = Math.Max(1, (int)(i.Height * k));
        using var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b)) {
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(i, 0, 0, w, h);
        }
        var d = b.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var o = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
            Marshal.Copy(d.Scan0 + y * d.Stride, o, y * w * 3, w * 3);
        b.UnlockBits(d);
        return o;
    }
}

// A scrolling wall of pictures. Only the ones you can see are loaded.
public class Tiles : Control {
    // the dark scrollbar Windows has, in place of the white one
    [DllImport("uxtheme", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(nint window, string app, string ids);
    readonly VScrollBar bar = new() { Dock = DockStyle.Right, Visible = false };

    readonly Dictionary<string,
        Bitmap> thumbs = new();

    List<Asset> items = new();
    readonly HashSet<string> picked = new();
    int anchor = -1;
    public Func<Asset, string> Title = a => a.Id;
    public Func<Asset, string> Mark = _ => null;
    public event Action Picked, Opened;

    public Tiles() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable,
            true);
        TabStop = true;
        BackColor = Ui.Bg;
        Font = new Font("Segoe UI", 9.5f);
        Controls.Add(bar);
        bar.HandleCreated += (_, _) => SetWindowTheme(bar.Handle, "DarkMode_Explorer", null);
        bar.Scroll += (_, _) => Invalidate();
    }

    float K => DeviceDpi / 96f;
    int W => (int)(156 * K);
    int H => (int)(196 * K);
    int Gap => (int)(10 * K);

    int Across => Math.Max(1, (Width - bar.Width) / (W + Gap));

    int Down => (items.Count + Across - 1) / Across * (H + Gap);
    public List<Asset> Items => items;
    public List<Asset> Selected => items.Where(a => picked.Contains(a.Id)).ToList();

    public void Set(List<Asset> list) {
        items = list;
        int had = picked.Count;
        picked.IntersectWith(list.Select(a => a.Id));
        if (anchor >= list.Count)
            anchor = -1;
        Range();
        Invalidate();
        if (picked.Count != had)
            Picked?.Invoke();
    }

    public void Pick(IEnumerable<string> ids) {
        picked.Clear();
        picked.UnionWith(ids);
        Invalidate();
        Picked?.Invoke();
    }

    public void Forget(string id) {
        if (thumbs.Remove(id, out var b))
            b?.Dispose();
    }

    void Range() {
        bar.Visible = Down > Height;
        bar.LargeChange = Math.Max(1, Height);
        bar.SmallChange = Math.Max(1, (H + Gap) / 2);
        bar.Maximum = Math.Max(0, Down);
        bar.Value = Math.Clamp(bar.Value, 0, Math.Max(0, Down - Height));
    }

    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        Range();
    }

    Rectangle Box(int i) => new(i % Across * (W + Gap), i / Across * (H + Gap) - bar.Value, W, H);

    int Index(Point p) {
        int c = p.X / (W + Gap), r = (p.Y + bar.Value) / (H + Gap), i = r * Across + c;
        return p.X >= 0 && p.Y >= 0 && c < Across && i < items.Count && Box(i).Contains(p) ? i : -1;
    }

    public Asset At(Point p) {
        int i = Index(p);
        return i < 0 ? null : items[i];
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        base.OnMouseWheel(e);
        Scroll(bar.Value - Math.Sign(e.Delta) * (H + Gap) / 2);
    }

    void Scroll(int to) {
        bar.Value = Math.Clamp(to, 0, Math.Max(0, Down - Height));
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        Focus();
        Choose(Index(e.Location), ModifierKeys);
    }

    void Choose(int i, Keys k) {
        if (i < 0) {
            if ((k & (Keys.Control | Keys.Shift)) == 0)
                picked.Clear();
        } else if ((k & Keys.Shift) != 0 && anchor >= 0) {
            picked.Clear();
            for (int q = Math.Min(anchor, i); q <= Math.Max(anchor, i); q++)
                picked.Add(items[q].Id);
        } else if ((k & Keys.Control) != 0) {
            if (!picked.Remove(items[i].Id))
                picked.Add(items[i].Id);
            anchor = i;
        } else {
            picked.Clear();
            picked.Add(items[i].Id);
            anchor = i;
        }
        Invalidate();
        Picked?.Invoke();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e) {
        base.OnMouseDoubleClick(e);
        if (Index(e.Location) >= 0)
            Opened?.Invoke();
    }

    protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if (items.Count == 0)
            return;
        if (e.Control && e.KeyCode == Keys.A) {
            Pick(items.Select(a => a.Id));
            return;
        }
        if (e.KeyCode == Keys.Enter) {
            if (picked.Count > 0)
                Opened?.Invoke();
            return;
        }
        int step = e.KeyCode switch {
            Keys.Left => -1,
            Keys.Right => 1,
            Keys.Up => -Across,
            Keys.Down => Across,
            _ => 0
        };
        if (step == 0)
            return;
        int i = Math.Clamp(anchor + step, 0, items.Count - 1);
        Choose(i, Keys.None);
        var b = Box(i);
        if (b.Top < 0)
            Scroll(bar.Value + b.Top);
        else if (b.Bottom > Height)
            Scroll(bar.Value + b.Bottom - Height);
    }

    Bitmap Thumb(Asset a) {
        if (thumbs.TryGetValue(a.Id, out var b))
            return b;
        if (thumbs.Count > 400) {
            foreach (var x in thumbs.Values)
                x?.Dispose();
            thumbs.Clear();
        }
        try {
            b = Tex_.Open(a.Thumb);
        } catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { b = null; }
        return thumbs[a.Id] = b;
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        int first = Math.Max(0, bar.Value / (H + Gap) * Across);
        int pad = (int)(6 * K), pic = W - 2 * pad;
        for (int i = first; i < items.Count; i++) {
            var r = Box(i);
            if (r.Top > Height)
                break;
            var a = items[i];
            bool on = picked.Contains(a.Id);
            if (!on) {
                using var back = new SolidBrush(Ui.Card);
                g.FillRectangle(back, r);
            }
            var was = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (on)
                using (var path = PlayButton.Frame(new RectangleF(r.X + K, r.Y + K, r.Width - 2.5f * K, r.Height - 2.5f * K), 8 * K))
                using (var fill = new SolidBrush(Color.FromArgb(80, 40, 32)))
                using (var pen = new Pen(Ui.Hot, 1.4f * K)) {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            g.SmoothingMode = was;
            if (Thumb(a) is { } b)
                g.DrawImage(b, r.X + pad, r.Y + pad, pic, pic);
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, Title(a), Font, new Rectangle(r.X + pad, r.Y + pad + pic + (int)(3 * K), pic, (int)(18 * K)), Ui.Fg, flags);
            var mark = Mark(a);
            TextRenderer.DrawText(g, mark ?? a.Triangles.ToString("N0") + " triangles", Font,
                new Rectangle(r.X + pad, r.Y + pad + pic + (int)(20 * K), pic, (int)(18 * K)), mark != null
                ? Ui.Hot : Ui.Dim, flags);
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing)
            foreach (var b in thumbs.Values)
                b?.Dispose();
        base.Dispose(disposing);
    }
}

public partial class MainForm {
    readonly Tiles wall = new();
    List<Asset> assets = new();
    bool collecting;
    int gained;

    readonly Label libInfo = Ui.Txt("",
        true);

    readonly TextBox libFind = new() {
        BackColor = Ui.Card, ForeColor = Ui.Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Search by name or ID",
        Font = new Font("Segoe UI", 11f),
        Margin = new(0, 8, 14, 0)
    };

    readonly AntdUI.Select libSort = Sorter("Newest first", "Name", "Biggest first",
                "Changed by a mod");

    readonly AntdUI.Checkbox libNow = Chk("On screen now");

    AntdUI.Button collect,
            use, swap, inBlender, showIt, libName, libDelete;

    readonly SemaphoreSlim reading = new(1);
    HashSet<uint> nowDrawn = new();
    string libNote = "", libShown;

    Control LibraryPage() {
        libFind.Width = LogicalToDeviceUnits(210);
        collect = Ui.InkBtn("Start collecting", (_, _) => TryAsync(Collect), true);
        use = Ui.InkBtn("Use it  →", (_, _) => TryAsync(async () => { await UseAssets(); }), true);
        swap = Ui.InkBtn("Swap its picture…",
            (_, _) => {
                using var d = new OpenFileDialog {
                    Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp"
                };
                if (d.ShowDialog(this) != DialogResult.OK)
                    return;
                var f = d.FileName;
                TryAsync(() => SwapPicture(One(),
                        f));
            });
        inBlender = Ui.InkBtn("Edit in Blender", (_, _) => TryAsync(async () => { if (await UseAssets()) OpenBlender(); }));
        showIt = Ui.InkBtn("Blink it in the game", (_, _) => TryAsync(ShowInGame));
        libName = Ui.InkBtn("Name it…", (_, _) => Try(() => { if (NameThing(One().Id)) ShowAssets(); }));
        libDelete = Ui.InkBtn("Delete…",
            (_, _) => TryAsync(async () => {
                var l = wall.Selected;
                if (!Ask("Delete " + (l.Count == 1 ? "\"" + s.Label(l[0].Ib) + "\"" : l.Count + " things")
                + " from your library?"))
                    return;
                await Work(() => Library.Delete(s,
                l));
                foreach (var a in l)
                    wall.Forget(a.Id);
                await LoadLibrary();
            }));
        wall.Title = a => s.Label(a.Ib);
        wall.Mark = a => mods.FirstOrDefault(m => m.On && m.Meshes.Contains(a.Ib)) is { } m ? "Changed by " + m.Name : null;
        wall.Picked += LibraryButtons;
        wall.Opened += () => TryAsync(async () => { await UseAssets(); });
        libFind.TextChanged += (_, _) => ShowAssets();
        libSort.SelectedIndexChanged += (_, _) => ShowAssets();
        libSort.Size = LogicalToDeviceUnits(new Size(178, 36));
        libNow.CheckedChanged += (_, _) => { libShown = null; ShowAssets(); };
        // the same title and search as My mods; only the next thing to press is red
        int U(int n) => LogicalToDeviceUnits(n);
        var title = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Height = U(40), Margin = new(0) };
        title.ColumnStyles.Add(new(SizeType.Percent, 100));
        title.ColumnStyles.Add(new(SizeType.Absolute, U(230)));
        title.RowStyles.Add(new(SizeType.Percent, 100));
        libFind.PlaceholderText = "Search";
        libFind.Width = U(220);
        libFind.Margin = new(U(10), U(6), 0, 0);
        title.Controls.Add(new PartName("Your library"), 0, 0);
        title.Controls.Add(libFind, 1, 0);
        return Stack(title, Ui.Bar(collect, SortLabel(), libSort, libNow), libInfo, Ui.Bar(use, swap, inBlender, showIt, libName, libDelete), wall);
    }

    Asset One() {
        var l = wall.Selected;
        return l.Count == 1 ? l[0] : throw new Exception("Pick one thing in the library first.");
    }

    async Task LoadLibrary() {
        mods = Mods.List(s);
        assets = await Task.Run(() => Library.List(s));
        libShown = null;
        ShowAssets();
    }

    void ShowAssets() {
        var q = libFind.Text.Trim();
        var l = assets.Where(a => (q == "" || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Label(a.Ib).Contains(q, StringComparison.OrdinalIgnoreCase))
            && (!libNow.Checked || nowDrawn.Contains(a.Ib)))
            .ToList();
        l = SortAssets(l);
        var key = string.Join(",", l.Select(a => a.Id));
        if (key != libShown) {
            libShown = key;
            wall.Set(l);
        } else
            wall.Invalidate();
        LibraryButtons();
    }

    void LibraryButtons() {
        int n = wall.Selected.Count;
        collect.Text = collecting ? "Stop collecting" : "Start collecting";
        Ui.Primary(collect, !collecting && n == 0);
        use.Visible = libDelete.Visible = n > 0;
        swap.Visible = inBlender.Visible = libName.Visible = n == 1;
        showIt.Visible = n > 0 && live && hunter?.Connected == true;
        use.Text = n > 1 ? "Use these " + n + "  →" : "Use it  →";
        libInfo.Text = collecting ? "Collected " + gained + ". " + libNote : libNote != "" ? libNote : assets.Count == 0
            ? "Empty. Play with mods, then press Start collecting." : assets.Count.ToString("N0") + (assets.Count == 1 ? " thing" : " things");
    }

    void LibraryTick() {
        if (live && hunter.Connected)
            nowDrawn = hunter.Meshes(true).Select(m => m.Ib).ToHashSet();
        else
            nowDrawn = new();
        if (libNow.Checked)
            ShowAssets();
        else
            LibraryButtons();
    }

    // starts reading from the game if that isn't on yet; false when the game has to be started first
    bool GoLive() {
        if (live && hunter.Connected)
            return true;
        if (live)
            StopHunt();
        if (hunter == null || !hunter.Connected) {
            if (!Game.Running && Ask("Start the game with mods?"))
                Launch(true);
            else if (Game.Running)
                throw new Exception("The game isn't connected yet. Load your character first. If it still doesn't connect, the game is running without mods or in DirectX 11.");
            return false;
        }
        hunter.Start();
        live = true;
        mods = Mods.List(s);
        return true;
    }

    async Task Collect() {
        if (collecting) {
            collecting = false;
            LibraryButtons();
            return;
        }
        if (!Library.Room(s))
            throw new Exception("There's less than 5 GB free on that drive. Make some room, or pick another place for the library in Tools.");
        if (!GoLive())
            return;
        collecting = true;
        gained = 0;
        libNote = "";
        LibraryButtons();
        var tries = new Dictionary<uint, int>();
        var have = assets.Select(a => a.Ib).ToHashSet();
        string why = "";
        try {
            await Task.Run(() => { Directory.CreateDirectory(s.Library); Library.Sweep(s); });
            while (collecting && live) {
                if (!hunter.Connected) {
                    why = "The game closed.";
                    break;
                }
                if (!Library.Room(s)) {
                    why = "Stopped, less than 5 GB free.";
                    break;
                }
                // a mesh an active mod changes would be saved with the mod's pictures on it, so those wait
                var left = hunter.Meshes(true).Where(m => m.Known && m.Rows.Any(r => r.Ps != 0) && !have.Contains(m.Ib) && tries.GetValueOrDefault(m.Ib) < 3)
                    .ToList();
                int modded = left.RemoveAll(m => mods.Any(x => x.On && x.Meshes.Contains(m.Ib)));
                var todo = left.OrderBy(m => tries.GetValueOrDefault(m.Ib)).ThenByDescending(m => m.Indices).ToList();
                libNote = todo.Count == 0 ? "All on screen saved" + (modded > 0 ? ", except " + modded + " your mods change." : ".") : todo.Count + " waiting.";
                if (On("Library"))
                    LibraryButtons();
                if (todo.Count == 0) {
                    await Task.Delay(500);
                    continue;
                }
                var ib = todo[0].Ib;
                tries[ib] = tries.GetValueOrDefault(ib) + 1;
                var part = Path.Combine(s.Library, ib.ToString("x8") + ".part");
                Asset got = null;
                if (Directory.Exists(part))
                    await Task.Run(() => Mods.Delete(part));
                await reading.WaitAsync();
                int n;
                try {
                    n = live ? await hunter.Export(ib, part) : -1;
                } finally { reading.Release(); }
                if (n >= 0)
                    try {
                        got = await Task.Run(() => Library.Add(s, ib, part));
                    } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or ExternalException) { if (!Library.Room(s)) continue; }
                if (got != null) {
                    have.Add(ib);
                    gained++;
                    assets.Insert(0, got);
                    wall.Forget(got.Id);
                    ShowAssets();
                } else if (Directory.Exists(part))
                    try {
                        Mods.Delete(part);
                    } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        } finally {
            collecting = false;
            if (!IsDisposed) {
                libNote = (why + " Collected " + gained
            + (gained == 1 ? " new thing." : " new things.")).Trim();
                LibraryButtons();
            }
        }
    }

    async Task<bool> UseAssets() {
        var l = wall.Selected;
        if (l.Count == 0)
            throw new Exception("Pick something in the library first.");
        if (l.Count > 12)
            throw new Exception("That's a lot at once. Pick up to 12 things.");
        string d = null;
        await Work(() => d = Library.Use(s, l, SetDir(l.Select(a => a.Ib).ToList())));
        OpenSet(d);
        return true;
    }

    async Task ShowInGame() {
        var l = wall.Selected.Select(a => a.Ib).ToHashSet();
        var seen = hunter.Meshes(true).Select(m => m.Ib).ToHashSet();
        if (!l.Overlaps(seen))
            throw new Exception("The game isn't drawing it right now.");
        blink = l;
        hunter.Blink(blink.Contains);
        await Task.Delay(5000);
        if (ReferenceEquals(blink, l)) {
            blink = new();
            if (live)
                hunter.Blink(_ => false);
        }
    }

    async Task SwapPicture(Asset a, string picture) {
        var by = Mods.List(s).FirstOrDefault(m => m.On && m.Meshes.Contains(a.Ib));
        Mod into = null;
        if (by != null && by.Meshes.Distinct().Count() == 1 && File.Exists(Path.Combine(by.Dir, "t00.dds"))) {
            if (!Ask("\"" + by.Name + "\" already changes this. Update that mod?\n\nThe old picture is kept in Backups."))
                return;
            into = by;
        }
        string name = null;
        await Work(() => name = Library.Swap(s, a, picture, into));
        mods = Mods.List(s);
        ShowAssets();
        bool r = await Reload();
        Say(r ? "Done, live in the game" : "Done");
    }

    // a picture dropped on the library goes on the thing under the mouse, or else on the one that's selected
    Asset DropTarget(string f, Point screen) => On("Library") && IsPicture(f) ? wall.At(wall.PointToClient(screen)) ?? One() : null;
}
