using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
namespace WwmTool;

// Hiding a whole thing, or some pieces of it. The pieces go by blanking their triangles in a copy of the index buffer: every draw
// keeps its own range, so this also works where the loader can't tell a mesh's parts apart
public static class Hiding {
    // Of: which piece the triangle that starts at this index belongs to, -1 for none. Part: which part of the mesh a piece is in
    public class Thing {
        public GameMesh M;
        public int[] Of;
        public List<int> Part = new();
        public int Pieces => Part.Count;
    }

    // a part is a stretch the game draws by itself; a piece is what hangs together inside a part
    public static Thing Split(GameMesh m) {
        var t = new Thing { M = m, Of = new int[m.Index.Length] };
        Array.Fill(t.Of, -1);
        var weld = new Dictionary<Vector3, int>();
        var at = new int[m.Count];
        for (int v = 0; v < m.Count; v++) {
            var p = m.Pos(v);
            if (!weld.TryGetValue(p, out at[v]))
                weld[p] = at[v] = weld.Count;
        }
        var up = new int[weld.Count];
        int Top(int x) {
            while (up[x] != x)
                x = up[x] = up[up[x]];
            return x;
        }
        int part = 0;
        foreach (var (from, to) in Stretches(m)) {
            for (int i = 0; i < up.Length; i++)
                up[i] = i;
            bool Real(int i) => m.Index[i] < m.Count && m.Index[i + 1] < m.Count && m.Index[i + 2] < m.Count;
            for (int i = from; i + 2 < to; i += 3)
                if (Real(i)) {
                    int a = Top(at[m.Index[i]]);
                    up[Top(at[m.Index[i + 1]])] = a;
                    up[Top(at[m.Index[i + 2]])] = Top(a);
                }
            var piece = new Dictionary<int, int>();
            for (int i = from; i + 2 < to; i += 3)
                if (Real(i)) {
                    int r = Top(at[m.Index[i]]);
                    if (!piece.TryGetValue(r, out var n)) {
                        piece[r] = n = t.Pieces;
                        t.Part.Add(part);
                    }
                    t.Of[i] = n;
                }
            part++;
        }
        return t;
    }

    // some draws cover the whole mesh and others only a part of it, so cut at every start and end
    static IEnumerable<(int from, int to)> Stretches(GameMesh m) {
        foreach (var g in m.Ranges) {
            var cuts = new SortedSet<int> { g.First, g.First + g.Count / 3 * 3 };
            foreach (var r in m.AllRanges)
                foreach (int c in new[] { r.First, r.First + r.Count })
                    if (c > g.First && c < g.First + g.Count / 3 * 3 && (c - g.First) % 3 == 0)
                        cuts.Add(c);
            var l = cuts.ToList();
            for (int i = 0; i + 1 < l.Count; i++)
                yield return (l[i], l[i + 1]);
        }
    }

    // what's hidden is kept with the set: mesh ID → piece numbers
    public static string Note(string set) => Path.Combine(set, "hidden.json");

    public static Dictionary<string, HashSet<int>> Load(string set) {
        try {
            return Read(set);
        } catch (Exception e) when (e is JsonException or IOException) { Log.Once("Couldn't read the hidden parts of " + set, e); }
        return new();
    }

    // the same, but a damaged note is an error: for making a mod, see Sets.NeedNotes
    public static Dictionary<string, HashSet<int>> Read(string set) => set == null || !File.Exists(Note(set)) ? new()
        : JsonSerializer.Deserialize<Dictionary<string, HashSet<int>>>(File.ReadAllText(Note(set)))?.Where(x => x.Value is { Count: > 0 }).ToDictionary(x => x.Key, x => x.Value) ?? new();

    public static void Save(string set, Dictionary<string, HashSet<int>> l) {
        if (l.Values.All(x => x.Count == 0))
            File.Delete(Note(set));
        else
            SafeFile.Write(Note(set), JsonSerializer.Serialize(l.Where(x => x.Value.Count > 0).ToDictionary(x => x.Key, x => x.Value.Order())));
    }

    // returns the ini lines and writes the new index buffer; tex = the lines that swap its pictures
    public static (string over, string res) Build(Thing t, HashSet<int> gone, string tex, string dir, string id) {
        if (Enumerable.Range(0, t.Pieces).All(gone.Contains))
            return ("handling = skip\n", "");
        var ib = new uint[t.M.Index.Length];
        for (int i = 0; i < ib.Length; i++)
            ib[i] = t.M.Index[i] - (uint)t.M.Base;
        for (int i = 0; i + 2 < ib.Length; i++)
            if (t.Of[i] >= 0 && gone.Contains(t.Of[i]))
                ib[i + 1] = ib[i + 2] = ib[i];   // three times the same point draws nothing
        var f = t.M.Id + "_kept.ib";
        File.WriteAllBytes(Path.Combine(dir, f), MemoryMarshal.AsBytes(ib.AsSpan()).ToArray());
        return ("handling = skip\n" + tex + "ib = Resource_" + id + "_kept\ndraw = from_caller\n",
            "\n[Resource_" + id + "_kept]\ntype = Buffer\nformat = DXGI_FORMAT_R32_UINT\nfilename = " + f + "\n");
    }

    public static string Make(Settings s, string name, List<uint> l) {
        Mods.Ready();
        name = Mods.Clean(name);
        Free(s, l);
        var id = Mods.Id(name);
        var ini = new StringBuilder("; made with Windseal\n");
        foreach (var m in l) {
            var x = m.ToString("x8");
            ini.Append("\n" + (s.Names.TryGetValue(x, out var n) ? "; " + n + "\n" : "") + "[TextureOverride_" + (l.Count == 1 ? id : id + "_" + x) + "]\nhash = "
                + x + "\nhandling = skip\n");
        }
        var tmp = Directory.CreateTempSubdirectory("wwmhide").FullName;
        try {
            var src = Path.Combine(tmp, name);
            Directory.CreateDirectory(src);
            IniText.Write(Path.Combine(src, id + ".ini"), ini.ToString());
            return Mods.Install(s, src, "").names.Single();
        } finally { SafeFile.Remove(tmp); }
    }

    public static void Free(Settings s, IEnumerable<uint> l) {
        var on = Mods.List(s).Where(m => m.On).ToList();
        var ids = MeshIds.Read(s);
        foreach (var m in l.Select(ids.Now))
            if (on.FirstOrDefault(o => o.Meshes.Contains(m)) is { } use)
                throw new UserError("\"" + use.Name + "\" already changes " + s.Label(m) + ", and two mods on one mesh clash. Turn that one off in My mods first.");
    }
}
