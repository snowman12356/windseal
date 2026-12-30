using System.Text.RegularExpressions;
namespace WwmTool;

public static partial class Mods {
    static readonly Regex Reserved = new(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)", RegexOptions.IgnoreCase),
        Res = new(@"\b(Resource\w*)", RegexOptions.IgnoreCase);

    // the resources a line names: the whole rest of the line is one name, spaces and all, unless it's a longer sum
    static string Whole(string v) {
        var w = Regex.Replace(v, @"^((ref|reference|copy|copy_desc)\s+)+", "", RegexOptions.IgnoreCase).Trim();
        return w.StartsWith("Resource", StringComparison.OrdinalIgnoreCase) ? w : null;
    }

    public static IEnumerable<string> Uses(string v) => Whole(v) is { } w ? Res.Matches(w).Select(x => x.Value).Prepend(w).Distinct()
        : Res.Matches(v).Select(x => x.Value);

    static void CheckFile(string root, IniFile f, List<string> r, HashSet<string> def, List<(string res, string at)> use) {
        int depth = 0;
        void Say(int line, string what) => r.Add(Path.GetFileName(f.Path) + " line " + line + ": " + what);
        foreach (var sec in f.Sections) {
            if (depth > 0)
                Say(sec.No, "an \"if\" above has no \"endif\".");
            depth = 0;
            if (!sec.Closed)
                Say(sec.No, "the section name has no closing ].");
            if (sec.Is("Resource") && !def.Add(sec.Name))
                Say(sec.No, "[" + sec.Name + "] is there twice.");
            if (sec.Is("CustomShader"))
                def.Add(sec.Name);
            if (sec.Is("ShaderRegex"))
                Say(sec.No, "Windseal's mod loader can't do [ShaderRegex] sections, so this part of the mod won't work.");
            foreach (var l in sec.Lines) {
                if (Regex.IsMatch(l.Text, @"^if\b", RegexOptions.IgnoreCase))
                    depth++;
                else if (l.Text.Equals("endif", StringComparison.OrdinalIgnoreCase)) {
                    if (depth == 0)
                        Say(l.No, "\"endif\" without an \"if\".");
                    else
                        depth--;
                } else if (l.Key != null)
                    CheckLine(root, f, sec, l, what => Say(l.No, what), x => use.Add((x, Path.GetFileName(f.Path) + " line " + l.No)));
            }
        }
        if (depth > 0)
            r.Add(Path.GetFileName(f.Path) + ": the last \"if\" has no \"endif\".");
    }

    static bool CanCommand(IniSection s) => s.Is("TextureOverride") || s.Is("ShaderOverride") || s.Is("CommandList") || s.Is("CustomShader") || s.Is("Present");

    static void CheckLine(string root, IniFile f, IniSection sec, IniLine l, Action<string> say, Action<string> uses) {
        var v = l.Value;
        // what the loader leaves out: see "Not yet" in its README
        if (CanCommand(sec) && Regex.IsMatch(l.Key, @"^((pre|post)\s+)?(Resource|clear$)", RegexOptions.IgnoreCase))
            say("Windseal's mod loader can't do \"" + l.Key + " =\" yet, so this line is left out.");
        if (l.Is("hash")) {
            bool tex = sec.Is("TextureOverride");
            if (!Regex.IsMatch(v, tex ? "^[0-9a-fA-F]{8}$" : "^[0-9a-fA-F]{16}$"))
                say("\"" + v + "\" isn't a valid ID. It needs " + (tex ? 8 : 16) + " characters, 0-9 and a-f.");
            else if (v.Trim('0') == "")
                say("the mesh ID is still empty (00000000).");
        }
        if (l.Is("filename") || sec.Is("CustomShader") && v.Contains('.') && (l.Is("vs") || l.Is("ps") || l.Is("cs"))) {
            if (IniText.Beside(f.Path, v) is not { } file)
                say("\"" + v + "\" is a whole path. A mod can only use files in its own folder.");
            else if (Outside(file, root))
                say("\"" + v + "\" is outside the mods folder, so the game won't use it.");
            else if (!File.Exists(file))
                say("the file \"" + v + "\" is missing.");
        } else if (!sec.Is("Resource") && !v.StartsWith("ref"))
            foreach (var x in Whole(v) is { } w ? new[] { w } : Res.Matches(v).Select(x => x.Value))
                uses(x);
    }

    static bool Outside(string file, string root) {
        try {
            return !Folders.Within(file, root);
        } catch (Exception e) when (e is ArgumentException or PathTooLongException) { return false; }   // no file can have that name, so it's missing
    }

    // what's wrong with a mod, in words. def and use: the sections it has, and the ones its lines name
    public static List<string> Check(Settings s, Mod m) {
        var r = new List<string>();
        var def = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var use = new List<(string res, string at)>();
        if (m.Inis.Length == 0)
            r.Add(m.AllInis.Length > 0 ? "Every .ini file in it is off, because its name starts with DISABLED, so the game ignores this folder."
                : "There's no .ini file, so the game ignores this folder.");
        foreach (var f in m.Inis) {
            if (!IniText.Good(File.ReadAllBytes(f)))
                r.Add(Path.GetFileName(f)
                    + " is saved in an old text format the game can't read. The tool fixes it when you turn the mod on or press Play with mods.");
            CheckFile(s.ModsDir, IniFile.Read(f), r, def, use);
        }
        foreach (var (x, a) in use)
            if (!def.Contains(x) && !x.Contains('\\') && !Res.Matches(x).Any(q => def.Contains(q.Value)))
                r.Add(a + ": [" + x + "] doesn't exist in this mod.");
        foreach (var o in List(s))
            if (o.On && !o.Dir.Equals(m.Dir, StringComparison.OrdinalIgnoreCase)) {
                var c = o.Meshes.Intersect(m.Meshes).Where(h => h != 0).ToList();
                if (c.Count > 0)
                    r.Add("Changes the same mesh as \"" + o.Name + "\" (" + string.Join(", ", c.Select(h => h.ToString("x8")))
                        + "). If both are on, the one lower in My mods wins.");
                foreach (var k in o.RawKeys.Intersect(m.RawKeys))
                    r.Add("Uses the same key as \"" + o.Name + "\" (" + k + ").");
            }
        foreach (var f in Directory.GetFiles(m.Dir, "*", SearchOption.AllDirectories))
            if (!Fine.Contains(Path.GetExtension(f)))
                r.Add("\"" + Path.GetFileName(f) + "\" isn't something a mod needs. If you don't know what it is, delete it.");
        return r.Distinct().ToList();
    }
}
