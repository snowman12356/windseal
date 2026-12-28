using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// Meshes that got a new ID in a game update. One small file next to d3dx.ini says old = new, and the loader goes by it when it reads
// mods. So one line fixes every mod, also ones added later, and the mods' own files stay as they are
public static class MeshIds {
    public const string FileName = "mesh_ids.ini";
    static readonly Version Since = new(0, 7);   // the first loader that reads it
    static readonly Regex Id = new("^[0-9a-fA-F]{8}$"), Hash = new(@"(?im)^([ \t]*hash[ \t]*=[ \t]*)([0-9a-f]{8})\b");

    static string At(Settings s) => Path.Combine(s.ModsDir, FileName);

    // old → new. One step only, as in the loader: a new ID isn't looked up again
    public static Dictionary<uint, uint> Read(Settings s) {
        try {
            return Load(s);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            Log.Once("Couldn't read " + At(s), e);
            return new();
        }
    }

    static Dictionary<uint, uint> Load(Settings s) {
        var r = new Dictionary<uint, uint>();
        if (s.ModsDir == "" || !File.Exists(At(s)))
            return r;
        foreach (var l in IniFile.Parse(At(s), IniText.Read(At(s))).Sections.SelectMany(x => x.Lines))
            if (l.Key != null && Id.IsMatch(l.Key) && Id.IsMatch(l.Value) && Convert.ToUInt32(l.Key, 16) is not 0 and var a && Convert.ToUInt32(l.Value, 16) is not 0 and var b)
                r[a] = b;
        return r;
    }

    public static uint Now(this Dictionary<uint, uint> ids, uint id) => ids.GetValueOrDefault(id, id);

    static void Save(Settings s, Dictionary<uint, uint> l) {
        if (l.Count == 0) {
            File.Delete(At(s));
            return;
        }
        var t = new StringBuilder("; Meshes that got a new ID in a game update: old = new. This counts for every mod.\r\n; Windseal writes this file: My mods, right-click, More, Changed mesh IDs.\r\n\r\n");
        foreach (var (a, b) in l.OrderBy(x => x.Value).ThenBy(x => x.Key))
            t.Append(a.ToString("x8") + " = " + b.ToString("x8") + "\r\n");
        IniText.Write(At(s), t.ToString());
    }

    // from now on b is the mesh that was a. Older lines that led to a lead to b too, and b itself is a real ID again
    public static void Change(Settings s, uint a, uint b) {
        Mods.Ready();
        if (a == 0 || b == 0 || a == b)
            throw new Exception("Those two IDs can't be used: they have to be different, and not 00000000.");
        if (s.ModsDir == "" || !Directory.Exists(s.ModsDir))
            throw new Exception("The mods folder is missing.");
        if (Version.TryParse(Game.LoaderVersion(s.Win64r), out var v) && v < Since)
            throw new Exception("The mod loader in the game folder is " + v + ", and this needs " + Since + " or newer. Update it, or pick \"" + OneMod + "\".");
        var l = Load(s);
        foreach (var k in l.Where(x => x.Value == a).Select(x => x.Key).ToList())
            l[k] = b;
        l[a] = b;
        l.Remove(b);
        Save(s, l);
        if (s.Names.TryGetValue(a.ToString("x8"), out var name) && s.Names.TryAdd(b.ToString("x8"), name))
            s.Save();
    }

    public const string AllMods = "In all mods", OneMod = "Only in this mod";

    public static void Undo(Settings s, uint a) {
        Mods.Ready();
        var l = Load(s);
        if (l.Remove(a))
            Save(s, l);
    }

    // an .ini with the IDs of now written into it, for a mod that goes to someone who doesn't have this list
    public static string Put(string text, Dictionary<uint, uint> ids) =>
        Swap(text, x => ids.Now(x));

    // only whole "hash =" lines of meshes: a shader's ID is twice as long
    public static string Swap(string text, Func<uint, uint> to) => Hash.Replace(text, m => {
        uint was = Convert.ToUInt32(m.Groups[2].Value, 16), now = to(was);
        return now == was ? m.Value : m.Groups[1].Value + now.ToString("x8");
    });

    // a mod with points or triangles of its own for this mesh. They were made for the old one, so they may not fit the new one
    public static bool OwnShape(Mod m, Dictionary<uint, uint> ids, uint now) =>
        IniFile.Of(m).SelectMany(f => f.Sections).Where(x => x.Is("TextureOverride"))
            .Any(x => x.Lines.Any(l => l.Is("hash") && Id.IsMatch(l.Value) && ids.Now(Convert.ToUInt32(l.Value, 16)) == now)
                && x.Lines.Any(l => l.Is("ib") || l.Key != null && Regex.IsMatch(l.Key, "^vb[0-9]$", RegexOptions.IgnoreCase)));
}
