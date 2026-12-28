namespace WwmTool;

// A mod's .ini as sections and lines, read the way the loader reads it. Everything that looks into an .ini goes by this
public sealed record IniLine(int No, string Text, string Key, string Value) {   // Key is null when the line has no =
    public bool Is(string key) => Key != null && Key.Equals(key, StringComparison.OrdinalIgnoreCase);
}

public sealed class IniSection {
    public string Name;   // without the brackets; "" for what comes before the first section
    public int No;
    public bool Closed = true;
    public readonly List<IniLine> Lines = new();   // no empty lines and no comments
    public bool Is(string kind) => Name.StartsWith(kind, StringComparison.OrdinalIgnoreCase);
}

public sealed class IniFile {
    public string Path;
    public readonly List<IniSection> Sections = new() { new() { Name = "" } };
    public string Namespace => Sections[0].Lines.FirstOrDefault(l => l.Is("namespace") && l.Value != "")?.Value;

    public static IniFile Read(string path) => Parse(path, IniText.Read(path));

    // for looking only: a file that can't be read is left out
    public static IEnumerable<IniFile> Of(Mod m) {
        foreach (var f in m.Inis) {
            IniFile file;
            try {
                file = Read(f);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                Log.Once("Left out " + f, e);
                continue;
            }
            yield return file;
        }
    }

    public static IniFile Parse(string path, string text) {
        var file = new IniFile { Path = path };
        int no = 0;
        foreach (var raw in text.Split('\n')) {
            no++;
            var t = raw.Trim();
            if (t == "" || t.StartsWith(';'))
                continue;
            if (Head(t) is { } name) {
                file.Sections.Add(new() { Name = name, No = no, Closed = t.Contains(']') });
                continue;
            }
            int i = t.IndexOf('=');
            file.Sections[^1].Lines.Add(i < 0 ? new(no, t, null, null) : new(no, t, t[..i].Trim(), t[(i + 1)..].Trim()));
        }
        return file;
    }

    // the name in a line that starts a section, or null
    public static string Head(string line) {
        var t = line.Trim();
        if (!t.StartsWith('['))
            return null;
        int end = t.IndexOf(']');
        return (end < 0 ? t[1..] : t[1..end]).Trim();
    }

    // the values a key goes through: "$x = 1, 2, 3"
    public static string[] Values(string v) => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
