using System.Text.RegularExpressions;
namespace WwmTool;

// The order mods load in. The loader runs everything that matches a mesh by match_priority and then by folder name, and
// the last one wins. The list in My mods is that order. A priority is written into a mod only where two mods that are on
// change the same mesh and the loader would otherwise take them the wrong way round; it's taken out again when it isn't needed.
public static class Order {
    const string Mark = "; load order, set by ", Sign = Mark + "Windseal";   // Mark alone also finds lines written under the tool's old name

    static readonly Regex Hash = new("^[0-9a-fA-F]{8}$"), Pri = new(@"^\s*match_priority\s*=\s*(-?\d+)\s*$", RegexOptions.IgnoreCase);

    public static string Key(string group, string name) => group == "" ? name : group + "\\" + name;
    public static string Key(Mod m) => Key(m.Group, m.Name);

    // the saved order first; mods it doesn't know come after, the way the loader sorts them by itself
    public static List<Mod> Sort(Settings s, List<Mod> l) {
        var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var k in s.Order)
            at.TryAdd(k, at.Count);
        return l.OrderBy(m => at.GetValueOrDefault(Key(m), int.MaxValue)).ThenBy(Key, StringComparer.Ordinal).ToList();
    }

    public static void Move(Settings s, Mod m, int to) {
        Place(s, m, to);
        Apply(s);
    }

    // only the list; the files follow with Apply
    public static void Place(Settings s, Mod m, int to) {
        Mods.Ready();
        var l = Mods.List(s);
        int from = l.FindIndex(x => x.Dir.Equals(m.Dir, StringComparison.OrdinalIgnoreCase));
        if (from < 0)
            throw new UserError("That mod isn't there any more.");
        to = Math.Clamp(to, 0, l.Count - 1);
        if (to == from)
            return;
        var x = l[from];
        l.RemoveAt(from);
        l.Insert(to, x);
        s.Order = l.Select(Key).ToList();
        s.Save();
    }

    public static void Renamed(Settings s, string from, string to) {
        int i = s.Order.FindIndex(k => k.Equals(from, StringComparison.OrdinalIgnoreCase));
        if (i < 0 || from == to)
            return;
        s.Order.RemoveAll(k => k.Equals(to, StringComparison.OrdinalIgnoreCase) && !k.Equals(from, StringComparison.OrdinalIgnoreCase));
        i = s.Order.FindIndex(k => k.Equals(from, StringComparison.OrdinalIgnoreCase));
        s.Order[i] = to;
        s.Save();
    }

    public static void Gone(Settings s, string key) => s.Order.RemoveAll(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));

    // the file as its maker wrote it
    public static string Strip(string text) {
        if (!text.Contains(Mark))
            return text;
        var o = new List<string>();
        var l = text.Split('\n');
        for (int i = 0; i < l.Length; i++) {
            if (!l[i].TrimStart().StartsWith(Mark)) {
                o.Add(l[i]);
                continue;
            }
            var was = Regex.Match(l[i], @"\(was (-?\d+)\)");
            if (i + 1 < l.Length && Pri.IsMatch(l[i + 1].TrimEnd('\r'))) {
                i++;
                if (was.Success)
                    o.Add("match_priority = " + was.Groups[1].Value + (l[i].EndsWith('\r') ? "\r" : ""));
            }
        }
        return string.Join("\n", o);
    }

    class Part {
        public uint Mesh;
        public int Line, PriLine = -1, Own;
        public string Space;
    }

    class File1 {
        public string Path, Raw;
        public string[] Lines;
        public List<Part> Parts = new();
    }

    static List<File1> Files(Settings s, Mod m) {
        var r = new List<File1>();
        var ids = MeshIds.Read(s);
        foreach (var f in m.Inis) {
            var raw = IniText.Read(f);
            var file = new File1 { Path = f, Raw = raw, Lines = Strip(raw).Split('\n') };
            var ini = IniFile.Parse(f, string.Join("\n", file.Lines));
            var space = ini.Namespace ?? string.Join("\\", Path.GetRelativePath(s.ModsDir, f).Split('\\').Select(Mods.Bare));
            foreach (var sec in ini.Sections.Where(x => x.Is("TextureOverride"))) {
                if (sec.Lines.FirstOrDefault(l => l.Is("hash") && Hash.IsMatch(l.Value)) is not { } hash)
                    continue;
                var p = new Part { Mesh = ids.Now(Convert.ToUInt32(hash.Value, 16)), Line = hash.No - 1, Space = space };
                foreach (var l in sec.Lines.Where(l => l.Is("match_priority")))
                    if (int.TryParse(l.Value, System.Globalization.NumberStyles.AllowLeadingSign, null, out var own)) {
                        p.PriLine = l.No - 1;
                        p.Own = own;
                    }
                file.Parts.Add(p);
            }
            r.Add(file);
        }
        return r;
    }

    // makes the files agree with the list; returns how many files changed
    public static int Apply(Settings s) {
        var all = Mods.List(s);
        var on = all.Where(m => m.On).Select(m => (m, at: all.IndexOf(m) + 1, files: Files(s, m))).ToList();
        int changed = 0;
        // meshes where the loader's own order differs from the list
        var wrong = new HashSet<uint>();
        foreach (var g in on.SelectMany(x => x.files.SelectMany(f => f.Parts).Select(p => (x.at, p))).Where(x => x.p.Mesh != 0).GroupBy(x => x.p.Mesh)) {
            var by = g.GroupBy(x => x.at).OrderBy(x => x.Key).Select(x => x.Select(y => y.p).ToList()).ToList();
            static int Compare(Part a, Part b) => a.Own != b.Own ? a.Own.CompareTo(b.Own) : string.CompareOrdinal(a.Space, b.Space);
            for (int i = 1; i < by.Count; i++)
                if (by[i - 1].Any(a => by[i].Any(b => Compare(a, b) >= 0))) {
                    wrong.Add(g.Key);
                    break;
                }
        }
        foreach (var (m, at, files) in on)
            foreach (var f in files) {
                var l = f.Lines.ToList();
                bool cr = f.Raw.Contains("\r\n");
                string end = cr ? "\r" : "";
                foreach (var p in f.Parts.Where(p => wrong.Contains(p.Mesh)).OrderByDescending(p => Math.Max(p.Line, p.PriLine))) {
                    var sign = Sign + (p.PriLine >= 0 ? " (was " + p.Own + ")" : "") + end;
                    var line = "match_priority = " + (at * 1000 + Math.Clamp(p.Own, -499, 499)) + end;
                    if (p.PriLine >= 0) {
                        l[p.PriLine] = line;
                        l.Insert(p.PriLine, sign);
                    } else if (p.Line == l.Count - 1) {
                        l[p.Line] = l[p.Line].TrimEnd('\r') + end;
                        l.Add(sign);
                        l.Add(line.TrimEnd('\r'));
                    } else {
                        l.Insert(p.Line + 1, line);
                        l.Insert(p.Line + 1, sign);
                    }
                }
                var text = string.Join("\n", l);
                if (text == f.Raw)
                    continue;
                IniText.Keep(m, f.Path);
                IniText.Write(f.Path, text);
                changed++;
            }
        // mods that are off go back to how their maker wrote them
        foreach (var m in all.Where(m => !m.On))
            foreach (var f in m.Inis) {
                var raw = IniText.Read(f);
                var t = Strip(raw);
                if (t != raw) {
                    IniText.Keep(m, f);
                    IniText.Write(f, t);
                    changed++;
                }
            }
        return changed;
    }
}
