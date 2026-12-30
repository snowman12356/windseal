using System.Numerics;
namespace WwmTool;

// Reading things from the running game: who's there and what they have on, shapes, and the pictures for a mod. No window in here: the page
// asks, shows and decides, and this says what the game gave
public sealed class Grab {
    readonly Hunter hunter;
    readonly SemaphoreSlim one;      // the game does one of these at a time
    readonly Func<bool> on;          // false once finding was switched off

    public Grab(Hunter hunter, SemaphoreSlim one, Func<bool> on) => (this.hunter, this.one, this.on) = (hunter, one, on);

    static string Id(uint ib) => ib.ToString("x8");

    // how many files the loader wrote into this folder; below 0 when finding was switched off or the game stopped answering
    public async Task<int> Ask(uint what, string dir) {
        await one.WaitAsync();
        try {
            return on() ? await hunter.Export(what, dir) : -1;
        } finally { one.Release(); }
    }

    // several meshes at once, each with one small picture
    async Task<int> Together(IEnumerable<uint> l, string dir) {
        hunter.Together(l.ToHashSet());
        try {
            return await Ask(Hunter.Many, dir);
        } finally { hunter.Together(new()); }
    }

    Task reading = Task.CompletedTask;   // the last ShapesOf

    // once the game writes nothing more, and nobody is reading what it wrote: only then can a folder be deleted
    public async Task Quiet() {
        await Task.WhenAny(reading);   // however it ended
        await one.WaitAsync();
        one.Release();
    }

    // one mesh the loader saved, with its small picture; null when it isn't there
    static (GameMesh m, string png)? Piece(string dir, uint ib) {
        string f = Path.Combine(dir, Id(ib)), png = f + ".png";
        if (!File.Exists(f + ".wwmmesh"))
            return null;
        var m = GameMesh.Load(f + ".wwmmesh", Id(ib));
        if (!File.Exists(png) && File.Exists(f + ".wwmtex"))
            using (var b = TextureFile.Small(f + ".wwmtex"))
                b?.Save(png);
        return (m, File.Exists(png) ? png : null);
    }

    // the shapes of these. What isn't drawn right now is left out
    public Task<Dictionary<uint, (Hiding.Thing, string)>> ShapesOf(List<uint> l, string dir) {
        var t = Shapes_(l, dir);
        reading = t;
        return t;
    }

