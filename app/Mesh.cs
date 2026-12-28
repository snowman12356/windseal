using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;
// a mesh exactly as the game had it: vertex format, raw vertex data, indices, and the index ranges it's drawn in
public class GameMesh {
    public class Attr {
        public string Sem;
        public int Idx, Fmt, Slot, Off, Rate;
    }

    public class Sl {
        public int Slot, Stride;
        public byte[] Data;
    }

    public class Rg {
        public int Count, First, Base;
    }

    public string Id;
    public List<Attr> Els = new();
    public List<Sl> Slots = new();
    public List<Rg> Ranges = new();
    public float[] B0;
    public bool Moving;
    public uint[] Index;

    public int Count,
        Base;

    /* already added to Index */
    public List<Rg> AllRanges = new();

    public static GameMesh Load(string f, string id) {
        using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(f)));
        if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "WWMMESH1")
            throw new Exception("That isn't a mesh this tool saved.");
        int ne = r.ReadInt32(), ns = r.ReadInt32(), ib = r.ReadInt32(), isz = r.ReadInt32(), nr = r.ReadInt32(), hb = r.ReadInt32();
        var m = new GameMesh { Id = id, Moving = r.ReadInt32() != 0 };
        r.ReadInt32();
        if (ne is < 1 or > 16 || ns is < 1 or > 4 || nr is < 0 or > 32)
            throw new Exception("The saved mesh is damaged.");
        for (int i = 0; i < ne; i++) {
            var s = Encoding.ASCII.GetString(r.ReadBytes(32)).TrimEnd('\0');
            int z = s.IndexOf('\0');
            m.Els.Add(new Attr {
                Sem = (z >= 0 ? s[..z] : s).ToUpperInvariant(), Idx = r.ReadInt32(), Fmt = r.ReadInt32(), Slot = r.ReadInt32(), Off = r.ReadInt32(),
                Rate = r.ReadInt32()
            });
        }
        var sz = new List<int>();
        for (int i = 0; i < ns; i++) {
            m.Slots.Add(new Sl { Slot = r.ReadInt32(), Stride = r.ReadInt32() });
            sz.Add(r.ReadInt32());
            r.ReadInt32();
        }
        for (int i = 0; i < nr; i++)
            m.Ranges.Add(new Rg { Count = r.ReadInt32(), First = r.ReadInt32(), Base = r.ReadInt32() });
        var b0 = new float[148];
        for (int i = 0; i < 148; i++)
            b0[i] = r.ReadSingle();
        if (hb != 0)
            m.B0 = b0;
        for (int i = 0; i < ns; i++) {
            m.Slots[i].Data = r.ReadBytes(sz[i]);
            if (m.Slots[i].Data.Length != sz[i])
                throw new Exception("The saved mesh is cut short.");
        }
        var x = r.ReadBytes(ib);
        m.Index = new uint[x.Length / isz];
        for (int i = 0; i < m.Index.Length; i++)
            m.Index[i] = isz == 2 ? BitConverter.ToUInt16(x, i * 2) : BitConverter.ToUInt32(x, i * 4);
        // "append" offsets and the ranges
        foreach (var g in m.Els.GroupBy(e => e.Slot)) {
            int at = 0;
            foreach (var e in g) {
                if (e.Off == -1)
                    e.Off = at;
                at = e.Off + Fmt.Size(e.Fmt);
            }
        }
        m.Count = m.Slots.Min(s => s.Data.Length / s.Stride);
        int bas = m.Ranges.Select(q => q.Base).Distinct().Count() == 1 ? m.Ranges[0].Base : 0;
        if (bas > 0)
            for (int i = 0; i < m.Index.Length; i++)
                m.Index[i] += (uint)bas;
        m.Base = Math.Max(0, bas);
        var rg = m.Ranges.Where(q => q.Count > 0 && q.First >= 0 && q.First + q.Count <= m.Index.Length).OrderByDescending(q => q.Count).ToList();
        m.AllRanges = rg;
        var keep = new List<Rg>();
        foreach (var q in rg)
            if (!keep.Any(k => q.First < k.First + k.Count && k.First < q.First + q.Count))
                keep.Add(q);
        if (keep.Count == 0)
            keep.Add(new Rg { Count = m.Index.Length / 3 * 3 });
        m.Ranges = keep.OrderBy(q => q.First).ToList();
        if (m.El("POSITION") == null)
            throw new Exception("This mesh's vertex format isn't one the tool can read.");
        return m;
    }

    public Attr El(string s, int i = 0) => Els.FirstOrDefault(e => e.Sem == s && e.Idx == i && e.Rate == 0);

    Sl SlotOf(Attr e) => Slots.FirstOrDefault(s => s.Slot == e.Slot);

    public Vector4 Get(Attr e, int v) {
        var s = SlotOf(e);
        return Fmt.Read(s.Data, v * s.Stride + e.Off, e.Fmt);
    }

    int Mode => B0 == null ? 0 : (int)(B0[80] + .01f);
    Vector3 Lo => new(B0[72], B0[73], B0[74]);
    Vector3 Hi => new(B0[76], B0[77], B0[78]);

    bool UvWide => B0 != null && (int)(B0[81] + .01f) >= 1;

    // the same unpacking the game's vertex shader does
    bool Packed(Vector4 p) => Mode is 1 or 2 && Math.Abs(p.W - 255) > .001f;

    public Vector3 Pos(int v) {
        var e = El("POSITION");
        var p = Get(e, v);
        if (Fmt.Parts(e.Fmt) < 4)
            p.W = 1;
        if (!Packed(p))
            return new(p.X, p.Y, p.Z);
        var x = Hi - Lo;
        if (Mode == 1)
            return new Vector3(p.X, p.Y, p.Z) * x + Lo;
        uint bx = (uint)(p.Z * 255 + .01f), by = (uint)(p.Y * 255 + .01f), bz = (uint)(p.X * 255 + .01f), bw = (uint)(p.W * 255 + .01f);
        uint qx = ((bw >> 5 & 7) << 8) | bx & 255, qy = ((bw >> 3 & 3) << 8) | by & 255, qz = ((bw & 7) << 8) | bz & 255;
        return x * new Vector3(qx, qy, qz) * new Vector3(BitConverter.UInt32BitsToSingle(0x3a001002), BitConverter.UInt32BitsToSingle(0x3a802008),
            BitConverter.UInt32BitsToSingle(0x3a001002))
            + Lo;
    }

    bool AnyPacked {
        get {
            var e = El("POSITION");
            var p = Get(e, 0);
            if (Fmt.Parts(e.Fmt) < 4)
                p.W = 1;
            return Packed(p);
        }
    }

    Vector4 PackPos(Vector3 q, ref bool cut) {
        var x = Hi - Lo;
        var t = new Vector3((q.X - Lo.X) / x.X, (q.Y - Lo.Y) / x.Y, (q.Z - Lo.Z) / x.Z);
        var c = Vector3.Clamp(t, Vector3.Zero, Vector3.One);
        if ((c - t).Length() > .002f)
            cut = true;
        if (Mode == 1)
            return new(c, Get(El("POSITION"), 0).W);
        uint a = (uint)MathF.Round(c.X * 2047), b = (uint)MathF.Round(c.Y * 1023), d = (uint)MathF.Round(c.Z * 2047);
        uint w = (a >> 8) << 5 | (b >> 8) << 3 | d >> 8;
        return new((d & 255) / 255f, (b & 255) / 255f, (a & 255) / 255f, w / 255f);
    }

    public Vector2 Uv(int v, int i) {
        var p = Get(El("TEXCOORD", i), v);
        var u = new Vector2(p.X, p.Y);
        return AnyPacked && UvWide ? u * 2 - new Vector2(.5f) : u;
    }

    Vector4 PackUv(Vector2 u) => AnyPacked && UvWide ? new((u.X + .5f) / 2, (u.Y + .5f) / 2, 0, 0) : new(u, 0, 0);
    static bool Un(Attr e) => e.Fmt is 28 or 87 or 24 or 11 or 35;

    public Vector3 Dir(Attr e, int v) {

        var p = Get(e, v);
        var d = new Vector3(p.X, p.Y, p.Z);
        return Un(e) ? d * 2 - Vector3.One : d;
    }

    static Vector4 PackDir(Attr e, Vector3 d, float w) => Un(e) ? new((d + Vector3.One) / 2, w) : new(d, w);

    static Vector3 N(Vector3 v) {

        float l = v.Length();
        return l > 1e-8f ? v / l : Vector3.UnitY;
    }

    public bool Skinned => El("BLENDINDICES") != null && El("BLENDWEIGHT") != null;

    public (int[] j, float[] w) Skin(int v) {

        var a = Get(El("BLENDINDICES"), v);
        var b = Get(El("BLENDWEIGHT"), v);
        return (new[] { (int)a.X, (int)a.Y, (int)a.Z, (int)a.W }, new[] { b.X, b.Y, b.Z, b.W });
    }

    // ---------- out: one .glb with every mesh, its skeleton as named bones, and its colour picture
    public static void ToGlb(string file, List<(GameMesh m, string name, string png)> all) {
        var bin = new MemoryStream();
        var views = new List<object>();
        var acc = new List<object>();
        var meshes = new List<object>();
        var nodes = new List<object>();
        var skins = new List<object>();
        var mats = new List<object>();
        var texs = new List<object>();
        var imgs = new List<object>();
        var top = new List<int>();
        int View(byte[] b, int target) {
            while (bin.Length % 4 != 0)
                bin.WriteByte(0);
            int o = (int)bin.Length;
            bin.Write(b);
            views.Add(target == 0 ? new {
                buffer = 0, byteOffset = o, byteLength = b.Length
            } : new {
                buffer = 0, byteOffset = o, byteLength = b.Length, target
            });
            return views.Count - 1;
        }
        int Floats(float[] f, string type, bool box = false) {
            int k = type switch {
                "VEC2" => 2,
                "VEC3" => 3,
                "MAT4" => 16,
                _ => 4
            };
            var v = View(MemoryMarshal.AsBytes(f.AsSpan()).ToArray(), type == "MAT4" ? 0 : 34962);
            if (box) {
                var lo = Enumerable.Repeat(float.MaxValue, k).ToArray();
                var hi = Enumerable.Repeat(float.MinValue, k).ToArray();
                for (int i = 0; i < f.Length; i++) {
                    lo[i % k] = Math.Min(lo[i % k], f[i]);
                    hi[i % k] = Math.Max(hi[i % k], f[i]);
                }
                acc.Add(new {
                    bufferView = v, componentType = 5126, count = f.Length / k, type, min = lo, max = hi
                });
            } else
                acc.Add(new {
                    bufferView = v, componentType = 5126, count = f.Length / k, type
                });
            return acc.Count - 1;
        }
        foreach (var (m, name, png) in all) {
            int n = m.Count;
            var P = new float[n * 3];
            for (int i = 0; i < n; i++) {
                var p = m.Pos(i);
                (P[3 * i], P[3 * i + 1], P[3 * i + 2]) = (p.X, p.Y, p.Z);
            }
            var at = new Dictionary<string, int> { ["POSITION"] = Floats(P, "VEC3", true) };
            var ne = m.El("NORMAL");
            if (ne != null) {
                var f = new float[n * 3];
                for (int i = 0; i < n; i++) {
                    var d = N(m.Dir(ne, i));
                    (f[3 * i], f[3 * i + 1], f[3 * i + 2]) = (d.X, d.Y, d.Z);
                }
                at["NORMAL"] = Floats(f, "VEC3");
            }
            for (int u = 0; u < 2; u++)
                if (m.El("TEXCOORD", u) != null) {
                    var f = new float[n * 2];
                    for (int i = 0; i < n; i++) {
                        var d = m.Uv(i, u);
                        (f[2 * i], f[2 * i + 1]) = (d.X, d.Y);
                    }
                    at["TEXCOORD_" + u] = Floats(f, "VEC2");
                }
            int skin = -1;
            if (m.Skinned) {
                var J = new ushort[n * 4];
                var W = new float[n * 4];
                var sum = new Dictionary<int, (Vector3 p, float w)>();
                for (int i = 0; i < n; i++) {
                    var (j, w) = m.Skin(i);
                    float t = w.Sum();
                    if (t <= 0) {
                        w = new[] { 1f, 0, 0, 0 };
                        t = 1;
                    }
                    for (int k = 0; k < 4; k++) {
                        W[4 * i + k] = w[k] / t;
                        J[4 * i + k] = (ushort)(w[k] > 0 ? j[k] : 0);
                        if (w[k] > 0) {
                            var o = sum.GetValueOrDefault(j[k]);
                            sum[j[k]] = (o.p + m.Pos(i) * w[k], o.w + w[k]);
                        }
                    }
                }
                int nb = sum.Keys.Max() + 1;
                at["JOINTS_0"] = Acc(View(MemoryMarshal.AsBytes(J.AsSpan()).ToArray(), 34962), 5123, n, "VEC4");
                at["WEIGHTS_0"] = Floats(W, "VEC4");
                int root = nodes.Count;
                var kids = Enumerable.Range(root + 1, nb).ToArray();
                nodes.Add(new {
                    name = m.Id + "_bones", children = kids
                });
                var ibm = new float[nb * 16];
                for (int b = 0; b < nb; b++) {
                    var c = sum.TryGetValue(b, out var q) ? q.p / q.w : Vector3.Zero;
                    nodes.Add(new {
                        name = m.Id + "_bone_" + b.ToString("000"), translation = new[] { c.X, c.Y, c.Z }
                    });
                    int z = 16 * b;
                    ibm[z] = ibm[z + 5] = ibm[z + 10] = ibm[z + 15] = 1;
                    (ibm[z + 12], ibm[z + 13], ibm[z + 14]) = (-c.X, -c.Y, -c.Z);
                }
                top.Add(root);
                skins.Add(new {
                    name = m.Id, joints = kids, inverseBindMatrices = Floats(ibm, "MAT4"), skeleton = root
                });
                skin = skins.Count - 1;
            }
            int Acc(int v, int ct, int cn, string type) {
                acc.Add(new {
                    bufferView = v, componentType = ct, count = cn, type
                });
                return acc.Count - 1;
            }
            bool flip = m.Flip();
            int tex = -1;
            if (png != null) {
                imgs.Add(new {
                    bufferView = View(File.ReadAllBytes(png), 0), mimeType = "image/png", name = Path.GetFileNameWithoutExtension(png)
                });
                texs.Add(new {
                    source = imgs.Count - 1
                });
                tex = texs.Count - 1;
            }
            var prims = new List<object>();
            for (int k = 0; k < m.Ranges.Count; k++) {
                var r = m.Ranges[k];
                var ix = new List<uint>();
                for (int i = r.First; i + 2 < r.First + r.Count; i += 3) {
                    uint a = m.Index[i], b = m.Index[i + 1], c = m.Index[i + 2];
                    if (a == b || b == c || a == c || a >= n || b >= n || c >= n)
                        continue;
                    ix.Add(a);
                    ix.Add(flip ? c : b);
                    ix.Add(flip ? b : c);
                }
                if (ix.Count == 0)
                    continue;
                mats.Add(tex >= 0 ? new {
                    name = m.Id + "_part" + k, doubleSided = true, pbrMetallicRoughness = (object)new {
                        baseColorTexture = new {
                            index = tex
                        }, metallicFactor = 0.0, roughnessFactor = 0.8
                    }
                } : new {
                    name = m.Id + "_part" + k, doubleSided = true, pbrMetallicRoughness = (object)new {
                        metallicFactor = 0.0, roughnessFactor = 0.8
                    }
                });
                prims.Add(new {
                    attributes = at, indices = Acc(View(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(ix)).ToArray(), 34963), 5125, ix.Count, "SCALAR"),
                    material = mats.Count - 1
                });
            }
            if (prims.Count == 0)
                continue;
            meshes.Add(new {
                name = m.Id + (name == m.Id ? "" : " " + name), primitives = prims
            });
            nodes.Add(skin >= 0 ? new {
                name = m.Id + (name == m.Id ? "" : " " + name), mesh = meshes.Count - 1, skin
            } : new {
                name = m.Id + (name == m.Id ? "" : " " + name), mesh = meshes.Count - 1
            });
            top.Add(nodes.Count - 1);
        }
        if (meshes.Count == 0)
            throw new Exception("There was nothing to put in the file.");
        while (bin.Length % 4 != 0)
            bin.WriteByte(0);
        var g = new Dictionary<string,
            object> {
            ["asset"] = new { version = "2.0", generator = "Windseal" }, ["scene"] = 0, ["scenes"] = new[] { new { nodes = top } }, ["nodes"] = nodes,
            ["meshes"] = meshes, ["materials"] = mats, ["accessors"] = acc, ["bufferViews"] = views, ["buffers"] = new[] { new { byteLength = bin.Length } }
        };
        if (skins.Count > 0)
            g["skins"] = skins;
        if (imgs.Count > 0) {
            g["images"] = imgs;
            g["textures"] = texs;
        }
        var js = JsonSerializer.SerializeToUtf8Bytes(g);
        SafeFile.Make(file, to => WriteGlb(to, js, bin.ToArray()));
    }

    static void WriteGlb(Stream to, byte[] js, byte[] bin) {
        int pad = (4 - js.Length % 4) % 4;
        using var w2 = new BinaryWriter(to);
        w2.Write(0x46546C67);
        w2.Write(2);
        w2.Write((uint)(12 + 8 + js.Length + pad + 8 + bin.Length));
        w2.Write(js.Length + pad);
        w2.Write(0x4E4F534A);
        w2.Write(js);
        w2.Write(Encoding.ASCII.GetBytes(new string(' ', pad)));
        w2.Write((int)bin.Length);
        w2.Write(0x004E4942);
        w2.Write(bin);
    }

    // the game winds triangles the other way round from glTF; the normals say which way is out
    bool Flip() {
        var ne = El("NORMAL");
        if (ne == null)
            return true;
        double s = 0;
        for (int i = 0; i + 2 < Index.Length; i += 3) {
            uint a = Index[i], b = Index[i + 1], c = Index[i + 2];
            if (a >= Count || b >= Count || c >= Count || a == b || b == c || a == c)
                continue;
            var f = Vector3.Cross(Pos((int)b) - Pos((int)a), Pos((int)c) - Pos((int)a));
            s += Vector3.Dot(f, Dir(ne, (int)a));
        }
        return s < 0;
    }

    // ---------- in: a mesh from an edited .glb, written in the original's vertex format
    public class Edited {
        public string Id;
        public List<(int part, uint[] ix)> Parts = new();
        public List<Vector3> P = new(), Nn = new();

        public List<Vector2> U0 = new(),
            U1 = new();

        public List<(int[] j, float[] w)> S = new();
    }

    public static List<Edited> ReadGlb(string file) {
        try {
            return Parse(file);
        } catch (Exception e) when (e is not IOException
            && e.GetType() != typeof(Exception)) {
            throw new Exception("That .glb file is damaged or incomplete. Export it from Blender again.");
        }
    }

    static List<Edited> Parse(string file) {
        var b = File.ReadAllBytes(file);
        if (b.Length < 20 || BitConverter.ToUInt32(b) != 0x46546C67)
            throw new Exception("That isn't a .glb file. In Blender, use File > Export > glTF 2.0 and pick glTF Binary (.glb).");
        int jl = BitConverter.ToInt32(b, 12);
        using var d = JsonDocument.Parse(b.AsMemory(20, jl));
        var g = d.RootElement;
        int bo = 20 + jl + 8;
        JsonElement A(string k) => g.TryGetProperty(k, out var x) ? x : default;
        int I(JsonElement e, string k, int def = -1) => e.TryGetProperty(k, out var x) ? x.GetInt32() : def;
        if (g.TryGetProperty("extensionsRequired", out var xr) && xr.GetArrayLength() > 0)
            throw new Exception("The file uses " + xr[0].GetString() + ". Export again with compression turned off.");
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
                    throw new Exception("\"" + nm.Trim()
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
                            throw new Exception("The bone \"" + bn + "\" isn't one of the original bones. Paint weights only on bones named " + id + "_bone_…");
                        if (z.Groups[1].Value != id)
                            throw new Exception("Part of " + id + " is weighted to a bone of " + z.Groups[1].Value + ". Each mesh has to use its own bones.");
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
            throw new Exception("There's no mesh in that file.");
        return by.Values.ToList();
    }

    // returns the ini lines and writes the buffers; every original draw keeps its own range, so the game's draw calls stay as they are
    public (string over, string res, List<string> notes) Build(Edited e, string dir, string id) {
        int n = e.P.Count;
        var notes = new List<string>();
        if (n > 1_000_000)
            throw new Exception(Id + " has " + n.ToString("N0") + " points, which is far too many for the game.");
        var OP = new Vector3[Count];
        for (int i = 0; i < Count; i++)
            OP[i] = Pos(i);
        bool hasUv = El("TEXCOORD") != null;
        var OU = hasUv ? Enumerable.Range(0, Count).Select(i => Uv(i, 0)).ToArray() : null;
        var tree = new Tree(OP, OU);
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
            for (int i = 0; i < n; i++)
                if (far[i] < 1e-4f) {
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
                    throw new Exception(Id + " uses bone " + j.Max() + ", but the game only has bones 0 to " + maxBone + " for it.");
                var q = w.Select(x => (int)MathF.Round(x * 255)).ToArray();
                q[0] += 255 - q.Sum();
                Put(El("BLENDINDICES"), new(j[0], j.Length > 1 ? j[1] : j[0], j.Length > 2 ? j[2] : j[0], j.Length > 3 ? j[3] : j[0]));
                Put(El("BLENDWEIGHT"), new(q[0] / 255f, q.Length > 1 ? q[1] / 255f : 0, q.Length > 2 ? q[2] / 255f : 0, q.Length > 3 ? q[3] / 255f : 0));
            }
        }
        if (guessed > 0)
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
            throw new Exception(Id + " has far more triangles than the original, so the game would have to draw it " + chunks + " times. Simplify it first.");
        var ov = new StringBuilder("handling = skip\n");
        var rs = new StringBuilder();
        for (int s = 0; s < Slots.Count; s++) {
            var f = Id + "_vb" + Slots[s].Slot + ".buf";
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
            var f = Id + "_" + c + ".ib";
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

public static class Fmt {
    public static int Size(int f) =>
        f switch {
            2 or 3 or 4 => 16,
            6 or 7 or 8 => 12,
            10 or 11 or 12 or 13 or 14 or 16 or 17 => 8,
            24 or 25 or 28 or 30 or 31 or 32 or 34 or 35 or 36 or 37 or 41 or 42 or 87 => 4,
            49 or 50 or 51 or 54 or 56 or 57 => 2,
            61 or 62 => 1,
            _ => throw new Exception("Vertex format " + f + " isn't supported yet.")
        };

    public static int Parts(int f) =>
        f switch {
            6 or 7 or 8 => 3,
            16 or 17 or 34 or 35 or 36 or 37 or 49 or 50 or 51 => 2,
            41 or 42 or 54 or 56 or 57 or 61 or 62 => 1,
            _ => 4
        };

    static float H(byte[] b, int o) => (float)BitConverter.ToHalf(b, o);
    static float S(int v, float m) => Math.Max(-1, v / m);

    public static Vector4 Read(byte[] b, int o, int f) {
        float F(int i) => BitConverter.ToSingle(b, o + 4 * i);
        ushort U(int i) => BitConverter.ToUInt16(b, o + 2 * i);
        short I(int i) => BitConverter.ToInt16(b, o + 2 * i);
        uint q = Size(f) >= 4 ? BitConverter.ToUInt32(b, o) : 0;
        return f switch {
            2 => new(F(0), F(1), F(2), F(3)),
            6 => new(F(0), F(1), F(2), 1),
            16 => new(F(0), F(1), 0, 0),
            41 => new(F(0), 0, 0, 0),
            10 => new(H(b, o), H(b, o + 2), H(b, o + 4), H(b, o + 6)),
            11 => new(U(0) / 65535f, U(1) / 65535f, U(2) / 65535f, U(3) / 65535f),
            12 => new(U(0), U(1), U(2), U(3)),
            13 => new(S(I(0), 32767), S(I(1), 32767), S(I(2), 32767), S(I(3), 32767)),
            24 => new((q & 1023) / 1023f, (q >> 10 & 1023) / 1023f, (q >> 20 & 1023) / 1023f, (q >> 30) / 3f),
            28 => new(b[o] / 255f, b[o + 1] / 255f, b[o + 2] / 255f, b[o + 3] / 255f),
            30 => new(b[o], b[o + 1], b[o + 2], b[o + 3]),
            31 => new(S((sbyte)b[o], 127), S((sbyte)b[o + 1], 127), S((sbyte)b[o + 2], 127), S((sbyte)b[o + 3], 127)),
            87 => new(b[o + 2] / 255f, b[o + 1] / 255f, b[o] / 255f, b[o + 3] / 255f),
            34 => new(H(b, o), H(b, o + 2), 0, 0),
            35 => new(U(0) / 65535f, U(1) / 65535f, 0, 0),
            37 => new(S(I(0), 32767), S(I(1), 32767), 0, 0),
            _ => throw new Exception("Vertex format " + f + " isn't supported yet.")
        };
    }

    public static void Write(byte[] b, int o, int f, Vector4 v) {
        void F(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 4 * i), x);
        void U(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 2 * i), (ushort)Math.Clamp(MathF.Round(x), 0, 65535));
        void I(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 2 * i), (short)Math.Clamp(MathF.Round(x * 32767), -32767, 32767));
        void Hf(int i, float x) => BitConverter.TryWriteBytes(b.AsSpan(o + 2 * i), (Half)x);
        byte B(float x) => (byte)Math.Clamp(MathF.Round(x), 0, 255);
        var c = new[] { v.X, v.Y, v.Z, v.W };
        switch (f) {
            case 2:
                for (int i = 0; i < 4; i++)
                    F(i, c[i]);
                break;
            case 6:
                for (int i = 0; i < 3; i++)
                    F(i, c[i]);
                break;
            case 16:
                F(0, v.X);
                F(1, v.Y);
                break;
            case 41:
                F(0, v.X);
                break;
            case 10:
                for (int i = 0; i < 4; i++)
                    Hf(i, c[i]);
                break;
            case 11:
                for (int i = 0; i < 4; i++)
                    U(i, c[i] * 65535);
                break;
            case 12:
                for (int i = 0; i < 4; i++)
                    U(i, c[i]);
                break;
            case 13:
                for (int i = 0; i < 4; i++)
                    I(i, c[i]);
                break;
            case 24: {
                    uint q(float x, int m) => (uint)Math.Clamp(MathF.Round(x * m), 0, m);
                    BitConverter.TryWriteBytes(b.AsSpan(o), q(v.X, 1023) | q(v.Y, 1023) << 10 | q(v.Z, 1023) << 20 | q(v.W, 3) << 30);
                    break;
                }
            case 28:
                for (int i = 0; i < 4; i++)
                    b[o + i] = B(c[i] * 255);
                break;
            case 30:
                for (int i = 0; i < 4; i++)
                    b[o + i] = B(c[i]);
                break;
            case 31:
                for (int i = 0; i < 4; i++)
                    b[o + i] = (byte)(sbyte)Math.Clamp(MathF.Round(c[i] * 127), -127, 127);
                break;
            case 87:
                b[o] = B(v.Z * 255);
                b[o + 1] = B(v.Y * 255);
                b[o + 2] = B(v.X * 255);
                b[o + 3] = B(v.W * 255);
                break;
            case 34:
                Hf(0, v.X);
                Hf(1, v.Y);
                break;
            case 35:
                U(0, v.X * 65535);
                U(1, v.Y * 65535);
                break;
            case 37:
                I(0, v.X);
                I(1, v.Y);
                break;
            default:
                throw new Exception("Vertex format " + f + " isn't supported yet.");
        }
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
            throw new Exception("The original mesh has no usable points.");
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
