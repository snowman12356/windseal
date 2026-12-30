using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// Changes inside a mod's .ini. The file as it was goes to Ini history first
public static partial class Mods {
    // an on/off key for simple mods: everything the mod does goes inside "if on"
    public static void AddKey(Settings s, Mod m, string key) {
        Ready();
        if (!Regex.IsMatch(key, "^(F([1-9]|1[0-2])|[A-Z0-9])$"))
            throw new Exception("Use F1 to F12, a letter or a number.");
        if (m.Inis.Length != 1 || m.Keys.Count > 0)
            throw new Exception("This mod already has its own keys or is more complex, so change it in its .ini file.");
        var f = m.Inis[0];
        var src = IniText.Read(f);
        bool crlf = src.Contains("\r\n");
        src = src.Replace("\r\n", "\n");
        if (Regex.IsMatch(src, @"(?im)^\s*(\[Constants\]|if |\$)"))
            throw new Exception("This mod already has its own on/off logic, so change it in its .ini file.");
        var other = List(s).FirstOrDefault(o => o.On && o.Dir != m.Dir && o.RawKeys.Contains(key));
        if (other != null)
            throw new Exception("\"" + other.Name + "\" already uses " + key + ".");
        var o1 = new StringBuilder("[Constants]\nglobal persist $on = 1\n\n[Key_OnOff]\nkey = no_modifiers " + (key.Length > 1 ? "VK_" + key : key)
            + "\ntype = cycle\n$on = 0, 1\n\n");
        int gated = 0;
        var lines = src.Split('\n');
        for (int i = 0; i < lines.Length;) {
            var name = IniFile.Head(lines[i]);
            o1.Append(lines[i++]).Append('\n');
            if (name == null || !Regex.IsMatch(name, "^(Texture|Shader)Override", RegexOptions.IgnoreCase))
                continue;
            // the lines that say what to match stay first and outside; from the first real command on, everything goes inside
            var head = new List<string>();
            var body = new List<string>();
            for (; i < lines.Length && !lines[i].TrimStart().StartsWith('['); i++) {
                var t = lines[i].Trim();
                if (Matching.IsMatch(t) || body.Count == 0 && (t == "" || t.StartsWith(';')))
                    head.Add(lines[i]);
                else
                    body.Add(lines[i]);
            }
            while (body.Count > 0 && body[^1].Trim() == "")
                body.RemoveAt(body.Count - 1);
            foreach (var x in head)
                o1.Append(x).Append('\n');
            if (body.Count == 0)
                continue;
            o1.Append("if $on == 1\n");
            foreach (var x in body)
                o1.Append(x).Append('\n');
            o1.Append("endif\n\n");
            gated++;
        }
        if (gated == 0)
            throw new Exception("There's nothing in this mod that a key could switch.");
        var all = o1.ToString().TrimEnd('\n') + "\n";
        File.Copy(f, IniText.NewCopy(m, f), true);
        IniText.Write(f, crlf ? all.Replace("\n", "\r\n") : all);
    }

    static readonly Regex Matching = new(@"^(hash|match_\w+|filter_index|iteration|analyse_options|stereomode|format|width|height|width_multiply|height_multiply|override_byte_stride|override_vertex_count|uav_byte_stride|expand_region_copy|deny_cpu_read|allow_duplicate_hash|depth_filter|partner|model)\s*=",
        RegexOptions.IgnoreCase);

    static readonly Encoding Plain = new UTF8Encoding(false);

    // the file as it was goes to Ini history first, so "Last version" in the .ini editor undoes this
    // a is the ID it has now, which the .ini may still have as an older one
    public static int SwapId(Mod m, uint a, uint b, Dictionary<uint, uint> ids = null) {
        Ready();
        if (ids != null && ids.Now(b) != b)
            throw new Exception(b.ToString("x8") + " is an old ID: it was changed to " + ids.Now(b).ToString("x8") + " for all mods. Undo that first, in More, Changed mesh IDs.");
        int n = 0;
        var todo = new List<(string file, byte[] was, byte[] now)>();
        foreach (var f in m.Inis) {
            // byte for byte, so that only the ID changes, whatever format the text is in. The ones with two bytes a letter become UTF-8
            var was = File.ReadAllBytes(f);
            var enc = IniText.IsWide(was) ? Plain : Encoding.Latin1;
            var t = enc == Plain ? IniText.Text(was) : enc.GetString(was);
            var u = MeshIds.Swap(t, x => {
                if ((ids?.Now(x) ?? x) != a)
                    return x;
                n++;
                return b;
            });
            if (u == t)
                continue;
            todo.Add((f, was, enc.GetBytes(u)));
        }
        int done = 0;
        try {
            foreach (var (f, was, now) in todo) {
                SafeFile.Write(IniText.NewCopy(m, f), was);
                SafeFile.Write(f, now);
                done++;
            }
        } catch {   // a mod with half its IDs changed is worse than one that wasn't touched
            foreach (var (f, was, _) in todo.Take(done))
                SafeFile.Quietly("put back " + f, () => SafeFile.Write(f, was));
            throw;
        }
        return n;
    }
}