    async Task<Dictionary<uint, (Hiding.Thing, string)>> Shapes_(List<uint> l, string dir) {
        var r = new Dictionary<uint, (Hiding.Thing, string)>();
        if (await Together(l, dir) < 0)
            return r;
        await Task.Run(() => {
            foreach (var i in l)
                try {
                    if (Piece(dir, i) is { } p)
                        r[i] = (Hiding.Split(p.m), p.png);
                } catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("Left out a shape that can't be read, " + Id(i), e); }
        });
        return r;
    }

    // how far everything is, and what you have on yourself. mine: what your own character had on earlier
    public async Task<(Dictionary<uint, float> far, HashSet<uint> yours)> Around(string dir, HashSet<uint> mine) {
        try {
            if (await Ask(Hunter.Who, dir) < 0)
                return (new(), new());
            var r = await Task.Run(() => People.Around(People.Read(Path.Combine(dir, "who.bin")), mine));
            Log.Write("what's around: " + r.far.Count + " meshes have a place, the nearest at " + (r.far.Count == 0 ? "?" : r.far.Values.Min().ToString("0.0")) + " m");
            return r;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            Log.Error("Couldn't read what's around", e);
            return (new(), new());
        }
    }

    // everyone the game draws now, the most detailed first. twice: looks a second time, for pieces the first look missed
    public async Task<List<People.Person>> Who(string dir, bool twice = false) {
        async Task<List<People.Person>> Once() {
            if (await Ask(Hunter.Who, dir) < 0)
                throw new UserError("The game stopped answering.");
            return await Task.Run(() => People.Sort(People.Read(Path.Combine(dir, "who.bin"))));
        }
        var l = await Once();
        if (twice && on()) {
            int had = l.Sum(p => p.Wears.Count);
            l = People.Both(l, await Once());
            if (l.Sum(p => p.Wears.Count) is var now && now != had)
                Log.Write("the second look found " + (now - had) + " more pieces");
        }
        return l;
    }

    // what someone wears, ready to be shown: each piece, and where it goes
    public sealed class Look {
        public readonly List<(Hiding.Thing, string)> Things = new();
        public List<Matrix4x4> Places = new();
        public bool Human = true;
    }

    public async Task Clothes(IEnumerable<People.Worn> l, string dir) {
        var left = l.Select(x => x.Ib).Distinct().ToList();
        for (int i = 0; i < 3 && left.Count > 0; i++) {   // what wasn't drawn in that moment is asked for again
            if (await Together(left, dir) < 0)
                throw new UserError("The game stopped answering.");
            left.RemoveAll(x => File.Exists(Path.Combine(dir, Id(x) + ".wwmmesh")));
        }
        if (left.Count > 0)
            Log.Write("no shape after 3 tries: " + string.Join(" ", left.Select(Id)));
    }

    // from the files Clothes brought. A piece that can't be read is left out
    public static Look Dress(People.Person p, List<People.Worn> l, string dir) {
        var r = new Look();
        var at = new List<(Matrix4x4 at, Vector3 mid)>();
        var boxes = new List<(Vector3 lo, Vector3 hi)>();
        foreach (var w in l)
            try {
                if (Piece(dir, w.Ib) is not { } got)
                    continue;
                var box = Box(got.m);
                r.Things.Add((Hiding.Split(got.m), got.png));
                at.Add((w.At, (box.lo + box.hi) / 2));
                boxes.Add(box);
            } catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("Left out a piece that can't be read, " + Id(w.Ib), e); }
        r.Places = People.Places(p.Spot, at);
        // by the body alone: a long spear says nothing
        var body = Enumerable.Range(0, r.Places.Count).Where(i => r.Places[i].IsIdentity).ToList();
        if (body.Count > 0) {
            var size = body.Select(i => boxes[i].hi).Aggregate(Vector3.Max) - body.Select(i => boxes[i].lo).Aggregate(Vector3.Min);
            r.Human = People.Human(size, new Vector3(at[body[0]].at.M21, at[body[0]].at.M22, at[body[0]].at.M23).Length());
        }
        return r;
    }

    static (Vector3 lo, Vector3 hi) Box(GameMesh m) {
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var i in m.Index.Distinct())
            if (i < m.Count && m.Pos((int)i) is var p && float.IsFinite(p.LengthSquared())) {
                lo = Vector3.Min(lo, p);
                hi = Vector3.Max(hi, p);
            }
        return lo.X <= hi.X ? (lo, hi) : default;
    }

    // the pictures and shapes of these into a set. Returns the ones that gave nothing, or null when finding was switched off halfway.
    // work: runs a job on files, tell: gets the number of the one that's being read
    public async Task<List<uint>> ToSet(List<uint> l, string set, Func<Action, Task> work, Action<int> tell) {
        var miss = new List<uint>();
        var tmp = Path.Combine(set, ".part");
        async Task<bool> Read(uint m) {   // false: finding was switched off
            int n = await Ask(m, tmp);
            if (!on())
                return false;
            if (n < 0)
                throw new UserError("The game stopped answering.");
            var id = Id(m);
            bool nothing = n == 0 && !File.Exists(Path.Combine(tmp, "mesh.wwmmesh"));
            miss.Remove(m);
            if (nothing)
                miss.Add(m);
            await work(() => {
                if (!nothing)
                    TextureFile.Convert(tmp, id, set);
                Shapes.Keep(set, tmp, id);
                if (Directory.Exists(tmp))
                    Directory.Delete(tmp, true);
            });
            return true;
        }
        for (int k = 0; k < l.Count; k++) {
            tell(k);
            if (!await Read(l[k]))
                return null;
        }
        // the ones that were out of view just then: as soon as it's back, twice at most, and nobody waits long for that
        var again = miss.ToList();
        var second = new HashSet<uint>();
        for (var time = System.Diagnostics.Stopwatch.StartNew(); again.Count > 0 && on();) {
            var here = hunter.Meshes(true).Select(m => m.Ib).ToHashSet();
            int i = again.FindIndex(here.Contains);
            if (i < 0) {
                if (time.ElapsedMilliseconds > 4000)
                    break;
                await Task.Delay(100);
                continue;
            }
            tell(l.Count - again.Count);
            var m = again[i];
            again.RemoveAt(i);
            if (!await Read(m))
                return null;
            if (miss.Contains(m) && second.Add(m))   // it may have left again just then
                again.Add(m);
            time.Restart();
        }
        return on() ? miss : null;
    }

    public static bool Empty(string set) => Directory.Exists(set) && !Directory.EnumerateFiles(set).Any() && !Directory.Exists(Path.Combine(set, "shape"));

    // A thing that's off screen can't be read, but goes along with the one that has the same picture: groups with the one that was read first.
    // twins: picked because they look the same, along: not picked, but they look the same too
    public static List<List<uint>> Groups(string set, List<uint> l, List<uint> miss, ICollection<uint> twins, List<uint> along, Func<uint, uint, bool> same) {
        var groups = new List<List<uint>>();
        foreach (var i in l.Where(i => !miss.Contains(i) && !twins.Contains(i) && File.Exists(Path.Combine(set, Id(i) + "_t00.png"))))
            if (!groups.Any(g => g.Contains(i)) && l.Where(q => q != i && (twins.Contains(q) || miss.Contains(q))).Concat(along).Where(q => same(i, q)).Distinct().ToList() is { Count: > 0 } go)
                groups.Add(go.Prepend(i).ToList());
        return groups;
    }

    // what's new since the outfit was taken off, and there most of the time
    public static List<uint> OutfitOf(HashSet<uint> off, List<HashSet<uint>> on) =>
        on.SelectMany(x => x).GroupBy(x => x).Where(g => !off.Contains(g.Key) && g.Count() * 4 >= on.Count * 3).Select(g => g.Key).ToList();
}
