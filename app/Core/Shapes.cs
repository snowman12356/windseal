namespace WwmTool;

// the shape side of a set: <set>\shape\<id>.wwmmesh as the game had it, <set>\shape.glb for Blender, <set>\edited shape.glb coming back
public static class Shapes {
    public const string PartName = @"([0-9a-f]{8})_part([0-9]{1,6})(?![0-9])";   // what the parts of a mesh are called in Blender
    public static string Out(string set) => Path.Combine(set, "shape.glb");

    public static string Back(string set) => Path.Combine(set, "edited shape.glb");

    static string Raw(string set) => Path.Combine(set, "shape");

    public static List<GameMesh> Load(string set) => !Directory.Exists(Raw(set)) ? new()
        : Directory.GetFiles(Raw(set), "*.wwmmesh").OrderBy(x => x).Select(f => GameMesh.Load(f, Path.GetFileNameWithoutExtension(f))).ToList();

    public static void Keep(string set, string part, string id) {
        var f = Path.Combine(part, "mesh.wwmmesh");
        if (!File.Exists(f))
            return;
        Directory.CreateDirectory(Raw(set));
        File.Move(f, Path.Combine(Raw(set), id + ".wwmmesh"), true);
    }

    public static int Write(Settings s, string set) {
        var l = new List<(GameMesh, string, string)>();
        foreach (var m in Load(set)) {
            var p = Path.Combine(set, m.Id + "_t00.png");
            l.Add((m, s.Label(Convert.ToUInt32(m.Id, 16)), File.Exists(p) ? p : null));
        }
        if (l.Count > 0)
            GameMesh.ToGlb(Out(set), l);
        return l.Count;
    }

    public static List<(GameMesh m, GameMesh.Edited e)> Changed(string set, string glb) {
        var mine = Load(set).ToDictionary(m => m.Id);
        var r = new List<(GameMesh, GameMesh.Edited)>();
        foreach (var e in GameMesh.ReadGlb(glb)) {
            if (!mine.TryGetValue(e.Id, out var m))
                throw new Exception("The file has mesh " + e.Id + ", which isn't in this set. Pick the set it came from in the list.");
            if (!m.SameAs(e))
                r.Add((m, e));
        }
        return r;
    }

    // a dry run, so problems show up before anything is made
    public static (int changed, List<string> notes) Try(string set, string glb) {
        var n = new List<string>();
        var c = Changed(set, glb);
        var t = Directory.CreateTempSubdirectory("wwmtry").FullName;
        try {
            foreach (var (m, e) in c)
                n.AddRange(m.Build(e, t, "x").notes);
        } finally { Directory.Delete(t, true); }
        return (c.Count, n);
    }

    public static string FindBlender(Settings s) {
        if (s.Blender != "" && File.Exists(s.Blender))
            return s.Blender;
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
        return Directory.Exists(d) ? Directory.GetFiles(d, "blender.exe", SearchOption.AllDirectories).OrderByDescending(x => x).FirstOrDefault() : null;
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
