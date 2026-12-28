using System.Text.RegularExpressions;
namespace WwmTool;

public record ModKey(string Press, string Title, string How, string File, int Line, string Raw);

public static class ModKeys {
    public static List<ModKey> Read(Settings s, Mod m) {
        var all = new List<ModKey>();
        var saved = Presets.Read(s, m);
        foreach (var file in IniFile.Of(m))
            foreach (var key in file.Sections.Where(x => x.Is("Key")).Select(x => new KeySection(x))) {
                var press = key.Press.Where(l => Mods.Nice(l.Value) != "").ToList();
                var title = Presets.Title(key.Name, m.Name, key.Vars.Count > 0 ? key.Vars[0].name : "Key").Trim();
                if (title == "")
                    title = "Key";
                title = char.ToUpper(title[0]) + title[1..];
                for (int i = 0; i < press.Count; i++)
                    all.Add(new ModKey(Mods.Nice(press[i].Value), title, i == 0 ? How(s, key, saved) : "Same as above", file.Path, press[i].No, press[i].Value));
            }
        return all;
    }

    // what pressing it does, and which value is on now
    static string How(Settings s, KeySection key, List<Choice> saved) {
        var values = key.Vars.Count > 0 ? key.Vars[0].values : Array.Empty<string>();
        var set = saved.FirstOrDefault(c => key.Vars.Any(v => c.UserName.EndsWith("\\" + v.name, StringComparison.OrdinalIgnoreCase)
            && c.Values.SequenceEqual(v.values)));
        var now = set == null ? null : Presets.Current(s, set);
        bool two = values.Length == 2 && values.Contains("0") && values.Contains("1");
        return key.Type switch {
            "hold" => "Hold",
            "toggle" => "On / off",
            "cycle" when two => "On / off" + (now == null ? "" : now == "0" ? " (now off)" : " (now on)"),
            "cycle" when values.Length > 1 => string.Join(" / ", values) + (now == null ? "" : " (now " + now + ")"),
            _ => "Press"
        };
    }

    // changes that one line and nothing else; the file as it was goes to Ini history
    public static void Change(Mod m, ModKey k, string raw) {
        Mods.Ready();
        var text = IniText.Read(k.File);
        var l = text.Split('\n');
        int i = k.Line - 1;
        var x = i < l.Length ? Regex.Match(l[i], @"^(\s*key\s*=\s*)(.*?)(\s*)$", RegexOptions.IgnoreCase) : Match.Empty;
        if (!x.Success || x.Groups[2].Value != k.Raw)
            throw new Exception("The mod's .ini has changed since this list was made. Click the mod again, then try once more.");
        File.Copy(k.File, IniText.NewCopy(m, k.File), true);
        l[i] = x.Groups[1].Value + raw + x.Groups[3].Value;
        IniText.Write(k.File, string.Join("\n", l));
    }
}
