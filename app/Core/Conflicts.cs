using System.Text.RegularExpressions;
namespace WwmTool;

// One place in a mod's .ini that changes something in the game, and the files it brings in for it
public record Spot(string File, int Line, string Id, HashSet<string> Sets, List<string> Uses, string Range);

// Two mods that are on and change the same thing. Mine is the mod the mark is on
public record Clash(Mod Other, string Kind, string What, Spot Mine, Spot Theirs, bool Both);

public static class Conflicts {
    static readonly Regex Slot = new(@"^((ps|vs|cs|gs|ds|hs)-(t|cb)\d+|vb\d+|ib|handling|draw\w*|run)$");

    // section kind → everything the mod changes of that kind. Keys are listed as their own kind
    static List<(string kind, Spot spot)> Read(Mod m, Dictionary<uint, uint> ids) {
        var all = new List<(string, Spot)>();
        foreach (var f in IniFile.Of(m)) {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sec in f.Sections.Where(x => x.Is("Resource")))
                foreach (var l in sec.Lines.Where(x => x.Is("filename")))
                    files[sec.Name] = l.Value;
            foreach (var sec in f.Sections) {
                if (sec.Is("Key"))
                    foreach (var l in sec.Lines.Where(x => x.Is("key") && Mods.Nice(x.Value) != ""))
                        all.Add(("key", new Spot(f.Path, l.No, Mods.Nice(l.Value), new(), new(), "")));
                else if ((sec.Is("TextureOverride") ? "mesh" : sec.Is("ShaderOverride") ? "shader" : null) is { } kind && Read(f, sec, files) is { } spot)
                    all.Add((kind, kind == "mesh" && uint.TryParse(spot.Id, System.Globalization.NumberStyles.HexNumber, null, out var x)
                        ? spot with { Id = ids.Now(x).ToString("x8") } : spot));
            }
        }
        return all;
    }

    static Spot Read(IniFile f, IniSection sec, Dictionary<string, string> files) {
        string id = null, range = "";
        int at = 0;
        var sets = new HashSet<string>();
        var uses = new List<string>();
        foreach (var l in sec.Lines.Where(x => x.Key is { Length: > 0 })) {
            var k = l.Key.ToLowerInvariant();
            if (k == "hash") {
                id = l.Value.ToLowerInvariant();
                at = l.No;
            } else if (k is "match_first_index" or "match_index_count")
                range += k + l.Value + " ";
            else if (Slot.IsMatch(k)) {
                sets.Add(k);
                foreach (var r in Mods.Uses(l.Value))
                    if (files.TryGetValue(r, out var file))
                        uses.Add(file);
            }
        }
        return id == null || id.Trim('0') == "" ? null : new Spot(f.Path, at, id, sets, uses.Distinct().ToList(), range);
    }

    // what clashes for each mod that's on, by its folder
    public static Dictionary<string, List<Clash>> Find(Settings s, List<Mod> mods) {
        var r = new Dictionary<string, List<Clash>>(StringComparer.OrdinalIgnoreCase);
        var ids = MeshIds.Read(s);
        var on = mods.Where(m => m.On).Select(m => (m, all: Read(m, ids))).ToList();
        foreach (var g in on.SelectMany(x => x.all.Select(p => (x.m, p.kind, p.spot))).GroupBy(x => (x.kind, x.spot.Id))) {
            var by = g.GroupBy(x => x.m).ToList();
            if (by.Count < 2)
                continue;
            for (int a = 0; a < by.Count; a++)
                for (int b = a + 1; b < by.Count; b++) {
                    var hit = by[a].SelectMany(x => by[b].Select(y => (x: x.spot, y: y.spot)))
                        .FirstOrDefault(p => g.Key.kind == "key" || Meets(p.x, p.y, g.Key.kind));
                    if (hit.x == null)
                        continue;
                    var what = g.Key.kind == "mesh" ? s.Names.TryGetValue(g.Key.Id, out var n) ? n + " (" + g.Key.Id + ")" : g.Key.Id : g.Key.Id;
                    bool both = hit.x.Sets.Any(k => k.StartsWith("draw")) && hit.y.Sets.Any(k => k.StartsWith("draw"));
                    void Add(Mod mine, Mod other, Spot p, Spot q) {
                        if (!r.TryGetValue(mine.Dir, out var l))
                            r[mine.Dir] = l = new();
                        l.Add(new Clash(other, g.Key.kind, what, p, q, both));
                    }
                    Add(by[a].Key, by[b].Key, hit.x, hit.y);
                    Add(by[b].Key, by[a].Key, hit.y, hit.x);
                }
        }
        return r;
    }

    // one that changes the colour picture and one that changes the bumps of the same mesh get along
    static bool Meets(Spot a, Spot b, string kind) {
        if (a.Range != "" && b.Range != "" && a.Range != b.Range)
            return false;
        if (a.Sets.Count == 0 || b.Sets.Count == 0)
            return false;
        if (kind == "shader")
            return a.Sets.Overlaps(b.Sets.Where(k => k != "handling"));   // both only hiding it is fine
        static bool Whole(Spot x) => x.Sets.Any(k => k is "handling" or "run" || k.StartsWith("draw"));
        return Whole(a) || Whole(b) || a.Sets.Overlaps(b.Sets);
    }
}
