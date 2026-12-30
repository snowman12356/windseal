using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace WwmTool;

// The far LOD: what the game draws from very far away. It can be one mesh for a whole person with every picture as a square of one
// sheet, but nothing says it must be. So a change goes there by itself only where the picture and the shape both clearly match;
// everything else there is changed by hand, in its own folder
public static class FarLod {
    // one far LOD mesh. Near: the thing whose picture is on its sheet, in square X, Y of Cols x Rows; "" when that isn't known
    public record Spot(string Far, string Near, int Cols, int Rows, int X, int Y);

    public static string Note(string set) => Path.Combine(set, "far LOD.json");

    static uint Id(string x) => Convert.ToUInt32(x, 16);

    static bool Hex(string x) => x is { Length: 8 } && x.All(char.IsAsciiHexDigit);

    public static List<Spot> Load(string set) {
        try {
            return Read(set);
        } catch (Exception e) when (e is JsonException or IOException) { Log.Once("Couldn't read the far LOD of " + set, e); }
        return new();
    }

    // the same, but a damaged note is an error
    public static List<Spot> Read(string set) => set == null || !File.Exists(Note(set)) ? new()
        : (JsonSerializer.Deserialize<List<Spot>>(File.ReadAllText(Note(set))) ?? new()).Where(x => x != null && Hex(x.Far)
            && (x.Near == "" || Hex(x.Near) && x.Cols is > 0 and <= 8 && x.Rows is > 0 and <= 8 && x.X >= 0 && x.X < x.Cols && x.Y >= 0 && x.Y < x.Rows)).ToList();

    public static HashSet<uint> All(string set) => Load(set).Select(x => Id(x.Far)).ToHashSet();

    // a picture as running sums, so any square of it is quickly made as small as the tiny copy in a picture's note
    sealed class Sheet {
        public readonly int W, H;
        readonly long[] sum;

        public Sheet(string png) {
            using var b = TextureFile.Open(png);
            W = b.Width;
            H = b.Height;
            sum = new long[(W + 1) * (H + 1) * 3];
            var d = b.LockBits(new(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            var row = new byte[W * 3];
            var run = new long[3];
            for (int y = 0; y < H; y++) {
                Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length);
                Array.Clear(run);
                for (int x = 0; x < W; x++)
                    for (int c = 0; c < 3; c++) {
                        run[c] += row[x * 3 + 2 - c];
                        sum[((y + 1) * (W + 1) + x + 1) * 3 + c] = sum[(y * (W + 1) + x + 1) * 3 + c] + run[c];
                    }
            }
            b.UnlockBits(d);
        }

        long At(int x, int y, int c) => sum[(y * (W + 1) + x) * 3 + c];

        // how unlike that square and the tiny picture are, 0 = the same
        public float Unlike(byte[] look, int cols, int rows, int cx, int cy) {
            int left = cx * W / cols, top = cy * H / rows, w = (cx + 1) * W / cols - left, h = (cy + 1) * H / rows - top;
            long all = 0;
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++) {
                    int x0 = left + x * w / 32, x1 = Math.Max(x0 + 1, left + (x + 1) * w / 32), y0 = top + y * h / 32, y1 = Math.Max(y0 + 1, top + (y + 1) * h / 32);
                    for (int c = 0; c < 3; c++)
                        all += Math.Abs((At(x1, y1, c) - At(x0, y1, c) - At(x1, y0, c) + At(x0, y0, c)) / ((long)(x1 - x0) * (y1 - y0)) - look[(y * 32 + x) * 4 + c]);
                }
            return all / (32f * 32 * 3);
        }
    }

    // a picture of one colour or nearly so would match any plain square
    static bool Plain_(byte[] look) {
        double spread = 0;
        for (int c = 0; c < 3; c++) {
            double s = 0, q = 0;
            for (int i = c; i < look.Length; i += 4) {
                s += look[i];
                q += look[i] * look[i];
            }
            double n = look.Length / 4, mid = s / n;
            spread += Math.Sqrt(Math.Max(0, q / n - mid * mid)) / 3;
        }
        return spread < 6;
    }

    public const float Alike = 8, Apart = 6;   // the square has to be this much alike, and every other place this much less so

