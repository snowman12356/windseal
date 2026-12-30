using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
namespace WwmTool;

// An edited shape written in the original's vertex format
public partial class GameMesh {
    // returns the ini lines and writes the buffers; every original draw keeps its own range, so the game's draw calls stay as they are
    // only: the only original points to copy from. file: what the files are called, when not after the mesh
    public (string over, string res, List<string> notes) Build(Edited e, string dir, string id, bool lod = false, HashSet<uint> only = null, string file = null) {   // lod: made for a more detailed version of this mesh
        int n = e.P.Count;
        var notes = new List<string>();
        if (n > 1_000_000)
            throw new UserError(Id + " has " + n.ToString("N0") + " points, which is far too many for the game.");
        var OP = new Vector3[Count];
        for (int i = 0; i < Count; i++)
            OP[i] = Pos(i);
        bool hasUv = El("TEXCOORD") != null;
        var OU = hasUv ? Enumerable.Range(0, Count).Select(i => Uv(i, 0)).ToArray() : null;
        var tree = new Tree(only == null ? OP : OP.Select((p, i) => only.Contains((uint)i) ? p : new Vector3(float.NaN)).ToArray(), OU);
        var near = new int[n];
        var far = new float[n];
        Parallel.For(0, n, i => near[i] = tree.Near(e.P[i], e.U0[i], out far[i]));
        bool flip = Flip();
        var tan = new Vector3[n];
        var bit = new Vector3[n];
        foreach (var (_, ix) in e.Parts)
            for (int i = 0; i + 2 < ix.Length; i += 3) {
                int a = (int)ix[i], b = (int)ix[i + 1], c = (int)ix[i + 2];
                var p1 = e.P[b] - e.P[a];
                var p2 = e.P[c] - e.P[a];
                var u1 = e.U0[b] - e.U0[a];
                var u2 = e.U0[c] - e.U0[a];
                float det = u1.X * u2.Y - u2.X * u1.Y;
                if (Math.Abs(det) < 1e-12f)
                    continue;
                var t = (p1 * u2.Y - p2 * u1.Y) / det;
                var s = (p2 * u1.X - p1 * u2.X) / det;
                foreach (var v in new[] { a, b, c }) {
                    tan[v] += t;
                    bit[v] += s;
                }
            }
        var te = El("TANGENT");
        var be = El("BINORMAL");
        float st = 1, sb = 1;
        if (te != null && hasUv) {
            double x = 0, y = 0;
            bool about = lod && far.Count(d => d < 1e-4f) < 10;   // hardly a point in the same place: go by the nearest ones
            for (int i = 0; i < n; i++)
                if (about || far[i] < 1e-4f) {
                    x += Vector3.Dot(N(tan[i]), Dir(te, near[i]));
                    if (be != null)
                        y += Vector3.Dot(N(bit[i]), Dir(be, near[i]));
                }
            if (x < 0)
                st = -1;
            if (y < 0)
                sb = -1;
        }
        bool sameUv(int i) => !hasUv || Vector2.Distance(OU[near[i]], e.U0[i]) < 1e-3f;
        int maxBone = Skinned
            ? Enumerable.Range(0, Count).Max(i => { var (j, w) = Skin(i); int q = 0; for (int k = 0; k < 4; k++) if (w[k] > 0) q = Math.Max(q, j[k]); return q; })
            : 0;
        int guessed = 0;
        bool cut = false, pk = AnyPacked;
        var ne = El("NORMAL");
        var data = Slots.Select(s => new byte[n * s.Stride]).ToArray();
        for (int i = 0; i < n; i++) {
            int o = near[i];
            for (int s = 0; s < Slots.Count; s++)
                Buffer.BlockCopy(Slots[s].Data, o * Slots[s].Stride, data[s], i * Slots[s].Stride, Slots[s].Stride);
            void Put(Attr x, Vector4 v) {
                if (x == null)
                    return;
                int s = Slots.FindIndex(q => q.Slot == x.Slot);
                Fmt.Write(data[s], i * Slots[s].Stride + x.Off, x.Fmt, v);
            }
            var pe = El("POSITION");
            if (far[i] > 1e-6f) {
                var old = Get(pe, o);
                Put(pe, pk ? PackPos(e.P[i], ref cut) : new(e.P[i], old.W));
            }
            var nrm = e.Nn[i];
            bool kept = far[i] < 1e-4f && sameUv(i) && ne != null && Vector3.Dot(N(Dir(ne, o)), nrm) > .999f;
            if (!kept) {
                if (ne != null)
                    Put(ne, PackDir(ne, nrm, Get(ne, o).W));
                if (te != null) {
                    var t = tan[i] * st;
                    t = N(t - nrm * Vector3.Dot(nrm, t));
                    var b = bit[i] * sb;
                    b = N(b - nrm * Vector3.Dot(nrm, b) - t * Vector3.Dot(t, b));
                    Put(te, PackDir(te, t, Get(te, o).W));
                    if (be != null)
                        Put(be, PackDir(be, b, Get(be, o).W));
                }
            }
            if (!sameUv(i))
                Put(El("TEXCOORD"), PackUv(e.U0[i]));
            if (El("TEXCOORD", 1) is { } u2)
                if (Vector2.Distance(Uv(o, 1), e.U1[i]) > 1e-3f)
                    Put(u2, PackUv(e.U1[i]));
            if (Skinned) {
                var (j, w) = e.S[i];
                if (j == null) {
                    guessed++;
                    continue;
                }
                if (j.Max() > maxBone)
                    throw new UserError(Id + " uses bone " + j.Max() + ", but the game only has bones 0 to " + maxBone + " for it.");
                var q = w.Select(x => (int)MathF.Round(x * 255)).ToArray();
                q[0] += 255 - q.Sum();
                Put(El("BLENDINDICES"), new(j[0], j.Length > 1 ? j[1] : j[0], j.Length > 2 ? j[2] : j[0], j.Length > 3 ? j[3] : j[0]));
                Put(El("BLENDWEIGHT"), new(q[0] / 255f, q.Length > 1 ? q[1] / 255f : 0, q.Length > 2 ? q[2] / 255f : 0, q.Length > 3 ? q[3] / 255f : 0));
            }
        }
        if (guessed > 0 && !lod)
            notes.Add(guessed.ToString("N0") + " points of " + Id + " had no bone weights, so they copy the nearest original point.");
        if (cut)
            notes.Add("Parts of " + Id + " stick out further than the game's packed format allows, so they were pulled in.");
        if (Moving)
            notes.Add(Id + " looks like cloth the game moves itself. A replaced shape may stay stiff.");
        int total = Math.Max(Index.Length, Ranges.Max(r => r.First + r.Count));
        var tris = new List<uint>[Ranges.Count];
        for (int k = 0; k < tris.Length; k++)
            tris[k] = new();
        foreach (var (part, ix) in e.Parts) {
            var l = tris[Math.Min(part, tris.Length - 1)];
            for (int i = 0; i + 2 < ix.Length; i += 3) {
                l.Add(ix[i]);
                l.Add(flip ? ix[i + 2] : ix[i + 1]);
                l.Add(flip ? ix[i + 1] : ix[i + 2]);
            }
        }
        int chunks = Enumerable.Range(0, tris.Length).Max(k => Math.Max(1, (tris[k].Count + Ranges[k].Count / 3 * 3 - 1) / Math.Max(3, Ranges[k].Count / 3 * 3)));
        if (chunks > 400)
            throw new UserError(Id + " has far more triangles than the original, so the game would have to draw it " + chunks + " times. Simplify it first.");
        var ov = new StringBuilder("handling = skip\n");
        var rs = new StringBuilder();
        for (int s = 0; s < Slots.Count; s++) {
            var f = (file ?? Id) + "_vb" + Slots[s].Slot + ".buf";
            File.WriteAllBytes(Path.Combine(dir, f), data[s]);
            ov.Append("vb" + Slots[s].Slot + " = Resource_" + id + "_vb" + Slots[s].Slot + "\n");
            rs.Append("\n[Resource_" + id + "_vb" + Slots[s].Slot + "]\ntype = Buffer\nstride = " + Slots[s].Stride + "\nfilename = " + f + "\n");
        }
        var draw = new StringBuilder();
        for (int c = 0; c < chunks; c++) {
            var ib = new uint[total];
            for (int k = 0; k < tris.Length; k++) {
                int cap = Ranges[k].Count / 3 * 3, from = c * cap, m = Math.Clamp(tris[k].Count - from, 0, cap);
                for (int i = 0; i < m; i++)
                    ib[Ranges[k].First + i] = tris[k][from + i];
            }
            var f = (file ?? Id) + "_" + c + ".ib";
            File.WriteAllBytes(Path.Combine(dir, f), MemoryMarshal.AsBytes(ib.AsSpan()).ToArray());
            draw.Append("ib = Resource_" + id + "_ib" + c + "\ndraw = from_caller\n");
            rs.Append("\n[Resource_" + id + "_ib" + c + "]\ntype = Buffer\nformat = DXGI_FORMAT_R32_UINT\nfilename = " + f + "\n");
        }
        return (ov.ToString() + "@TEX@" + draw, rs.ToString(), notes);
    }

