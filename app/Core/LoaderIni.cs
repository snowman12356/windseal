using System.Text.RegularExpressions;
namespace WwmTool;

// The loader's own settings file. Read in any text format, saved as UTF-8.
public static class LoaderIni {
    static readonly Regex Dir = new(@"(?m)^(\s*mods_dir\s*=\s*)([^\r\n]*)");
    static string Read(string f) => IniText.Local(File.ReadAllBytes(f));
    static string At(string w) => Path.Combine(w, "wwm_dx12.ini");

    public static string ModsDir(string w) {
        try {
            var m = Dir.Match(Read(At(w)));
            return m.Success && m.Groups[2].Value.Trim() != "" ? m.Groups[2].Value.Trim() : null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    // one load_dll line for each DLL the loader takes into the game
    static readonly Regex Dll = new(@"(?im)^[ \t]*load_dll[ \t]*=[ \t]*([^\r\n]*)(\r?\n|\z)");

    public static List<string> Dlls(string w) {
        try {
            return Dll.Matches(Read(At(w))).Select(m => m.Groups[1].Value.Trim()).Where(x => x != "").ToList();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return new(); }
    }

    public static void SetDlls(string w, List<string> l) {
        if (!HasDir(w))
            throw new Exception("The mod loader's settings (wwm_dx12.ini) aren't in the game folder.");
        SafeFile.KeepToday(At(w), "wwm_dx12");
        IniText.Write(At(w), Dir.Replace(Dll.Replace(Read(At(w)), ""), m => m.Value + string.Concat(l.Select(x => "\r\nload_dll = " + x)), 1));
    }

    public static bool HasDir(string w) => File.Exists(At(w)) && Dir.IsMatch(Read(At(w)));

    public static void SetModsDir(string w, string d) {
        var t = Dir.Replace(Read(At(w)), m => m.Groups[1].Value + d);
        SafeFile.KeepToday(At(w), "wwm_dx12");
        IniText.Write(At(w), t);
    }
}
