using System.Text.RegularExpressions;
namespace WwmTool;

// the shape side of a set: <set>\shape\<id>.wwmmesh as the game had it, <set>\shape.glb for Blender, <set>\edited shape.glb coming back
public static class Shapes {
    public const string PartName = @"([0-9a-f]{8})_part([0-9]{1,6})(?![0-9])";   // what the parts of a mesh are called in Blender
    public static string Out(string set) => Path.Combine(set, "shape.glb");

    public static string Back(string set) => Path.Combine(set, "edited shape.glb");

    static string Raw(string set) => Path.Combine(set, "shape");
    public static string Raw(string set, string id) => Path.Combine(Raw(set), id + ".wwmmesh");

    // the IDs of what a set has the shape of
    public static HashSet<string> Ids(string set) => !Directory.Exists(Raw(set)) ? new() : Directory.GetFiles(Raw(set), "*.wwmmesh").Select(Path.GetFileNameWithoutExtension).ToHashSet();

    public static List<GameMesh> Load(string set) => !Directory.Exists(Raw(set)) ? new()
        : Directory.GetFiles(Raw(set), "*.wwmmesh").OrderBy(x => x).Select(f => GameMesh.Load(f, Path.GetFileNameWithoutExtension(f))).ToList();

    // without the ones seen from afar: those follow by themselves
    public static List<GameMesh> Near(string set) {
        var far = Lods.Far(set);
        far.UnionWith(FarLod.All(set));
        return Load(set).Where(m => !far.Contains(Convert.ToUInt32(m.Id, 16))).ToList();
    }

    public static void Keep(string set, string part, string id) {
        var f = Path.Combine(part, "mesh.wwmmesh");
        if (!File.Exists(f))
            return;
        Directory.CreateDirectory(Raw(set));
        File.Move(f, Path.Combine(Raw(set), id + ".wwmmesh"), true);
    }

    public static int Write(Settings s, string set) => Write(s, set, Near(set), Out(set));

    // the far-away ones in a file of their own, for someone who wants to shape those by hand: sent back under their own ID, that shape is used
    public static void WriteFar(Settings s, string set) {
        var near = Near(set).Select(m => m.Id).ToHashSet();
        // the game has a few with points that are no place at all, which Blender can't be given. The rest goes on without them
        bool Whole(GameMesh m) {
            bool ok = Enumerable.Range(0, m.Count).All(i => float.IsFinite(m.Pos(i).LengthSquared()));
            if (!ok)
                Log.Write("Left out of the far shapes for Blender, it has points without a place: " + m.Id);
            return ok;
        }
        Write(s, set, Load(set).Where(m => !near.Contains(m.Id) && Whole(m)).ToList(), Path.Combine(set, "far shapes.glb"));
    }

    static int Write(Settings s, string set, List<GameMesh> meshes, string to) {
        var l = new List<(GameMesh, string, string)>();
        foreach (var m in meshes) {
            var p = Sets.Find(set, m.Id + "_t00.png");
            l.Add((m, s.Label(Convert.ToUInt32(m.Id, 16)), File.Exists(p) ? p : null));
        }
        if (l.Count > 0)
            GameMesh.ToGlb(to, l);
        return l.Count;
    }

    public static List<(GameMesh m, GameMesh.Edited e)> Changed(string set, string glb) {
        var mine = Load(set).ToDictionary(m => m.Id);
        var r = new List<(GameMesh, GameMesh.Edited)>();
        foreach (var e in GameMesh.ReadGlb(glb)) {
            if (!mine.TryGetValue(e.Id, out var m))
                throw new UserError("The file has mesh " + e.Id + ", which isn't in this set. Pick the set it came from in the list.");
            if (!m.SameAs(e))
                r.Add((m, e));
        }
        return r;
    }

    // an edited shape from somewhere else. The one that was here, which Blender may have sent, is kept beside it
    public static void Take(string set, string glb) {
        GameMesh.ReadGlb(glb);
        var at = Back(set);
        if (Path.GetFullPath(glb).Equals(Path.GetFullPath(at), StringComparison.OrdinalIgnoreCase))
            return;
        var now = File.ReadAllBytes(glb);
        if (File.Exists(at) && !File.ReadAllBytes(at).AsSpan().SequenceEqual(now))
            File.Copy(at, Mods.Unique(Path.Combine(set, "edited shape " + File.GetLastWriteTime(at).ToString("yyyy-MM-dd HH.mm.ss") + ".glb")));
        SafeFile.Write(at, now);
    }

    // a dry run, so problems show up before anything is made
    public static (int changed, List<string> notes) Try(string set, string glb) {
        var n = new List<string>();
        var c = Changed(set, glb);
        var t = Directory.CreateTempSubdirectory("wwmtry").FullName;
        try {
            foreach (var (m, e) in c)
                n.AddRange(m.Build(e, t, "x").notes);
            foreach (var (m, e) in Lods.Follow(set, c, n))
                n.AddRange(m.Build(e, t, "x", true).notes);
        } finally { Directory.Delete(t, true); }
        return (c.Count, n);
    }

    public static string FindBlender(Settings s) {
        if (s.Blender != "" && File.Exists(s.Blender))
            return s.Blender;
        return Blenders().FirstOrDefault();
    }

    // the installed ones, newest first. By number: as text, "Blender 10.0" would come before "Blender 5.3"
    public static List<string> Blenders(string foundation = null) {
        foundation ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
        Version Of(string exe) => Version.TryParse(Regex.Match(Path.GetFileName(Path.GetDirectoryName(exe)), @"\d+\.\d+").Value, out var v) ? v : new();
        return Directory.Exists(foundation)
            ? Directory.GetFiles(foundation, "blender.exe", SearchOption.AllDirectories).OrderByDescending(Of).ThenByDescending(x => x).ToList() : new();
    }

    static readonly Lazy<string> script = new(() => {
        using var r = new StreamReader(typeof(Shapes).Assembly.GetManifestResourceStream("blender.py"));
        return r.ReadToEnd().Replace("\r\n", "\n");
    });

    public static string Script(string set) {
        string Q(string p) => "'" + p.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
        var src = File.Exists(Back(set)) ? Back(set) : Out(set);
        return script.Value.Replace("@OUT@", Q(Back(set))).Replace("@SRC@", Q(src));
    }
}