    // Blender splits shared points, so compare triangles instead of counting points
    public bool SameAs(Edited e) {
        string K(Vector3 p, Vector2 u, (int[] j, float[] w) s) =>
            $"{MathF.Round(p.X, 4) + 0f:0.0000},{MathF.Round(p.Y, 4) + 0f:0.0000},{MathF.Round(p.Z, 4) + 0f:0.0000},{MathF.Round(u.X, 3) + 0f:0.000},{MathF.Round(u.Y, 3) + 0f:0.000},"
                + (s.j == null ? ""
                : string.Join("/", s.j.Zip(s.w).Where(z => z.Second > .02f).OrderBy(z => z.First).Select(z => z.First + ":" + MathF.Round(z.Second, 1))));
        bool uv = El("TEXCOORD") != null;
        string T(string a, string b, string c) {
            var l = new[] { a, b, c };
            Array.Sort(l, StringComparer.Ordinal);
            return string.Join("|", l);
        }
        var mine = new Dictionary<string, int>();
        var k0 = Enumerable.Range(0, Count).Select(i => K(Pos(i), uv ? Uv(i, 0) : default, Skinned ? Skin(i) : default)).ToArray();
        int n = 0;
        foreach (var r in Ranges)
            for (int i = r.First; i + 2 < r.First + r.Count; i += 3) {
                uint a = Index[i], b = Index[i + 1], c = Index[i + 2];
                if (a == b || b == c || a == c || a >= Count || b >= Count || c >= Count)
                    continue;
                var t = T(k0[a], k0[b], k0[c]);
                mine[t] = mine.GetValueOrDefault(t) + 1;
                n++;
            }
        var k1 = Enumerable.Range(0, e.P.Count).Select(i => K(e.P[i], uv ? e.U0[i] : default, e.S[i])).ToArray();
        int same = 0, all = 0;
        foreach (var (_, x) in e.Parts)
            for (int i = 0; i + 2 < x.Length; i += 3) {
                all++;
                var t = T(k1[x[i]], k1[x[i + 1]], k1[x[i + 2]]);
                if (mine.GetValueOrDefault(t) > 0) {
                    mine[t]--;
                    same++;
                }
            }
        return all == n && same >= n * 995 / 1000;
    }
}

