using System.Numerics;
using System.Text;
namespace WwmTool;

// a mesh exactly as the game had it: vertex format, raw vertex data, indices, and the index ranges it's drawn in
public partial class GameMesh {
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

    public int Count, Base;

    /* already added to Index */
    public List<Rg> AllRanges = new();

    public static GameMesh Load(string f, string id) {
        using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(f)));
        if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "WWMMESH1")
            throw new UserError("That isn't a mesh this tool saved.");
        int ne = r.ReadInt32(), ns = r.ReadInt32(), ib = r.ReadInt32(), isz = r.ReadInt32(), nr = r.ReadInt32(), hb = r.ReadInt32();
        var m = new GameMesh { Id = id, Moving = r.ReadInt32() != 0 };
        r.ReadInt32();
        if (ne is < 1 or > 16 || ns is < 1 or > 4 || nr is < 0 or > 32 || isz is not (2 or 4) || ib < 0)
            throw new UserError("The saved mesh is damaged.");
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
            if (m.Slots[i].Stride < 1 || sz[i] < 0)
                throw new UserError("The saved mesh is damaged.");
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
                throw new UserError("The saved mesh is cut short.");
        }
        var x = r.ReadBytes(ib);
        if (x.Length != ib)
            throw new UserError("The saved mesh is cut short.");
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
        var rg = m.Ranges.Where(q => q.Count > 0 && q.First >= 0 && (long)q.First + q.Count <= m.Index.Length).OrderByDescending(q => q.Count).ToList();
        m.AllRanges = rg;
        var keep = new List<Rg>();
        foreach (var q in rg)
            if (!keep.Any(k => q.First < k.First + k.Count && k.First < q.First + q.Count))
                keep.Add(q);
        if (keep.Count == 0)
            keep.Add(new Rg { Count = m.Index.Length / 3 * 3 });
        m.Ranges = keep.OrderBy(q => q.First).ToList();
        if (m.El("POSITION") == null)
            throw new UserError("This mesh's vertex format isn't one the tool can read.");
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
}
