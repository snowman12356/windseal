using System.Numerics;
using System.Text.Json;
namespace WwmTool;

// The game has other, simpler meshes for a thing seen from afar. What was changed on the thing itself is carried over to those here,
// never the other way round: a change made to a far one by hand is for that one only
public static class Lods {
    // the first of a group is the thing itself, the others are what it looks like from afar
    public static HashSet<uint> Far(string set) {
        var l = Sets.Same(set);
        return l.SelectMany(g => g.Skip(1)).Except(l.Where(g => g.Count > 0).Select(g => g[0])).ToHashSet();
    }

    // not read from the game yet: only a colour picture can go there
    public static HashSet<uint> Waiting(string set) => Far(set).Where(m => !File.Exists(Shapes.Raw(set, m.ToString("x8")))).ToHashSet();

    // the two have to stand in the same place and be about as big
    public static bool Fits(GameMesh far, GameMesh near) {
        var p = Enumerable.Range(0, near.Count).Select(near.Pos).ToArray();
        var tree = new Tree(p, null);
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var x in p.Where(x => float.IsFinite(x.LengthSquared()))) {
            lo = Vector3.Min(lo, x);
            hi = Vector3.Max(hi, x);
        }
        int step = Math.Max(1, far.Count / 500);
        var d = new List<float>();
        for (int i = 0; i < far.Count; i += step) {
            tree.Near(far.Pos(i), default, out var x);
            d.Add(x);
        }
        d.Sort();
        return d[d.Count * 9 / 10] <= .06f * (hi - lo).Length();
    }

    // the same thing at another distance, and not just something near it with the same picture: each has to cover the other
    public static bool Same(GameMesh a, GameMesh b) => Fits(a, b) && Fits(b, a);

    // edited shapes, for the far-away meshes that have none of their own. Bones can be numbered differently there, so each point takes
    // those of the nearest point of the far-away mesh
    public static List<(GameMesh m, GameMesh.Edited e)> Follow(string set, IEnumerable<(GameMesh m, GameMesh.Edited e)> changed, List<string> notes = null) {
        var r = new List<(GameMesh, GameMesh.Edited)>();
        var by = changed.ToDictionary(x => Convert.ToUInt32(x.m.Id, 16));
        if (by.Count == 0)
            return r;
        foreach (var g in Sets.Same(set))
            if (g.Count > 0 && by.TryGetValue(g[0], out var thing))
                foreach (var m in g.Where(m => !by.ContainsKey(m))) {
                    var f = Shapes.Raw(set, m.ToString("x8"));
                    if (!File.Exists(f)) {
                        notes?.Add(m.ToString("x8") + " wasn't read from afar yet, so it keeps the game's look.");
                        continue;
                    }
                    var far = GameMesh.Load(f, m.ToString("x8"));
                    var (near, e) = thing;
                    if (!Fits(far, near)) {
                        notes?.Add(far.Id + " has another shape than " + near.Id + ", so it keeps the game's look.");
                        continue;
                    }
                    r.Add((far, new() { Id = far.Id, Parts = e.Parts, P = e.P, Nn = e.Nn, U0 = e.U0, U1 = e.U1, S = e.P.Select(_ => ((int[])null, (float[])null)).ToList() }));
                }
        return r;
    }

    // which pieces of the far-away one are where the hidden pieces were
    public static HashSet<int> Hidden(Hiding.Thing near, HashSet<int> gone, Hiding.Thing far) {
        bool uv = near.M.El("TEXCOORD") != null && far.M.El("TEXCOORD") != null;
        var tree = new Tree(Enumerable.Range(0, near.M.Count).Select(near.M.Pos).ToArray(), uv ? Enumerable.Range(0, near.M.Count).Select(i => near.M.Uv(i, 0)).ToArray() : null);
        var of = new int[near.M.Count];
        Array.Fill(of, -1);
        for (int i = 0; i + 2 < near.Of.Length; i++)
            if (near.Of[i] >= 0)
                for (int k = 0; k < 3; k++)
                    of[near.M.Index[i + k]] = near.Of[i];
        var all = new int[far.Pieces];
        var hit = new int[far.Pieces];
        for (int i = 0; i + 2 < far.Of.Length; i++) {
            if (far.Of[i] < 0)
                continue;
            for (int k = 0; k < 3; k++) {
                int v = (int)far.M.Index[i + k];
                all[far.Of[i]]++;
                if (gone.Contains(of[tree.Near(far.M.Pos(v), uv ? far.M.Uv(v, 0) : default, out _)]))
                    hit[far.Of[i]]++;
            }
        }
        return Enumerable.Range(0, far.Pieces).Where(p => hit[p] * 2 > all[p]).ToHashSet();
    }

    // was the game's own picture in this slot the same on both? The size may differ
    public static bool Alike(string set, uint a, uint b, int slot) {
        var x = Look(set, a, slot);
        var y = Look(set, b, slot);
        if (x.look == null || y.look == null || x.look.Length != y.look.Length || x.srgb != y.srgb)
            return false;
        return x.look.Zip(y.look).Average(z => Math.Abs(z.First - z.Second)) <= 4;
    }

    static (byte[] look, bool srgb) Look(string set, uint m, int slot) {
        var f = Sets.Find(set, m.ToString("x8") + "_t" + slot.ToString("00") + ".json");
        try {
            if (!File.Exists(f))
                return default;
            var n = PictureNote.Of(f);
            return n.Look is { } look ? (look, n.Srgb) : default;
        } catch (Exception e) when (e is JsonException or IOException or FormatException or InvalidOperationException or KeyNotFoundException) {
            Log.Once("Couldn't read " + f, e);
            return default;
        }
    }
}
