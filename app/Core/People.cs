using System.Numerics;
using System.Text;
namespace WwmTool;

// Everything one character has on. The game draws each piece by itself, but all the pieces of one person stand in the same spot
public static class People {
    public record Worn(uint Ib, int Indices, uint Frame, Matrix4x4 At) {
        public Vector3 Where => At.Translation;
    }

    public class Person {
        public List<Worn> Wears = new();
        public long Size => Wears.Sum(x => (long)x.Indices);
    }

    public static List<Worn> Read(string file) {
        using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(file)));
        var l = new List<Worn>();
        if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "WWMWHO1\0")
            return l;
        int n = r.ReadInt32();
        if (n < 0 || r.BaseStream.Length < 12 + 64L * n)
            return l;
        for (int i = 0; i < n; i++) {
            uint ib = r.ReadUInt32();
            int count = r.ReadInt32();
            uint frame = r.ReadUInt32();
            r.ReadUInt32();
            var m = new float[12];
            for (int k = 0; k < 12; k++)
                m[k] = r.ReadSingle();
            var at = new Matrix4x4(m[0], m[4], m[8], 0, m[1], m[5], m[9], 0, m[2], m[6], m[10], 0, m[3], m[7], m[11], 1);
            if (m.All(float.IsFinite) && Math.Abs(at.GetDeterminant()) > 1e-9f)
                l.Add(new(ib, count, frame, at));
        }
        return l;
    }

    // who's there, the most detailed first: that's nearly always the one closest to the camera
    public static List<Person> Sort(List<Worn> all) {
        if (all.Count == 0)
            return new();
        var l = all.GroupBy(x => x.Frame).OrderByDescending(g => g.Count()).First().GroupBy(x => (x.Ib, x.At)).Select(g => g.First()).ToList();
        var left = l.OrderByDescending(x => x.Indices).ToList();
        var r = new List<Person>();
        while (left.Count > 0) {
            var p = new Person();
            p.Wears.Add(left[0]);
            left.RemoveAt(0);
            for (int i = 0; i < p.Wears.Count; i++) {
                var near = left.Where(x => Near(x.Where, p.Wears[i].Where)).ToList();
                left.RemoveAll(near.Contains);
                p.Wears.AddRange(near.Where(x => p.Wears.All(y => y.Ib != x.Ib)));
            }
            r.Add(p);
        }
        return r.OrderByDescending(p => p.Size).ToList();
    }

    // hair or a face may hang higher up, but not next to it
    static bool Near(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length() < .4f && Math.Abs(a.Y - b.Y) < 2.5f;
}
