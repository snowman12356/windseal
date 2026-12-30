using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;

// A set: a folder with the pictures and the shape of something from the game, or a mod's pictures
public static class Sets {
    public static bool HasSet(string d) => Cards(d).Any() || File.Exists(Shapes.Out(d));
    public static IEnumerable<string> Cards(string d) => Places(d).SelectMany(x => Directory.GetFiles(x, "*.json")).Where(j => File.Exists(Path.ChangeExtension(j, ".png")))
        .OrderBy(x => Path.GetFileName(Path.GetDirectoryName(x)) == Far).ThenBy(Path.GetFileName);   // by mesh, the far LOD last

    // what's also seen from afar is kept in folders of its own, so pictures and shapes aren't mixed up: in one of these,
    // and that inside a folder per thing when there are several things
    public const string Close = "1 close", Lod = "2 LOD", Far = "3 far LOD";
    static readonly string[] Levels = { Close, Lod, Far };

    static bool Level(string d) => Levels.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);

    // the folders a set's pictures can be in
    static IEnumerable<string> Places(string set) {
        yield return set;
        foreach (var d in Directory.GetDirectories(set))
            if (Level(d))
                yield return d;
            else
                foreach (var x in Levels.Select(l => Path.Combine(d, l)).Where(Directory.Exists))
                    yield return x;
    }

    public static bool Sorted(string set) => Places(set).Skip(1).Any();

    // a file of the set, wherever it was put
    public static string Find(string set, string name) =>
        (Directory.Exists(set) ? Places(set).Select(x => Path.Combine(x, name)).FirstOrDefault(File.Exists) : null) ?? Path.Combine(set, name);

    // where each mesh's files go. same: groups that start with the thing itself, far: the far LOD meshes
    public static Dictionary<uint, string> Layout(Settings s, IEnumerable<uint> meshes, List<List<uint>> same, ICollection<uint> far, bool sort) {
        var head = new Dictionary<uint, uint>();
        foreach (var g in same.Where(g => g.Count > 1))
            foreach (var m in g.Skip(1).Where(m => !same.Any(q => q.Count > 0 && q[0] == m)))
                head.TryAdd(m, g[0]);
        var l = meshes.Distinct().ToList();
        if (!sort)
            return l.ToDictionary(m => m, _ => "");
        bool several = l.Where(m => !far.Contains(m)).Select(m => head.GetValueOrDefault(m, m)).Distinct().Count() > 1;
        string Name(uint m) {
            string id = m.ToString("x8"), n = s.Label(m);
            n = n == id ? "" : string.Concat(n.Split(Path.GetInvalidFileNameChars().Append(';').Append('=').ToArray()));
            n = IniText.Halves(IniText.Cut(n, 40)).Trim().TrimEnd('.', ' ');
            return n == "" ? id : n + " " + id;
        }
        return l.ToDictionary(m => m, m => far.Contains(m) ? Far
            : Path.Combine(several ? Name(head.GetValueOrDefault(m, m)) : "", head.ContainsKey(m) ? Lod : Close));
    }

    static readonly Regex Picture = new(@"^([0-9a-f]{8})_t[0-9]{2}(_[0-9]+)?(_alpha)?\.(png|json)$");

    // puts the pictures into their folders. A set with nothing seen from afar stays as it is
    public static void Sort(Settings s, string set) {
        var same = Same(set);
        var far = FarLod.All(set);
        if (!same.Any(g => g.Count > 1) && far.Count == 0)
            return;
        var files = Places(set).SelectMany(Directory.GetFiles).Select(f => (f, m: Picture.Match(Path.GetFileName(f)))).Where(x => x.m.Success)
            .Select(x => (x.f, id: Convert.ToUInt32(x.m.Groups[1].Value, 16))).ToList();
        var to = Layout(s, files.Select(x => x.id), same, far, true);
        foreach (var (f, id) in files) {
            var at = Path.Combine(set, to[id], Path.GetFileName(f));
            if (File.Exists(at))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(at));
            File.Move(f, at);
        }
    }

    // things with one and the same colour picture, such as a thing and how the game draws it far away. An edited colour picture of one is for all of a group
    static string Note(string set) => Path.Combine(set, "same picture.json");

    public static void SaveSame(string set, List<List<string>> groups) => SafeFile.Write(Note(set), JsonSerializer.Serialize(groups));

    // one more of what this thing looks like from afar
    public static void Join(string set, uint thing, uint far) {
        var l = Same(set);
        if (l.FirstOrDefault(g => g.Count > 0 && g[0] == thing) is { } g) {
            if (!g.Contains(far))
                g.Add(far);
        } else
            l.Add(new() { thing, far });
        SaveSame(set, l.Select(g => g.Select(x => x.ToString("x8")).ToList()).ToList());
    }

    static bool Damaged(Exception e) => e is JsonException or FormatException or OverflowException or ArgumentException or NullReferenceException;

    static List<List<uint>> ReadSame(string set) => set == null || !File.Exists(Note(set)) ? new()
        : JsonSerializer.Deserialize<List<List<string>>>(File.ReadAllText(Note(set))).Select(g => g.Select(x => Convert.ToUInt32(x, 16)).ToList()).ToList();

    // Before a mod is made: what's hidden and what goes along from afar has to be readable. For looking, a damaged note counts as none; a mod
    // made that way would lack those parts, and nobody would know
    public static void NeedNotes(string set) {
        foreach (var (file, read) in new (string, Action)[] { (Hiding.Note(set ?? ""), () => Hiding.Read(set)), (FarLod.Note(set ?? ""), () => FarLod.Read(set)), (Note(set ?? ""), () => ReadSame(set)) })
            try {
                read();
            } catch (Exception e) when (Damaged(e)) {
                throw new UserError("\"" + Path.GetFileName(file) + "\" in this set is damaged, so no mod was made: parts of it would be missing. Get the thing again in step 1, or delete that file to go on without what's in it.", e);
            }
    }

    public static List<List<uint>> Same(string set) {
        try {
            return ReadSame(set);
        } catch (Exception e) when (e is IOException || Damaged(e)) { Log.Once("Couldn't read which things share a picture in " + set, e); }
        return new();
    }
}