    // the one square of the sheet that is clearly this picture, or nothing
    static (int cols, int rows, int x, int y, float unlike, float next)? Square(Sheet sheet, byte[] look) {
        if (look is not { Length: 32 * 32 * 4 } || Plain_(look))
            return null;
        var all = new List<(int cols, int rows, int x, int y, float unlike)>();
        for (int rows = 1; rows <= 8; rows++)
            for (int cols = 1; cols <= 8; cols++)
                if (cols * rows > 1 && sheet.W / cols >= 32 && sheet.H / rows >= 32)
                    for (int y = 0; y < rows; y++)
                        for (int x = 0; x < cols; x++)
                            all.Add((cols, rows, x, y, sheet.Unlike(look, cols, rows, x, y)));
        if (all.Count == 0)
            return null;
        var best = all.MinBy(q => q.unlike);
        static bool Over((int cols, int rows, int x, int y, float unlike) a, (int cols, int rows, int x, int y, float unlike) b) =>
            (double)a.x / a.cols < (double)(b.x + 1) / b.cols && (double)b.x / b.cols < (double)(a.x + 1) / a.cols
            && (double)a.y / a.rows < (double)(b.y + 1) / b.rows && (double)b.y / b.rows < (double)(a.y + 1) / a.rows;
        float next = all.Where(q => !Over(q, best)).Select(q => q.unlike).DefaultIfEmpty(255).Min();
        return best.unlike <= Alike && next - best.unlike >= Apart ? (best.cols, best.rows, best.x, best.y, best.unlike, next) : null;
    }

    // the pieces of the far LOD that take their picture from that square
    public static HashSet<int> Pieces(Hiding.Thing far, Spot q) {
        var r = new HashSet<int>();
        if (far.M.El("TEXCOORD") == null)
            return r;
        var all = new int[far.Pieces];
        var inside = new int[far.Pieces];
        const float Edge = .004f;
        for (int i = 0; i < far.Of.Length; i++)
            if (far.Of[i] >= 0 && far.M.Index[i] < far.M.Count) {
                var u = far.M.Uv((int)far.M.Index[i], 0);
                all[far.Of[i]]++;
                if (u.X >= (float)q.X / q.Cols - Edge && u.X <= (float)(q.X + 1) / q.Cols + Edge && u.Y >= (float)q.Y / q.Rows - Edge && u.Y <= (float)(q.Y + 1) / q.Rows + Edge)
                    inside[far.Of[i]]++;
            }
        for (int p = 0; p < far.Pieces; p++)
            if (all[p] > 0 && inside[p] * 10 >= all[p] * 9)
                r.Add(p);
        return r;
    }

    public static HashSet<uint> Points(Hiding.Thing t, HashSet<int> pieces) =>
        Enumerable.Range(0, t.Of.Length).Where(i => t.Of[i] >= 0 && pieces.Contains(t.Of[i])).Select(i => t.M.Index[i]).Where(v => v < t.M.Count).ToHashSet();

