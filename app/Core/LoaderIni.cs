using System.Text.RegularExpressions;
namespace WwmTool;

// The loader's own settings file. Read in any text format, saved as UTF-8. Its lines are taken apart just as the loader does it (nextLine and
// splitLine in common.cpp): where the two disagree, a line could hide from one of them
public static class LoaderIni {
    static readonly char[] Blank = { ' ', '\t', '\r', '\n' };
    static string Read(string f) => IniText.Local(File.ReadAllBytes(f));
    static string At(string w) => Path.Combine(w, "wwm_dx12.ini");

    static bool Is(string line, string name) {
        int q = line.IndexOf('=');
        return q >= 0 && line[..q].Trim(Blank).Replace('\u0130', 'i').Equals(name, StringComparison.OrdinalIgnoreCase);   // Windows' small letter of that one is an i
    }

    static string Value(string line) => line[(line.IndexOf('=') + 1)..].Trim(Blank);

    static List<string> Lines(string w) => Read(At(w)).Split('\n').ToList();
    static void Write(string w, List<string> l) => IniText.Write(At(w), string.Join("\n", l));

    static void Unread(string w, Exception e) {   // not there is normal before Set up
        if (w != "" && e is not (FileNotFoundException or DirectoryNotFoundException))
            Log.Once("Couldn't read the loader's settings", e);
    }

    // the loader takes the first one
    public static string ModsDir(string w) {
        try {
            return Lines(w).FirstOrDefault(l => Is(l, "mods_dir")) is { } x && Value(x) != "" ? Value(x) : null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
            Unread(w, e);
            return null;
        }
    }

    // one load_dll line for each DLL the loader takes into the game
    public static List<string> Dlls(string w) {
        try {
            return Lines(w).Where(l => Is(l, "load_dll")).Select(Value).Where(x => x != "").ToList();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
            Unread(w, e);
            return new();
        }
    }

    static List<string> Without(List<string> l) {
        var r = l.Where(x => !Is(x, "load_dll")).ToList();
        if (r.Count > 0 && r.Count < l.Count && r[^1].EndsWith('\r'))   // it was the last line
            r.Add("");
        return r;
    }

    public static void SetDlls(string w, List<string> dlls) {
        if (!HasDir(w))
            throw new UserError("The mod loader's settings (wwm_dx12.ini) aren't in the game folder.");
        SafeFile.KeepToday(At(w), "wwm_dx12");
        var l = Without(Lines(w));
        int at = l.FindIndex(x => Is(x, "mods_dir"));
        if (dlls.Count > 0) {
            var end = l[at].EndsWith('\r') ? "\r" : "";
            l[at] = l[at].TrimEnd('\r') + "\r";
            l.InsertRange(at + 1, dlls.Select((x, i) => "load_dll = " + x + (i < dlls.Count - 1 ? "\r" : end)));
        }
        Write(w, l);
    }

    // only these may stay; for settings that come from somewhere else, such as a backup
    public static void KeepDlls(string w, IEnumerable<string> fine) {
        var l = Dlls(w);
        var keep = l.Where(x => fine.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
        if (keep.Count == l.Count)
            return;
        Write(w, Without(Lines(w)));
        if (keep.Count > 0 && HasDir(w))
            SetDlls(w, keep);
    }

    public static bool HasDir(string w) => File.Exists(At(w)) && Lines(w).Any(l => Is(l, "mods_dir"));

    // the settings file made or put right for this mods folder, with mods on
    public static void Put(string w, string d) {
        if (HasDir(w))
            SetModsDir(w, d);
        else {
            var t = File.Exists(At(w)) ? Read(At(w)).TrimEnd() + "\r\n" : "";
            SafeFile.KeepToday(At(w), "wwm_dx12");
            IniText.Write(At(w), (t.Trim() == "" ? "[wwm-dx12]\r\n" : t) + "mods_dir = " + d + "\r\n");
        }
        var now = Read(At(w));
        var on = Regex.Replace(now, @"(?im)^([ \t]*mods_on[ \t]*=[ \t]*)0\b", "${1}1");
        if (on != now)
            IniText.Write(At(w), on);
    }

    public static void SetModsDir(string w, string d) {
        var l = Lines(w).Select(x => Is(x, "mods_dir") ? "mods_dir = " + d + (x.EndsWith('\r') ? "\r" : "") : x).ToList();
        SafeFile.KeepToday(At(w), "wwm_dx12");
        Write(w, l);
    }
}
