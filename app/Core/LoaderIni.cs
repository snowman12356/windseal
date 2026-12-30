using System.Text.RegularExpressions;
namespace WwmTool;

// The loader's own settings file. Read in any text format, saved as UTF-8.
public static class LoaderIni {
    static readonly Regex Dir = new(@"(?m)^(\s*mods_dir\s*=\s*)([^\r\n]*)");
    static string Read(string f) => IniText.Local(File.ReadAllBytes(f));
    static string At(string w) => Path.Combine(w, "wwm_dx12.ini");

    static void Unread(string w, Exception e) {   // not there is normal before Set up
        if (w != "" && e is not (FileNotFoundException or DirectoryNotFoundException))
            Log.Once("Couldn't read the loader's settings", e);
    }

    public static string ModsDir(string w) {
        try {
            var m = Dir.Match(Read(At(w)));
            return m.Success && m.Groups[2].Value.Trim() != "" ? m.Groups[2].Value.Trim() : null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
            Unread(w, e);
            return null;
        }
    }

    // one load_dll line for each DLL the loader takes into the game
    static readonly Regex Dll = new(@"(?im)^[ \t\r]*load_dll[ \t]*=[ \t]*([^\r\n]*)(\r?\n|\z)");   // the loader doesn't mind what's in front of it either

    public static List<string> Dlls(string w) {
        try {
            return Dll.Matches(Read(At(w))).Select(m => m.Groups[1].Value.Trim()).Where(x => x != "").ToList();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
            Unread(w, e);
            return new();
        }
    }

    public static void SetDlls(string w, List<string> l) {
        if (!HasDir(w))
            throw new UserError("The mod loader's settings (wwm_dx12.ini) aren't in the game folder.");
        SafeFile.KeepToday(At(w), "wwm_dx12");
        IniText.Write(At(w), Dir.Replace(Dll.Replace(Read(At(w)), ""), m => m.Value + string.Concat(l.Select(x => "\r\nload_dll = " + x)), 1));
    }

    // only these may stay; for settings that come from somewhere else, such as a backup
    public static void KeepDlls(string w, IEnumerable<string> fine) {
        var l = Dlls(w);
        var keep = l.Where(x => fine.Contains(x, StringComparer.OrdinalIgnoreCase)).ToList();
        if (keep.Count == l.Count)
            return;
        IniText.Write(At(w), Dll.Replace(Read(At(w)), ""));
        if (keep.Count > 0 && HasDir(w))
            SetDlls(w, keep);
    }

    public static bool HasDir(string w) => File.Exists(At(w)) && Dir.IsMatch(Read(At(w)));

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
        var t = Dir.Replace(Read(At(w)), m => m.Groups[1].Value + d);
        SafeFile.KeepToday(At(w), "wwm_dx12");
        IniText.Write(At(w), t);
    }
}