// nearest original point; among points in the same place, the one with the closest UV
sealed class Tree {
    readonly Vector3[] p;
    readonly Vector2[] u;
    readonly int[] ix;

    public Tree(Vector3[] pts, Vector2[] uv) {
        p = pts;
        u = uv;
        ix = Enumerable.Range(0, pts.Length).Where(i => float.IsFinite(pts[i].LengthSquared())).ToArray();
        if (ix.Length == 0)
            throw new UserError("The original mesh has no usable points.");
        Split(0, ix.Length, 0);
    }

    static float A(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;

    void Split(int lo, int hi, int a) {
        if (hi - lo < 9)
            return;
        int mid = (lo + hi) / 2;
        Array.Sort(ix, lo, hi - lo, Comparer<int>.Create((x, y) => A(p[x], a).CompareTo(A(p[y], a))));
        Split(lo, mid, (a + 1) % 3);
        Split(mid + 1, hi, (a + 1) % 3);
    }

    void Try(int i, Vector3 q, Vector2 w, ref int best, ref float bd) {
        float d = (p[i] - q).LengthSquared() + (u != null ? 1e-8f * MathF.Min(100, Vector2.DistanceSquared(u[i], w)) : 0);
        if (d < bd) {
            bd = d;
            best = i;
        }
    }

    void Look(int lo, int hi, int a, Vector3 q, Vector2 w, ref int best, ref float bd) {
        if (hi - lo < 9) {
            for (int i = lo; i < hi; i++)
                Try(ix[i], q, w, ref best, ref bd);
            return;
        }
        int mid = (lo + hi) / 2;
        Try(ix[mid], q, w, ref best, ref bd);
        float d = A(q, a) - A(p[ix[mid]], a);
        int n = (a + 1) % 3;
        if (d <= 0) {
            Look(lo, mid, n, q, w, ref best, ref bd);
            if (d * d <= bd)
                Look(mid + 1, hi, n, q, w, ref best, ref bd);
        } else {
            Look(mid + 1, hi, n, q, w, ref best, ref bd);
            if (d * d <= bd)
                Look(lo, mid, n, q, w, ref best, ref bd);
        }
    }

    public int Near(Vector3 q, Vector2 w, out float dist) {
        int best = ix[0];
        float bd = float.MaxValue;
        Look(0, ix.Length, 0, q, w, ref best, ref bd);
        dist = Vector3.Distance(p[best], q);
        return best;
    }
}