    // do those pieces also sit where the thing is? The picture alone could be on something else
    static bool Sits(Hiding.Thing far, HashSet<int> pieces, GameMesh near) {
        var p = Enumerable.Range(0, near.Count).Select(near.Pos).ToArray();
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var x in p.Where(x => float.IsFinite(x.LengthSquared()))) {
            lo = Vector3.Min(lo, x);
            hi = Vector3.Max(hi, x);
        }
        var tree = new Tree(p, null);
        var mine = Points(far, pieces);
        int there = mine.Count(v => { tree.Near(far.M.Pos((int)v), default, out var d); return d <= .06f * (hi - lo).Length(); });
        return mine.Count > 0 && there * 10 >= mine.Count * 9;
    }

    // what of this set is on that far mesh: its colour picture as a clear square of the sheet, with pieces of the mesh in the right place
    static List<Spot> On(string set, List<uint> things, GameMesh far, string png) {
        var r = new List<Spot>();
        if (!File.Exists(png))
            return r;
        var sheet = new Sheet(png);
        var split = Hiding.Split(far);
        foreach (var m in things) {
            var id = m.ToString("x8");
            var j = Sets.Find(set, id + "_t00.json");
            var shape = Shapes.Raw(set, id);
            if (!File.Exists(j) || !File.Exists(shape))
                continue;
            try {
                if (Square(sheet, PictureNote.Of(j).Look) is not { } at)
                    continue;
                var q = new Spot(far.Id, id, at.cols, at.rows, at.x, at.y);
                var pieces = Pieces(split, q);
                bool sits = Sits(split, pieces, GameMesh.Load(shape, id));
                Log.Write("far LOD: " + far.Id + " has the picture of " + id + " in square " + (at.x + 1) + "," + (at.y + 1) + " of " + at.cols + "x" + at.rows + " (unlike " + at.unlike.ToString("0.0")
                    + ", next " + at.next.ToString("0.0") + "), " + pieces.Count + " pieces, " + (sits ? "in the right place" : "not in the right place, so left alone"));
                if (sits)
                    r.Add(q);
            } catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { Log.Once("Left out a damaged picture, " + j, e); }
        }
        return r;
    }

    // a mesh from another grab that could be the far LOD. On: what of this set is clearly on its sheet, null while that wasn't looked at
    public sealed class Found {
        public string Grab, Id, Png;
        public List<Spot> On;
        public bool Same => On is { Count: > 0 };
    }

    // what the other grabs have, the newest first, or only what's in this one folder. One found in several is there once
    public static List<Found> Others(Settings s, string set, string from = null) {
        var have = Meshes(set).ToHashSet();
        var r = new List<Found>();
        var grabs = from != null ? new[] { from } : Directory.Exists(s.Textures)
            ? Directory.GetDirectories(s.Textures).Where(d => !Path.GetFileName(d).StartsWith('.')).OrderByDescending(Directory.GetCreationTime).ToArray() : Array.Empty<string>();
        foreach (var grab in grabs) {
            if (Path.GetFullPath(grab).Equals(Path.GetFullPath(set), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(grab))
                continue;
            foreach (var id in Meshes(grab))
                if (Sets.Find(grab, id + "_t00.png") is var png && File.Exists(png) && File.Exists(Path.ChangeExtension(png, ".json")) && have.Add(id))
                    r.Add(new() { Grab = grab, Id = id, Png = png });
        }
        return r;
    }

    // the IDs of what a grab has the shape of
    static IEnumerable<string> Meshes(string set) => Shapes.Ids(set).Where(Hex).Order();

    // what can be on a far LOD: the things themselves, not how they look from afar
    static List<uint> Things(string set) {
        var not = Lods.Far(set).Concat(All(set)).ToHashSet();
        return Meshes(set).Select(Id).Where(m => !not.Contains(m)).ToList();
    }

    // is anything of this set clearly on it? This takes a moment for each. One that can't be read simply doesn't match
    public static void Match(string set, Found f) {
        try {
            f.On = On(set, Things(set), GameMesh.Load(Shapes.Raw(f.Grab, f.Id), f.Id), f.Png);
        } catch (Exception e) {
            Log.Once("Couldn't compare " + f.Id + " with this set", e);
            f.On = new();
        }
    }

    // takes these in as far LOD, matching or not. Returns how many were added, and how many of them take changes by themselves
    public static (int added, int matched) Add(Settings s, string set, IEnumerable<Found> picked) {
        var spots = Load(set);
        var have = Meshes(set).ToHashSet();
        int added = 0, matched = 0;
        foreach (var f in picked) {
            if (!have.Add(f.Id))
                continue;
            if (f.On == null)
                Match(set, f);
            foreach (var j in Sets.Cards(f.Grab).Where(j => Path.GetFileName(j).StartsWith(f.Id + "_")).ToList())
                foreach (var x in Directory.GetFiles(Path.GetDirectoryName(j), Path.GetFileNameWithoutExtension(j) + "*")) {
                    var to = Sets.Find(set, Path.GetFileName(x));
                    if (!File.Exists(to))
                        File.Copy(x, to);
                }
            Directory.CreateDirectory(Path.GetDirectoryName(Shapes.Raw(set, f.Id)));
            File.Copy(Shapes.Raw(f.Grab, f.Id), Shapes.Raw(set, f.Id), true);
            spots.AddRange(f.Same ? f.On : new() { new(f.Id, "", 0, 0, 0, 0) });
            added++;
            if (f.Same)
                matched++;
        }
        if (added > 0)
            Keep(s, set, spots);
        return (added, matched);
    }

    // takes far LOD meshes out of the set again. Their pictures may have been edited, so they go to the Recycle Bin
    public static void Remove(Settings s, string set, ICollection<string> ids) {
        var spots = Load(set);
        if (spots.RemoveAll(q => ids.Contains(q.Far)) == 0)
            return;
        foreach (var id in ids) {
            foreach (var j in Sets.Cards(set).Where(j => Path.GetFileName(j).StartsWith(id + "_")).ToList())
                foreach (var x in Directory.GetFiles(Path.GetDirectoryName(j), Path.GetFileNameWithoutExtension(j) + "*"))
                    Bin.Send(x);
            File.Delete(Shapes.Raw(set, id));
        }
        Keep(s, set, spots);
    }

    static void Keep(Settings s, string set, List<Spot> spots) {
        SafeFile.Write(Note(set), JsonSerializer.Serialize(spots));
        Sets.Sort(s, set);
        SafeFile.Quietly("remove the old far shapes", () => File.Delete(Path.Combine(set, "far shapes.glb")));   // it isn't written when there are none
        Shapes.WriteFar(s, set);
    }

    // what to do with one far LOD mesh when the mod is made
    public sealed class Work {
        public Hiding.Thing Thing;
        public HashSet<int> Gone = new();   // pieces that are no longer drawn
        public List<(uint near, GameMesh.Edited e, HashSet<int> pieces)> Redraw = new();   // edited shapes drawn in their place
    }

    // carries changes over to the far LOD, only where it's known where they go. by: the pictures of each mesh in the mod, shape: edited
    // shapes, mine: those the person made, hide: hidden pieces. A sheet with a new picture in its square is added to by
    public static Dictionary<uint, Work> Carry(Settings s, string set, SortedDictionary<uint, SortedDictionary<int, (string png, bool srgb)>> by,
        Dictionary<uint, (GameMesh m, GameMesh.Edited e)> shape, HashSet<uint> mine, Dictionary<uint, HashSet<int>> hide, string tmp, List<string> notes) {
        var r = new Dictionary<uint, Work>();
        var spots = Load(set);
        if (spots.Count == 0)
            return r;
        var changed = mine.Concat(hide.Keys).Concat(by.Where(x => x.Value.ContainsKey(0)).Select(x => x.Key)).Distinct()
            .Where(m => !spots.Any(q => Id(q.Far) == m)).Where(m => !Sets.Same(set).Any(g => g.Skip(1).Contains(m))).ToList();
        foreach (var m in changed.Where(m => !spots.Any(q => q.Near != "" && Id(q.Near) == m)))
            notes?.Add("The far LOD keeps the game's look for " + s.Label(m) + ": it couldn't be matched there. Change it yourself in the " + Sets.Far + " pictures.");
        foreach (var g in spots.Where(q => q.Near != "" && changed.Contains(Id(q.Near))).GroupBy(q => q.Far)) {
            var far = Id(g.Key);
            var raw = Shapes.Raw(set, g.Key);
            if (!File.Exists(raw))
                continue;
            var w = new Work { Thing = Hiding.Split(GameMesh.Load(raw, g.Key)) };
            bool own = by.ContainsKey(far) && by[far].ContainsKey(0);   // a picture or shape made for it by hand wins
            bool shaped = shape.ContainsKey(far) || hide.ContainsKey(far);
            Bitmap sheet = null;
            var png = Sets.Find(set, g.Key + "_t00.png");
            foreach (var q in g) {
                var near = Id(q.Near);
                var cut = Pieces(w.Thing, q);
                if (!shaped && mine.Contains(near)) {
                    var e = shape[near].e;
                    w.Gone.UnionWith(cut);
                    w.Redraw.Add((near, new() { Id = g.Key, Parts = e.Parts, P = e.P, Nn = e.Nn, U0 = e.U0, U1 = e.U1, S = e.P.Select(_ => ((int[])null, (float[])null)).ToList() }, cut));
                    continue;   // its square isn't drawn any more
                }
                if (!shaped && hide.TryGetValue(near, out var gone)) {
                    var t = Hiding.Split(GameMesh.Load(Shapes.Raw(set, q.Near), q.Near));
                    w.Gone.UnionWith(Enumerable.Range(0, t.Pieces).All(gone.Contains) ? cut : Lods.Hidden(t, gone, w.Thing).Where(cut.Contains));
                }
                if (!own && by.TryGetValue(near, out var d) && d.TryGetValue(0, out var p) && File.Exists(png)) {
                    sheet ??= TextureFile.Open(png);
                    using var from = TextureFile.Open(p.png);
                    using var to = Graphics.FromImage(sheet);
                    using var a = new ImageAttributes();
                    a.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                    to.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    to.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    int x = q.X * sheet.Width / q.Cols, y = q.Y * sheet.Height / q.Rows;
                    to.DrawImage(from, new Rectangle(x, y, (q.X + 1) * sheet.Width / q.Cols - x, (q.Y + 1) * sheet.Height / q.Rows - y), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel, a);
                }
            }
            if (sheet != null) {
                using (sheet) {
                    var at = Path.Combine(tmp, g.Key + " sheet.png");
                    sheet.Save(at, ImageFormat.Png);
                    var alpha = png[..^4] + "_alpha.png";
                    if (File.Exists(alpha))
                        File.Copy(alpha, at[..^4] + "_alpha.png", true);
                    if (!by.ContainsKey(far))
                        by[far] = new();
                    by[far][0] = (at, PictureNote.Of(png).Srgb);
                }
            }
            if (w.Gone.Count > 0 || w.Redraw.Count > 0) {
                by.TryAdd(far, new());
                r[far] = w;
            }
        }
        return r;
    }
}
