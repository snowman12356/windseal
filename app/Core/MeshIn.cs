using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;

public partial class GameMesh {
    // ---------- in: a mesh from an edited .glb, written in the original's vertex format
    public class Edited {
        public string Id;
        public List<(int part, uint[] ix)> Parts = new();
        public List<Vector3> P = new(), Nn = new();

        public List<Vector2> U0 = new(), U1 = new();

        public List<(int[] j, float[] w)> S = new();
    }

    public static List<Edited> ReadGlb(string file) {
        try {
            return Parse(file);
        } catch (Exception e) when (e is not (IOException or UnauthorizedAccessException or UserError)) {
            throw new UserError("That .glb file can't be read. It may be damaged or incomplete, so export it from Blender again. If that doesn't help, Tools, Logs and report, says why.", e);
        }
    }

    static List<Edited> Parse(string file) {
        var b = File.ReadAllBytes(file);
        if (b.Length < 20 || BitConverter.ToUInt32(b) != 0x46546C67)
            throw new UserError("That isn't a .glb file. In Blender, use File > Export > glTF 2.0 and pick glTF Binary (.glb).");
        int jl = BitConverter.ToInt32(b, 12);
        using var d = JsonDocument.Parse(b.AsMemory(20, jl));
        var g = d.RootElement;
        int bo = 20 + jl + 8;
        JsonElement A(string k) => g.TryGetProperty(k, out var x) ? x : default;
        int I(JsonElement e, string k, int def = -1) => e.TryGetProperty(k, out var x) ? x.GetInt32() : def;
        if (g.TryGetProperty("extensionsRequired", out var xr) && xr.GetArrayLength() > 0)
            throw new UserError("The file uses " + xr[0].GetString() + ". Export again with compression turned off.");
        float[] Read(int a, int k) {
            var q = A("accessors")[a];
            int ct = I(q, "componentType"), n = I(q, "count");
            var r = new float[n * k];
            if (!q.TryGetProperty("bufferView", out var bv))
                return r;
            var v = A("bufferViews")[bv.GetInt32()];
            int cs = ct is 5120 or 5121 ? 1 : ct is 5122 or 5123 ? 2 : 4;
            int st = I(v, "byteStride", cs * k), o = bo + I(v, "byteOffset", 0) + I(q, "byteOffset", 0);
            bool nm = q.TryGetProperty("normalized", out var z) && z.GetBoolean();
            for (int i = 0; i < n; i++)
                for (int c = 0; c < k; c++) {
                    int p = o + i * st + c * cs;
                    r[i * k + c] = ct switch {
                        5126 => BitConverter.ToSingle(b, p),
                        5125 => BitConverter.ToUInt32(b, p),
                        5123 => BitConverter.ToUInt16(b, p) / (nm ? 65535f : 1),
                        5122 => BitConverter.ToInt16(b, p) / (nm ? 32767f : 1),
                        5121 => b[p] / (nm ? 255f : 1),
                        _ => (sbyte)b[p] / (nm ? 127f : 1)
                    };
                }
            return r;
        }
        uint[] Ix(int a) {
            var q = A("accessors")[a];
            int ct = I(q, "componentType"), n = I(q, "count");
            var v = A("bufferViews")[I(q, "bufferView")];
            int o = bo + I(v, "byteOffset", 0) + I(q, "byteOffset", 0);
            var r = new uint[n];
            for (int i = 0; i < n; i++)
                r[i] = ct == 5125 ? BitConverter.ToUInt32(b, o + 4 * i) : ct == 5123 ? BitConverter.ToUInt16(b, o + 2 * i) : b[o + i];
            return r;
        }
        var nodes = A("nodes");
        int nn = nodes.ValueKind == JsonValueKind.Array ? nodes.GetArrayLength() : 0;
        var par = Enumerable.Repeat(-1, nn).ToArray();
        for (int i = 0; i < nn; i++)
            if (nodes[i].TryGetProperty("children", out var ch))
                foreach (var c in ch.EnumerateArray())
                    par[c.GetInt32()] = i;
        Matrix4x4 Loc(int i) {
            var e = nodes[i];
            float[] F(string k) => e.TryGetProperty(k, out var x) ? x.EnumerateArray().Select(y => y.GetSingle()).ToArray() : null;
            var m = F("matrix");
            if (m != null)
                return new(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
            var t = F("translation");
            var r = F("rotation");
            var s = F("scale");
            return (s == null ? Matrix4x4.Identity : Matrix4x4.CreateScale(s[0], s[1], s[2])) * (r == null ? Matrix4x4.Identity
                : Matrix4x4.CreateFromQuaternion(new(r[0], r[1], r[2], r[3]))) * (t == null ? Matrix4x4.Identity : Matrix4x4.CreateTranslation(t[0], t[1], t[2]));
        }
        Matrix4x4 World(int i) {
            var m = Loc(i);
            int deep = 0;
            for (int p = par[i]; p >= 0; p = par[p]) {
                if (++deep > nn)
                    throw new InvalidDataException();
                m *= Loc(p);
            }
            return m;
        }
        var by = new Dictionary<string, Edited>();
        for (int i = 0; i < nn; i++) {
            int mi = I(nodes[i], "mesh");
            if (mi < 0)
                continue;
            var me = A("meshes")[mi];
            string nm = (nodes[i].TryGetProperty("name", out var q1) ? q1.GetString() : "") + " " + (me.TryGetProperty("name", out var q2) ? q2.GetString() : "");
            int sk = I(nodes[i], "skin");
            var W = sk >= 0 ? Matrix4x4.Identity : World(i);
            Matrix4x4.Invert(W, out var wi);
            var Nw = Matrix4x4.Transpose(wi);
            var joints = sk >= 0
                ? A("skins")[sk].GetProperty("joints").EnumerateArray().Select(x => nodes[x.GetInt32()].TryGetProperty("name", out var y) ? y.GetString() : "")
                .ToArray()
                : null;
            foreach (var p in me.GetProperty("primitives").EnumerateArray()) {
                if (I(p, "mode", 4) != 4)
                    continue;
                int mt = I(p, "material");
                var mn = mt >= 0 && A("materials")[mt].TryGetProperty("name", out var y1) ? y1.GetString() : "";
                var h = Regex.Match(mn, Shapes.PartName);
                var id = h.Success ? h.Groups[1].Value : Regex.Match(nm, @"\b[0-9a-f]{8}\b").Value;
                if (id == "" && nm.TrimStart().StartsWith("Icosphere"))
                    continue;
                if (id == "")
                    throw new UserError("\"" + nm.Trim()
                        + "\" has lost its mesh ID. Keep the 8-character ID at the start of the object's name, or keep one of the original materials on it.");
                int part = h.Success ? int.Parse(h.Groups[2].Value) : 0;
                if (!by.TryGetValue(id, out var ed))
                    by[id] = ed = new Edited { Id = id };
                var at = p.GetProperty("attributes");
                uint off = (uint)ed.P.Count;
                var P = Read(at.GetProperty("POSITION").GetInt32(), 3);
                int n = P.Length / 3;
                float[] O(string k, int c) => at.TryGetProperty(k, out var x) ? Read(x.GetInt32(), c) : null;
                var N3 = O("NORMAL", 3);
                var u0 = O("TEXCOORD_0", 2);
                var u1 = O("TEXCOORD_1", 2);
                var j0 = O("JOINTS_0", 4);
                var w0 = O("WEIGHTS_0", 4);
                var j1 = O("JOINTS_1", 4);
                var w1 = O("WEIGHTS_1", 4);
                for (int v = 0; v < n; v++) {
                    ed.P.Add(Vector3.Transform(new(P[3 * v], P[3 * v + 1], P[3 * v + 2]), W));
                    ed.Nn.Add(N3 == null ? Vector3.UnitY : N(Vector3.TransformNormal(new(N3[3 * v], N3[3 * v + 1], N3[3 * v + 2]), Nw)));
                    ed.U0.Add(u0 == null ? default : new(u0[2 * v], u0[2 * v + 1]));
                    ed.U1.Add(u1 != null ? new(u1[2 * v], u1[2 * v + 1]) : ed.U0[^1]);
                    if (j0 == null || w0 == null || joints == null) {
                        ed.S.Add((null, null));
                        continue;
                    }
                    var l = new List<(int b, float w)>();
                    for (int c = 0; c < 8; c++) {
                        float w = c < 4 ? w0[4 * v + c] : w1 == null ? 0 : w1[4 * v + c - 4];
                        if (w <= 0)
                            continue;
                        int j = (int)(c < 4 ? j0[4 * v + c] : j1[4 * v + c - 4]);
                        var bn = j < joints.Length ? joints[j] : "";
                        var z = Regex.Match(bn, @"([0-9a-f]{8})_bone_([0-9]{3})");
                        if (!z.Success)
                            throw new UserError("The bone \"" + bn + "\" isn't one of the original bones. Paint weights only on bones named " + id + "_bone_…");
                        if (z.Groups[1].Value != id)
                            throw new UserError("Part of " + id + " is weighted to a bone of " + z.Groups[1].Value + ". Each mesh has to use its own bones.");
                        int bi = int.Parse(z.Groups[2].Value);
                        l.Add((bi, w));
                    }
                    var top = l.GroupBy(x => x.b).Select(x => (b: x.Key, w: x.Sum(y => y.w))).OrderByDescending(x => x.w).Take(4).ToList();
                    float t = top.Sum(x => x.w);
                    ed.S.Add(t <= 0 ? (null, null) : (top.Select(x => x.b).ToArray(), top.Select(x => x.w / t).ToArray()));
                }
                uint[] ix = p.TryGetProperty("indices", out var xi) ? Ix(xi.GetInt32()) : Enumerable.Range(0, n).Select(x => (uint)x).ToArray();
                if (ix.Any(x => x >= n))
                    throw new InvalidDataException();
                ed.Parts.Add((part, ix.Select(x => x + off).ToArray()));
            }
        }
        if (by.Count == 0)
            throw new UserError("There's no mesh in that file.");
        return by.Values.ToList();
    }
}
