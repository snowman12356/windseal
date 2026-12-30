using System.Numerics;
using System.Text;
namespace WwmTool;

// Everything one character has on. The game draws each piece by itself, but all the pieces of one person stand in the same spot
public static class People {
    public record Worn(uint Ib, int Indices, uint Frame, Matrix4x4 At, bool Still = false) {   // Still: has no bones, so nobody wears it
        public Vector3 Where => At.Translation;
    }

    public class Person {
        public List<Worn> Wears = new();
        public long Size => Wears.Sum(x => (long)x.Indices);
        // where the body stands: most of what someone wears is there
        public Matrix4x4 Spot => Wears.GroupBy(x => x.At).MaxBy(g => g.Count()).Key;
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
            bool still = r.ReadUInt32() == 1;
            var m = new float[12];
            for (int k = 0; k < 12; k++)
                m[k] = r.ReadSingle();
            var at = new Matrix4x4(m[0], m[4], m[8], 0, m[1], m[5], m[9], 0, m[2], m[6], m[10], 0, m[3], m[7], m[11], 1);
            if (m.All(float.IsFinite) && Math.Abs(at.GetDeterminant()) > 1e-9f)
                l.Add(new(ib, count, frame, at, still));
        }
        return l;
    }

    // who's there, the most detailed first: that's nearly always the one closest to the camera.
    // The clothes of one person share one exact spot, moment after moment. Trees, flags and water stand alone, and what the game draws
    // in some other way gives numbers that are no spot at all, or only now and then
    public static List<Person> Sort(List<Worn> all) {
        var r = new List<Person>();
        all = all.Where(x => !x.Still).ToList();
        var ok = all.Where(x => Stands(x.At)).ToList();
        int half = (all.Select(x => x.Frame).Distinct().Count() + 1) / 2;
        var spots = ok.GroupBy(x => (x.Frame, x.At)).Select(g => (g.Key.Frame, g.Key.At, l: g.DistinctBy(x => x.Ib).OrderBy(x => x.Ib).ToList()))
            .Where(g => g.l.Count > 1).ToList();
        var seen = new HashSet<(uint, uint, uint)>();
        var often = new Dictionary<(uint, uint), int>();
        foreach (var g in spots)
            for (int i = 0; i < g.l.Count; i++)
                for (int k = i + 1; k < g.l.Count; k++)
                    if (seen.Add((g.Frame, g.l[i].Ib, g.l[k].Ib)))
                        often[(g.l[i].Ib, g.l[k].Ib)] = often.GetValueOrDefault((g.l[i].Ib, g.l[k].Ib)) + 1;
        bool Pair(uint a, uint b) => a != b && often.GetValueOrDefault(a < b ? (a, b) : (b, a)) >= half;
        var bodies = spots.Select(g => (g.Frame, l: g.l.Where(x => g.l.Any(y => Pair(x.Ib, y.Ib))).ToList())).Where(g => g.l.Count > 0)
            .GroupBy(g => g.Frame).MaxBy(g => g.Sum(x => x.l.Count))?.ToList();
        if (bodies == null)
            return r;
        // the same clothes also drawn at the very middle of the world: that's the game's own business, not a second person
        bodies.RemoveAll(b => b.l[0].Where == default && bodies.Any(o => o.l[0].Where != default && o.l.Any(x => b.l.Any(y => y.Ib == x.Ib))));
        var left = bodies.SelectMany(b => b.l).OrderByDescending(x => x.Indices).ToList();
        var dressed = left.Select(x => x.Ib).ToHashSet();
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
        // what someone wears on the head, holds or carries turns with their head, hand or back: it's no person by itself
        foreach (var o in r.Where(p => p.Wears.Count <= 3).ToList()) {
            var by = r.Where(p => p.Wears.Count > o.Wears.Count && o.Wears[0].Where.Y - p.Wears[0].Where.Y > .4f && Reach(p, o.Wears[0]))
                .MinBy(p => Beside(p.Wears[0].Where, o.Wears[0].Where));
            if (by == null)
                continue;
            by.Wears.AddRange(o.Wears.Where(x => by.Wears.All(y => y.Ib != x.Ib)));
            r.Remove(o);
        }
        uint now = bodies[0].Frame;
        var stays = ok.GroupBy(x => x.Ib).Where(g => !dressed.Contains(g.Key) && g.Select(x => x.Frame).Distinct().Count() >= half).Select(g => g.Key).ToHashSet();
        foreach (var x in ok.Where(x => x.Frame == now && stays.Contains(x.Ib))) {
            var by = r.Where(p => Reach(p, x)).MinBy(p => Beside(p.Wears[0].Where, x.Where));
            if (by != null && by.Wears.All(y => y.Ib != x.Ib))
                by.Wears.Add(x);
        }
        return r.OrderByDescending(p => p.Size).ToList();
    }

    // two looks at the same people, a moment apart: what only the second one saw is added, standing where it would have stood in the first
    public static List<Person> Both(List<Person> first, List<Person> second) {
        if (first.Count == 0)
            return second;
        var all = first.SelectMany(p => p.Wears).Select(x => x.Ib).ToHashSet();
        var left = second.ToList();
        foreach (var p in first) {
            int Shared(Person q) => q.Wears.Count(x => p.Wears.Any(y => y.Ib == x.Ib));
            var same = left.Where(q => Shared(q) * 2 >= Math.Min(p.Wears.Count, q.Wears.Count) && Shared(q) > 1).OrderByDescending(Shared)
                .ThenBy(q => Vector3.Distance(q.Wears[0].Where, p.Wears[0].Where)).FirstOrDefault();
            if (same == null)
                continue;
            left.Remove(same);
            Matrix4x4 then = same.Spot, now = p.Spot;
            Matrix4x4.Invert(then, out var home);
            p.Wears.AddRange(same.Wears.Where(x => !all.Contains(x.Ib)).ToList().Select(x => x with { At = x.At == then ? now : x.At * home * now }));
        }
        return first;
    }

    static bool Reach(Person p, Worn x) => Beside(p.Wears[0].Where, x.Where) < 1.3f && Math.Abs(p.Wears[0].Where.Y - x.Where.Y) < 2.5f;

    // a place in the world: turned and perhaps bigger or smaller, but not squashed or skewed
    static bool Stands(Matrix4x4 m) {
        Vector3 x = new(m.M11, m.M12, m.M13), y = new(m.M21, m.M22, m.M23), z = new(m.M31, m.M32, m.M33);
        float a = x.Length(), b = y.Length(), c = z.Length(), least = Math.Min(a, Math.Min(b, c)), most = Math.Max(a, Math.Max(b, c));
        return least > .2f && most < 5 && most < least * 1.1f && Math.Abs(Vector3.Dot(x, y)) < .05f * a * b && Math.Abs(Vector3.Dot(x, z)) < .05f * a * c
            && Math.Abs(Vector3.Dot(y, z)) < .05f * b * c;
    }

    // Tall and not deep, standing with the arms out: a person. A goose or a horse is longer than it's tall. big: how much bigger the
    // game shows it than it was made
    public static bool Human(Vector3 size, float big) => size.Y * big > .9f && size.Z < size.Y * .75f;

    // who has the most of these on, or null
    public static Person Wearing(List<Person> all, ICollection<uint> l) => all.Where(p => p.Wears.Any(x => l.Contains(x.Ib))).MaxBy(p => p.Wears.Count(x => l.Contains(x.Ib)));

    // everyone else, the nearest first. You are the one who wears what Get my character found; before that, the most detailed one.
    // You come last: if that guess is wrong, the one you wanted is still in the list
    public static List<Person> Others(List<Person> all, HashSet<uint> mine) {
        if (all.Count < 2)
            return all;
        if (You(all, mine) is not { } me)
            return all;
        return all.Where(p => p != me).OrderBy(p => Vector3.Distance(p.Wears[0].Where, me.Wears[0].Where)).Append(me).ToList();
    }

    // Where to show each piece. The body is shown standing still, but a hat follows the head as it moves in the game. If it was made
    // at head height, it already sits right once it stands where the body does; what's held was made around its own middle and stays
    // where the hand is. mid: the middle of the piece as it was made
    public static List<Matrix4x4> Places(Matrix4x4 body, List<(Matrix4x4 at, Vector3 mid)> l) {
        Matrix4x4.Invert(body, out var home);
        return l.Select(x => {
            if (x.at == body)
                return Matrix4x4.Identity;
            var to = x.at * home;
            float off = Vector3.Distance(Vector3.Transform(x.mid, to), x.mid);   // how far the pose has carried it
            bool worn = x.mid.Y > 1.2f && Beside(x.mid, default) < .4f && off < .9f || x.mid.Y > .5f && off < .35f;
            return worn ? Matrix4x4.Identity : to;
        }).ToList();
    }

    static Person You(List<Person> all, HashSet<uint> mine) {
        if (all.Count == 0)
            return null;
        if (mine.Count == 0)
            return all[0];
        var me = all.MaxBy(p => p.Wears.Count(x => mine.Contains(x.Ib)));
        return me.Wears.Count(x => mine.Contains(x.Ib)) * 2 < mine.Count ? null : me;
    }

    // how far everything is from you, in metres, and what you have on yourself. Only for what really stands somewhere
    public static (Dictionary<uint, float> far, HashSet<uint> yours) Around(List<Worn> all, HashSet<uint> mine) {
        var far = new Dictionary<uint, float>();
        if (You(Sort(all), mine) is not { } you)
            return (far, new());
        var at = you.Spot.Translation;
        foreach (var x in all)
            if (Stands(x.At) && x.Where != default && Vector3.Distance(x.Where, at) is var d && d < 400 && (!far.TryGetValue(x.Ib, out var was) || d < was))
                far[x.Ib] = d;
        return (far, you.Wears.Select(x => x.Ib).ToHashSet());
    }

    static float Beside(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    // hair or a face may hang higher up, but not next to it
    static bool Near(Vector3 a, Vector3 b) => Beside(a, b) < .4f && Math.Abs(a.Y - b.Y) < 2.5f;
}
