using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;

public class Settings {
    public string Win64r { get; set; } = "";
    public string ModsDir { get; set; } = "";
    public string LastBuild { get; set; } = "";

    public Dictionary<string, string> Names { get; set; } = new();

    public string TexturesDir { get; set; } = "";
    public string BackupsDir { get; set; } = "";
    public string RemovedDir { get; set; } = "";
    public string LibraryDir { get; set; } = "";
    public string Paint { get; set; } = "";
    public string Blender { get; set; } = "";
    public string RunBefore { get; set; } = "";
    public string RunAfter { get; set; } = "";
    public List<string> Removals { get; set; } = new();
    public List<string> Order { get; set; } = new();
    public bool Warned { get; set; }

    string Or(string v, string d) => v == "" ? Path.Combine(Home, d) : v;
    public string Textures => Or(TexturesDir, "Textures");

    public string Backup => Or(BackupsDir, "Backups");

    public string Removed => Or(RemovedDir, "Removed mods");

    public string Library => Or(LibraryDir, "Library");

    public string Previews => Path.Combine(Home, "Previews");
    public static string Home = AppContext.BaseDirectory;
    static string File_ => Path.Combine(Home, "settings.json");
    public string Label(uint m) => Names.TryGetValue(m.ToString("x8"), out var n) ? n : m.ToString("x8");

    // something to tell the person about the settings that were just loaded
    public static string Trouble;

    // another program, such as a virus scanner, may hold the file for a moment. Starting without it would lose what's in it
    static string Text() {
        for (int i = 0; ; i++)
            try {
                return File.ReadAllText(File_);
            } catch (IOException) when (i < 20) { Thread.Sleep(100); }
    }

    public static Settings Load() {
        Settings s = null;
        Trouble = null;
        if (File.Exists(File_))
            try {
                s = JsonSerializer.Deserialize<Settings>(Text());
            } catch (JsonException e) {
                Log.Error("settings.json is damaged", e);
                SafeFile.Quietly("keep the damaged settings", () => File.Copy(File_, Path.Combine(Home, "settings (damaged).json"), true));
                Trouble = "Your settings were damaged, so Windseal starts with new ones. Names and load order are gone.\nThe old file: settings (damaged).json";
            }
        s ??= new();
        foreach (var p in typeof(Settings).GetProperties())
            if (p.CanWrite && p.PropertyType == typeof(string) && p.GetValue(s) == null)
                p.SetValue(s, "");
        s.Names ??= new();
        s.Removals ??= new();
        s.Order ??= new();
        s.Order.RemoveAll(x => x == null);
        if (!Directory.Exists(s.Win64r))
            s.Win64r = Game.Find() ?? "";
        var m = LoaderIni.ModsDir(s.Win64r);
        if (m != null)
            s.ModsDir = m;
        return s;
    }

    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, IgnoreReadOnlyProperties = true };
    static readonly object saving = new();

    public void Save() {
        lock (saving)
            SafeFile.Write(File_, JsonSerializer.Serialize(this, Readable));
    }
}

public static class Game {
    public const string App = "3564740";
    static string SteamDir() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
    static bool CantRead(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException;
    public static string Find() => Versions.All().FirstOrDefault()?.Folder;

    public static string FindSteam() {
        var libs = new List<string>();
        try {
            var st = SteamDir();
            if (st != null) {
                libs.Add(st);
                var v = Path.Combine(st, "steamapps", "libraryfolders.vdf");
                if (File.Exists(v))
                    foreach (Match m in Regex.Matches(File.ReadAllText(v), "\"path\"\\s+\"([^\"]+)\""))
                        libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
        } catch (Exception e) when (CantRead(e)) { Log.Once("Couldn't read where Steam keeps its games", e); }
        foreach (var l in libs) {
            var p = Path.GetFullPath(Path.Combine(l, @"steamapps\common\Where Winds Meet\Engine\Binaries\Win64r"));
            if (File.Exists(Path.Combine(p, "wwm.exe")))
                return p;
        }
        return null;
    }

    static readonly bool pretendClosed = Environment.GetEnvironmentVariable("WWMTOOL_TEST_CLOSED") == "1";

    public static bool Running => !pretendClosed && Process.GetProcessesByName("wwm").Length > 0;

    public static bool LoaderOn(string w) => File.Exists(Path.Combine(w, "dxgi.dll"));
    public static bool LoaderKnown(string w) => IsLoader(Path.Combine(w, LoaderOn(w) ? "dxgi.dll" : "dxgi.dll.off"));

    static string LoaderText(string f) {
        try {
            return File.Exists(f) ? FileVersionInfo.GetVersionInfo(f).FileDescription ?? "" : "";
        } catch (IOException) { return ""; }
    }

    public static bool IsLoader(string f) => LoaderText(f).Contains("Windseal loader");

    // the version of our loader in the game folder, switched on or off; nothing when it isn't there
    public static string LoaderVersion(string w) {
        foreach (var n in new[] { "dxgi.dll", "dxgi.dll.off" }) {
            var f = Path.Combine(w, n);
            if (IsLoader(f))
                return FileVersionInfo.GetVersionInfo(f).FileVersion ?? "";
        }
        return "";
    }

    public static string LoaderLog(string w) => Path.Combine(w, "windseal_loader.log");

    static string ReadLog(string w) {
        using var r = new StreamReader(new FileStream(LoaderLog(w), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return r.ReadToEnd();
    }

    static bool FailedToLoad(string w, string dll) {
        try {
            return File.Exists(LoaderLog(w)) && ReadLog(w).Contains("couldn't load " + dll + " (", StringComparison.OrdinalIgnoreCase);
        } catch (IOException) { return false; }
    }

    public static void SetLoader(string w, bool on) {
        NeedClosed();
        string a = Path.Combine(w, "dxgi.dll"), b = a + ".off";
        if (on && File.Exists(a) && !IsLoader(a))
            throw new Exception("The dxgi.dll in the game folder isn't Windseal's mod loader. Move it somewhere else and put Windseal's there.");
        if (on && !File.Exists(a)) {
            if (!File.Exists(b))
                throw new Exception("The mod loader (dxgi.dll) isn't in the game folder.");
            File.Move(b, a);
        }
        if (!on && File.Exists(a)) {
            if (File.Exists(b))
                throw new Exception("Both dxgi.dll and dxgi.dll.off exist. Remove one of them first.");
            if (!IsLoader(a))
                throw new Exception("dxgi.dll isn't Windseal's mod loader, so it was left alone.");
            File.Move(a, b);
        }
    }

    public static void NeedClosed() {
        if (Running)
            throw new Exception("Close the game first, then try again.");
    }

    // a test run never starts anything through Steam
    public static void Launch(string w) {
        if (pretendClosed)
            return;
        if (!File.Exists(Path.Combine(w, "wwm.exe")))
            throw new Exception("The game wasn't found. In Tools, click Game to pick it.");
        var (file, args) = Versions.Start(w);
        Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, WorkingDirectory = file.Contains("://") ? "" : w });
    }

    // Steam's own Properties window: its launch option can be changed there without starting the game, which its pick-one window always does
    public static void PickDirectX() {
        if (!pretendClosed)
            Ui.Open("steam://gameproperties/" + App);
    }

    // which of Steam's two start options is saved: 0 is DirectX 11, 1 is DirectX 12, null means Steam asks every time
    public static int? SavedDirectX() {
        try {
            var st = SteamDir();
            if (st == null)
                return null;
            foreach (var f in Directory.GetDirectories(Path.Combine(st, "userdata")).Select(d => Path.Combine(d, "config", "localconfig.vdf")).Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTime)) {
                var m = Regex.Match(File.ReadAllText(f), "\"" + App + "\"\\s*\\{\\s*\"DefaultLaunchOption\"\\s*\\{\\s*\"\\w+\"\\s*\"([01])\"");
                if (m.Success)
                    return m.Groups[1].Value[0] - '0';
            }
        } catch (Exception e) when (CantRead(e)) { Log.Once("Couldn't read Steam's DirectX choice", e); }
        return null;
    }

    public static int RunningDirectX(string w) {
        try {
            var m = Regex.Matches(ReadLog(w), @"session: DirectX (\d+)");
            return m.Count > 0 ? int.Parse(m[^1].Groups[1].Value) : 0;
        } catch (Exception e) when (CantRead(e)) { return 0; }   // no log yet
    }

    public static string Build(string w) {
        if (w != "" && !Versions.InSteam(w))
            return Versions.Number(w);
        try {
            var acf = Path.GetFullPath(Path.Combine(w, @"..\..\..\..\..\appmanifest_" + App + ".acf"));
            return Regex.Match(File.ReadAllText(acf), "\"buildid\"\\s+\"(\\d+)\"").Groups[1].Value;
        } catch (Exception e) when (CantRead(e)) {
            Log.Once("Couldn't read the game's version", e);
            return "";
        }
    }

    public static List<(bool ok, string text)> Health(Settings s) {
        var r = new List<(bool, string)>();
        void A(bool ok, string good, string bad) => r.Add((ok, ok ? good : bad));
        string w = s.Win64r;
        A(File.Exists(Path.Combine(w, "wwm.exe")), "Game found",
            "The game wasn't found. Start it once and Windseal will spot it, or click Game in Tools to pick it.");
        if (!File.Exists(Path.Combine(w, "wwm.exe")))
            return r;
        A(LoaderKnown(w), LoaderOn(w) ? "Mod loader is on" : "Mod loader is off (the game starts without mods)", LoaderOn(w)
            ? "The dxgi.dll in the game folder isn't Windseal's mod loader" : "The mod loader (dxgi.dll) is missing");
        A(Directory.Exists(s.ModsDir) && File.Exists(Path.Combine(s.ModsDir, "d3dx.ini")), "Mods folder found: " + s.ModsDir,
            "The mods folder in wwm_dx12.ini doesn't exist: " + s.ModsDir);
        foreach (var f in LoaderIni.Dlls(w)) {
            var n = Path.GetFileName(f);
            bool there = File.Exists(f), bad = there && FailedToLoad(w, f);
            A(there && !bad, n + " loads with your mods", there ? n + " couldn't be loaded the last time you played"
                : n + " is gone from its folder. Pick it again in Tools, When you play");
        }
        var b = Build(w);
        A(s.LastBuild == "" || b == "" || b == s.LastBuild, b == "" ? "The game's version number couldn't be read, so updates won't be noticed" : s.LastBuild == ""
            ? "Game version " + b + ". Once the mods look right in the game, press Mods look right, so the tool can warn you after an update"
            : "Game version " + b + ", same as when it last worked",
            "The game has updated since it last worked (" + s.LastBuild + " → " + b + "). Mods may look broken until they're repaired.");
        try {
            if (File.Exists(LoaderLog(w))) {
                var t = ReadLog(w);
                bool bad = t.Contains("mods are off until the game restarts");
                A(!bad, t.Contains("ready for finding") ? "Last DirectX 12 start: mods and finding both loaded"
                    : "Mod loader has started before", "Last start: the mod loader ran into a problem and switched mods off. The loader log says more");
            }
        } catch (IOException) { }   // the game is writing it right now; the next look gets it
        return r;
    }
}

public class Mod {
    public string Dir, Name, Group = "";
    public bool On;

    public List<string> Keys = new(),
        RawKeys = new();

    public List<uint> Meshes = new();
    public string[] AllInis => Directory.GetFiles(Dir, "*.ini", SearchOption.AllDirectories);
    // the ones the game reads: the loader skips every file and folder whose name starts with DISABLED
    public string[] Inis => AllInis.Where(f => !Path.GetRelativePath(Dir, f).Split('\\').Any(Mods.IsOff)).ToArray();
}

public static class Mods {
    const string Off = "DISABLED_";

    public static string Root(Settings s) => Path.Combine(s.ModsDir, "Mods");

    public static Func<bool> CanReload = () => false;

    public static void Ready() {

        if (Game.Running && !CanReload())
            throw new Exception("Close the game first, then try again.");
    }

    public static string Nice(string k) {
        var o = new List<string>();
        foreach (var p in k.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            if (p.StartsWith("no_", StringComparison.OrdinalIgnoreCase))
                continue;
            o.Add(KeyNames.Shown.TryGetValue(p, out var n) ? n : p.StartsWith("VK_") ? p[3..] : char.ToUpper(p[0]) + p[1..]);
        }
        return string.Join("+", o);
    }

    // the tool writes DISABLED_, but the loader goes by DISABLED alone, and other tools write "DISABLED Hat" or "DISABLEDHat"
    public static bool IsOff(string n) => n.StartsWith("DISABLED", StringComparison.OrdinalIgnoreCase);

    public static string Bare(string n) =>
        IsOff(n) && (n.StartsWith(Off, StringComparison.OrdinalIgnoreCase) ? n[9..].TrimStart(' ') : n[8..].TrimStart('-', ' ')) is { Length: > 0 } b ? b : n;

    public static List<Mod> List(Settings s) {
        var l = new List<Mod>();
        if (Directory.Exists(Root(s)))
            Walk(s, Root(s), "", l, 0);
        return Order.Sort(s, l);
    }

    // a folder with an .ini in it is a mod; a folder with only folders in it is a group
    static void Walk(Settings s, string at, string group, List<Mod> l, int deep) {
        foreach (var d in Directory.GetDirectories(at))
            try {
                var n = Path.GetFileName(d);
                if (n.EndsWith(".part"))
                    continue;
                bool own = Directory.EnumerateFiles(d, "*.ini").Any(), below = own || Directory.EnumerateFiles(d, "*.ini", SearchOption.AllDirectories).Any();
                if (!below)
                    continue;
                if (own || deep >= 2 || IsOff(n))
                    l.Add(Read(d, group));
                else
                    Walk(s, d, group == "" ? n : group + "\\" + n, l, deep + 1);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Once("Left out of the list, " + d, e); }
    }   // one that can't be opened doesn't take the others with it

    // Windows can't open a folder whose name ends in a space or a dot, but zips and other systems can bring one. It gets the name without
    public static List<string> Straighten(Settings s) {
        var done = new List<string>();
        void In(string at, int deep) {
            foreach (var x in Directory.GetDirectories(at))
                try {
                    var d = x;
                    var n = Path.GetFileName(d);
                    if (n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) && n.Length > 5) {   // a rename that was cut off halfway
                        d = Unique(Path.Combine(at, n[..^5]));
                        Directory.Move(x, d);
                        n = Path.GetFileName(d);
                        done.Add(n);
                    }
                    var t = n.TrimEnd(' ', '.');
                    if (t != n) {
                        d = Unique(Path.Combine(at, t == "" ? "Mod" : t));
                        Directory.Move(Exact(x), Exact(d));
                        done.Add(Path.GetFileName(d));
                    }
                    if (deep < 2 && !Directory.EnumerateFiles(d, "*.ini").Any())
                        In(d, deep + 1);
                } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Once("Couldn't put the name right of " + x, e); }
        }
        if (Directory.Exists(Root(s)))
            In(Root(s), 0);
        return done;
    }

    // a path Windows takes letter for letter: any length, and with a space or dot at the end of a name
    static string Exact(string p) => p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p[2..] : @"\\?\" + p;

    public static Mod Read(string d, string group) {
        var n = Path.GetFileName(d);
        var m = new Mod { Dir = d, Group = group, On = !IsOff(n), Name = Bare(n) };
        foreach (var f in m.Inis) {
            string sec = "";
            string[] lines;
            try {
                lines = IniText.Lines(f);
            } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
            foreach (var raw in lines) {
                var t = raw.Trim();
                if (t.StartsWith('[')) {
                    sec = t;
                    continue;
                }
                var i = t.IndexOf('=');
                if (i < 0 || t.StartsWith(';'))
                    continue;
                var k = t[..i].Trim().ToLowerInvariant();
                var v = t[(i + 1)..].Trim();
                if (k == "key" && sec.StartsWith("[Key", StringComparison.OrdinalIgnoreCase)) {
                    m.RawKeys.Add(Nice(v));
                    m.Keys.Add((Nice(v) + " " + Regex.Replace(sec.Trim('[', ']')[3..].Replace(m.Name, ""), "_", " ").Trim()).Trim());
                }
                if (k == "hash" && sec.StartsWith("[TextureOverride", StringComparison.OrdinalIgnoreCase)
                    && uint.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out var h))
                    m.Meshes.Add(h);
            }
        }
        return m;
    }

    public static List<string> Groups(Settings s) => List(s).Select(m => m.Group).Where(g => g != "").Distinct().ToList();

    static string Place(Settings s, string group, string name, bool on) => Path.Combine(Root(s), group, (on ? "" : Off) + name);

    static void Free(Settings s, string group, string name) {

        var at = Path.Combine(Root(s), group);
        if (Directory.Exists(at) && Directory.GetDirectories(at).Any(d => Bare(Path.GetFileName(d)).Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new Exception("\"" + name + "\" already exists there. Pick another name or remove that one first.");
        NotInMod(s, Place(s, group, name, true));
    }

    public static string Clean(string n) {
        n = IniText.Halves(string.Concat((n ?? "").Split(Path.GetInvalidFileNameChars()))).Trim().TrimEnd('.', ' ');
        if (n == "" || IsOff(n) || n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || Reserved.IsMatch(n))
            throw new Exception("That name can't be used.");
        if (n.Length > 100)
            throw new Exception("That name is too long. Use up to 100 characters.");
        return n;
    }

    static string CleanGroup(string g) => string.Join("\\", (g ?? "").Split('\\', '/').Select(x => x.Trim()).Where(x => x != "").Take(2).Select(Clean));

    // a mod inside another mod would never be listed
    static void NotInMod(Settings s, string to) {
        for (var p = Path.GetDirectoryName(to); p.Length > Root(s).Length; p = Path.GetDirectoryName(p))
            if (Directory.Exists(p) && Directory.EnumerateFiles(p, "*.ini").Any())
                throw new Exception("\"" + Path.GetFileName(p) + "\" is a mod, so it can't be used as a group.");
    }

    // returns the folder the mod is in afterwards
    public static string Move(Settings s, Mod m, string group, string name, bool on) {
        Ready();
        group = CleanGroup(group);
        name = Clean(name);
        var to = Place(s, group, name, on);
        if (string.Equals(to, m.Dir, StringComparison.Ordinal))
            return to;
        bool same = m.Group.Equals(group, StringComparison.OrdinalIgnoreCase) && m.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        if (!same)
            Free(s, group, name);
        else if (Directory.Exists(to) && !to.Equals(m.Dir, StringComparison.OrdinalIgnoreCase))
            throw new Exception("Both an on and an off copy of this mod exist. Remove one of them.");
        NotInMod(s, to);
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        if (same && on == m.On) {
            var t = Unique(to + ".part");
            Shift(m.Dir, t, m.Name);
            try {
                Directory.Move(t, to);
            } catch {
                Directory.Move(t, m.Dir);   // half renamed, it would be missing from the list
                throw;
            }
        } else
            Shift(m.Dir, to, m.Name);
        Tidy(s, Path.GetDirectoryName(m.Dir));
        Presets.Moved(s, m.Dir, to);
        Order.Renamed(s, Order.Key(m), Order.Key(group, name));
        return to;
    }

    static void Shift(string from, string to, string name) {
        try {
            Directory.Move(from, to);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException
            && Directory.Exists(from)) {
            throw new Exception("\"" + name
            + "\" couldn't be moved, so nothing was changed. One of its files or its folder is probably open in another program. Close that and try again.");
        }
    }

    static void Tidy(Settings s, string p) {
        while (p.Length > Root(s).Length && Directory.Exists(p) && !Directory.EnumerateFileSystemEntries(p).Any()) {
            Directory.Delete(p);
            p = Path.GetDirectoryName(p);
        }
    }

    // saves old-format .ini files of mods that are on as UTF-8, so the game can load them; returns the mods it fixed
    public static List<string> Fix(Settings s) => List(s).Where(m => m.On && IniText.Fix(m) > 0).Select(m => m.Name).ToList();
    public static string Set(Settings s, Mod m, bool on) => Move(s, m, m.Group, m.Name, on);

    public static string Remove(Settings s, Mod m) {
        Ready();
        Directory.CreateDirectory(s.Removed);
        var to = Unique(Path.Combine(s.Removed, m.Name));
        if (Path.GetPathRoot(Path.GetFullPath(m.Dir)).Equals(Path.GetPathRoot(Path.GetFullPath(to)), StringComparison.OrdinalIgnoreCase))
            Shift(m.Dir, to, m.Name);
        else {
            try {
                CopyDir(m.Dir, to);
            } catch {
                SafeFile.Remove(to);
                throw;
            }
            Delete(m.Dir);
        }
        s.Removals.Add(to);
        Order.Gone(s, Order.Key(m));
        s.Save();
        Tidy(s, Path.GetDirectoryName(m.Dir));
        return to;
    }

    // a folder with read-only files in it can't be deleted until they're made normal
    public static void Delete(string d) {
        foreach (var f in Directory.GetFiles(d, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(d, true);
    }

    // what may be deleted for good. The removed folder can be set to anywhere, so outside the tool's own folder only what the tool put there counts
    public static List<string> Gone(Settings s) {
        if (!Directory.Exists(s.Removed))
            return new();
        bool own = Path.GetFullPath(s.Removed).TrimEnd('\\').Equals(Path.Combine(Settings.Home, "Removed mods"), StringComparison.OrdinalIgnoreCase);
        return Directory.GetDirectories(s.Removed).Where(d => own || s.Removals.Contains(d, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    public static void Purge(Settings s, List<string> dirs) {
        foreach (var d in dirs) {
            Delete(d);
            s.Removals.RemoveAll(x => x.Equals(d, StringComparison.OrdinalIgnoreCase));
        }
        s.Save();
    }

    public static void Duplicate(Settings s, Mod m, string name) {
        Ready();
        name = Clean(name);
        Free(s, m.Group, name);
        CopyDir(m.Dir, Place(s, m.Group, name, false));
    }

    public static string Unique(string p) {
        var q = p;
        for (int i = 2; Directory.Exists(q) || File.Exists(q); i++)
            q = p + " (" + i + ")";
        return q;
    }

    public static void CopyDir(string a, string b) {
        a = Exact(Path.GetFullPath(a));
        b = Exact(Path.GetFullPath(b)).TrimEnd('\\') + "\\";
        int cut = a.TrimEnd('\\').Length + 1;
        var dirs = Directory.GetDirectories(a, "*", SearchOption.AllDirectories);
        var files = Directory.GetFiles(a, "*", SearchOption.AllDirectories);
        Directory.CreateDirectory(b);
        foreach (var d in dirs)
            Directory.CreateDirectory(b + d[cut..]);
        foreach (var f in files)
            Copy(f, b + f[cut..]);
    }

    static void Copy(string f, string to) {
        File.Copy(f, to);
        if ((File.GetAttributes(to) & FileAttributes.ReadOnly) != 0)
            File.SetAttributes(to, FileAttributes.Normal);
    }

    static readonly HashSet<string> Fine = new(StringComparer.OrdinalIgnoreCase) { ".ini", ".dds", ".buf", ".ib", ".vb", ".hlsl", ".dxil", ".txt", ".md", ".png",
        ".jpg", ".jpeg", ".bin", ".assets", ".fmt", ".json", ".webp" };

    // returns the installed names; programs inside a download are left out and reported, never copied into the game
    public static (List<string> names, List<string> skipped) Install(Settings s, string arc, string group = "") {
        Ready();
        group = CleanGroup(group);
        if (!Directory.Exists(arc)) {
            if (!File.Exists(arc))
                throw new Exception(Path.GetFileName(arc) + " isn't there any more.");
            if (!Regex.IsMatch(arc, @"\.(zip|rar|7z)$", RegexOptions.IgnoreCase))
                throw new Exception(Path.GetFileName(arc) + " isn't a mod. Add a .zip, .rar or .7z, or drop the mod's folder here.");
        }
        var tmp = Directory.CreateTempSubdirectory("wwmmod").FullName;
        var skipped = new List<string>();
        var names = new List<string>();
        try {
            if (Directory.Exists(arc))
                CopyDir(arc, Path.Combine(tmp, Path.GetFileName(arc.TrimEnd('\\'))));
            else if (!Unzip(arc, tmp)) {
                var z = new[] { @"C:\Program Files\7-Zip\7z.exe", @"C:\Program Files (x86)\7-Zip\7z.exe" }.FirstOrDefault(File.Exists)
                    ?? throw new Exception("Opening this archive needs 7-Zip. Install it, or extract the mod and drop its folder here.");
                var p = new ProcessStartInfo(z) { CreateNoWindow = true, UseShellExecute = false };
                foreach (var a in new[] { "x", arc, "-o" + tmp, "-y", "-pnone" })
                    p.ArgumentList.Add(a);
                using var q = Process.Start(p);
                q.WaitForExit();
                if (q.ExitCode != 0)
                    throw new Exception(Path.GetFileName(arc)
                        + " couldn't be opened. It's damaged or needs a password. If you can extract it yourself, drop its folder here.");
            }
            var inis = Directory.GetFiles(tmp, "*.ini", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("d3dx", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(f).Equals("wwm_dx12.ini", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetDirectoryName).Distinct().OrderBy(x => x.Length).ToList();
            var roots = new List<string>();
            foreach (var d in inis)
                if (!roots.Any(r => d == r || d.StartsWith(r + Path.DirectorySeparatorChar)))
                    roots.Add(d);
            if (roots.Count == 0)
                throw new Exception("No mod was found in there (a mod needs an .ini file).");
            var plan = roots.Select(r => (r, n: Clean(IniText.Whole(Bare(r == tmp ? Path.GetFileNameWithoutExtension(arc) : Path.GetFileName(r)))))).ToList();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // two mods with one name get the folder they were in added: Dress (Red), Dress (Blue)
            plan = plan.Select(x => {
                var n = x.n;
                if (plan.Count(y => y.n.Equals(x.n, StringComparison.OrdinalIgnoreCase)) > 1)
                    n = Clean(x.n + " ("
                + Path.GetFileName(Path.GetDirectoryName(x.r)) + ")");
                var u = n;
                for (int i = 2; !taken.Add(u); i++)
                    u = n
                + " " + i;
                return (x.r, u);
            })
                .ToList();
            foreach (var (_, n) in plan)
                Free(s, group, n);
            var begun = new List<string>();
            try {
                foreach (var (r, n) in plan) {
                    var to = Place(s, group, n, true);
                    begun.Add(to);
                    foreach (var f in Directory.GetFiles(r, "*", SearchOption.AllDirectories)) {
                        if (!Fine.Contains(Path.GetExtension(f))) {
                            skipped.Add(Path.GetFileName(f));
                            continue;
                        }
                        var t = Path.Combine(to, IniText.Whole(Path.GetRelativePath(r, f)));
                        Directory.CreateDirectory(Path.GetDirectoryName(t));
                        Copy(f, t);
                    }
                    foreach (var f in Directory.GetFiles(to, "*.ini", SearchOption.AllDirectories)) {
                        var b = File.ReadAllBytes(f);
                        var x = IniText.Read(f);
                        var y = IniText.Whole(x);
                        if (!IniText.Good(b) || x != y)
                            IniText.Write(f, y);
                    }
                    names.Add(n);
                }
            } catch {
                foreach (var d in begun)
                    SafeFile.Remove(d);
                throw;
            }
            return (names, skipped);
        } finally { SafeFile.Remove(tmp); }
    }

    // false means Windows' own unzipping can't read it; 7-Zip knows more kinds and gets the next try
    static bool Unzip(string arc, string to) {
        if (!arc.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return false;
        try {
            using var z = ZipFile.Open(arc, ZipArchiveMode.Read, IniText.ZipNames(arc));
            foreach (var e in z.Entries) {
                var p = e.FullName.Split('/', '\\').Where(x => x != "" && x != ".").ToArray();
                if (p.Contains(".."))
                    throw new Exception(Path.GetFileName(arc) + " tries to put files outside its own folder, so it wasn't added.");
                if (p.Length == 0)
                    continue;
                var f = Path.Combine(p.Select(Fit).Prepend(to).ToArray());
                if (e.FullName[^1] is '/' or '\\') {
                    Directory.CreateDirectory(f);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                e.ExtractToFile(f);
            }
            return true;
        } catch (InvalidDataException) { return false; }
    }

    // a name from a zip, made into one Windows can have
    static string Fit(string n) {
        n = string.Concat(n.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).TrimEnd(' ', '.');
        return n == "" ? "_" : Reserved.IsMatch(n) ? "_" + n : n;
    }

    public static string Blank(Settings s, string name, string group, string mesh) {
        Ready();
        name = Clean(name);
        group = CleanGroup(group);
        Free(s, group, name);
        var id = Id(name);
        var d = Place(s, group, name, true);
        Directory.CreateDirectory(d);
        IniText.Write(Path.Combine(d, id + ".ini"),
            "; " + name + "\n\n[TextureOverride_" + id + "]\n; the mesh this mod changes (find it with Make a mod)\nhash = " + (mesh == "" ? "00000000" : mesh)
                + "\n; swap a texture: put colour.dds in this folder and remove the ; from the lines below\n;ps-t0 = Resource_" + id + "_colour\n\n;[Resource_" + id
                + "_colour]\n;filename = colour.dds\n");
        return d;
    }

    public static string Id(string n) {
        var id = Regex.Replace(n, @"[^A-Za-z0-9_]+", "_").Trim('_');
        return id != "" ? id : "Mod_" + System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(n)))[..8];
    } // a name with no plain letters gets a made-up one inside the .ini

    public static void Pack(Mod m, string zip) {
        var part = zip + ".part";
        File.Delete(part);
        try {
            using (var z = ZipFile.Open(part, ZipArchiveMode.Create))
                foreach (var f in Directory.GetFiles(m.Dir, "*", SearchOption.AllDirectories))
                    if (Fine.Contains(Path.GetExtension(f))) {
                        var n = m.Name + "/" + Path.GetRelativePath(m.Dir, f).Replace('\\', '/');
                        if (f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && Order.Strip(IniText.Read(f)) is var t && t != IniText.Read(f)) {
                            using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false));
                            w.Write(t);
                        } else
                            z.CreateEntryFromFile(f, n);
                    }
            File.Move(part, zip, true);
        } finally { File.Delete(part); }
    }

    static readonly Regex Reserved = new(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)", RegexOptions.IgnoreCase), Sec = new(@"^\s*\[([^\]]+)\]"),
        Res = new(@"\b(Resource\w*)", RegexOptions.IgnoreCase);

    // the resources a line names: the whole rest of the line is one name, spaces and all, unless it's a longer sum
    static string Whole(string v) {
        var w = Regex.Replace(v, @"^((ref|reference|copy|copy_desc)\s+)+", "", RegexOptions.IgnoreCase).Trim();
        return w.StartsWith("Resource", StringComparison.OrdinalIgnoreCase) ? w : null;
    }

    public static IEnumerable<string> Uses(string v) => Whole(v) is { } w ? Res.Matches(w).Select(x => x.Value).Prepend(w).Distinct()
        : Res.Matches(v).Select(x => x.Value);

    public static List<string> Check(Settings s, Mod m) {
        var r = new List<string>();
        var def = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var use = new List<(string res, string at)>();
        if (m.Inis.Length == 0)
            r.Add(m.AllInis.Length > 0 ? "Every .ini file in it is off, because its name starts with DISABLED, so the game ignores this folder."
                : "There's no .ini file, so the game ignores this folder.");
        foreach (var f in m.Inis) {
            int n = 0, depth = 0;
            string sec = "";
            string at(string x = "") => Path.GetFileName(f) + " line " + n + x;
            if (!IniText.Good(File.ReadAllBytes(f)))
                r.Add(Path.GetFileName(f)
                    + " is saved in an old text format the game can't read. The tool fixes it when you turn the mod on or press Play with mods.");
            foreach (var raw in IniText.Lines(f)) {
                n++;
                var t = raw.Trim();
                if (t == "" || t.StartsWith(';'))
                    continue;
                var q = Sec.Match(t);
                if (q.Success) {
                    if (depth > 0)
                        r.Add(at() + ": an \"if\" above has no \"endif\".");
                    depth = 0;
                    sec = q.Groups[1].Value;
                    if (sec.StartsWith("Resource", StringComparison.OrdinalIgnoreCase) && !def.Add(sec))
                        r.Add(at() + ": [" + sec + "] is there twice.");
                    if (sec.StartsWith("CustomShader", StringComparison.OrdinalIgnoreCase))
                        def.Add(sec);
                    continue;
                }
                if (t.StartsWith('[')) {
                    r.Add(at() + ": the section name has no closing ].");
                    continue;
                }
                var low = t.ToLowerInvariant();
                if (Regex.IsMatch(low, @"^if\b")) {
                    depth++;
                    continue;
                }
                if (low == "endif") {
                    if (--depth < 0) {
                        r.Add(at() + ": \"endif\" without an \"if\".");
                        depth = 0;
                    }
                    continue;
                }
                var i = t.IndexOf('=');
                if (i < 0)
                    continue;
                var k = low[..i].Trim();
                var v = t[(i + 1)..].Trim();
                if (k == "hash") {
                    bool tex = sec.StartsWith("TextureOverride", StringComparison.OrdinalIgnoreCase);
                    if (!Regex.IsMatch(v, tex ? "^[0-9a-fA-F]{8}$" : "^[0-9a-fA-F]{16}$"))
                        r.Add(at() + ": \"" + v + "\" isn't a valid ID. It needs " + (tex ? 8 : 16) + " characters, 0-9 and a-f.");
                    else if (v.Trim('0') == "")
                        r.Add(at() + ": the mesh ID is still empty (00000000).");
                }
                if (k == "filename" || (k is "vs" or "ps" or "cs" && v.Contains('.') && sec.StartsWith("CustomShader", StringComparison.OrdinalIgnoreCase))) {
                    if (IniText.Beside(f, v) is not { } file)
                        r.Add(at() + ": \"" + v + "\" is a whole path. A mod can only use files in its own folder.");
                    else if (!File.Exists(file))
                        r.Add(at() + ": the file \"" + v + "\" is missing.");
                } else if (!sec.StartsWith("Resource", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("ref")) {
                    if (Whole(v) is { } w)
                        use.Add((w, at()));
                    else
                        foreach (Match x in Res.Matches(v))
                            use.Add((x.Value, at()));
                }
            }
            if (depth > 0)
                r.Add(Path.GetFileName(f) + ": the last \"if\" has no \"endif\".");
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
            var q = Sec.Match(lines[i].Trim());
            o1.Append(lines[i++]).Append('\n');
            if (!q.Success || !Regex.IsMatch(q.Groups[1].Value, "^(Texture|Shader)Override", RegexOptions.IgnoreCase))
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

    // the file as it was goes to Ini history first, so "Last version" in the .ini editor undoes this
    public static int SwapId(Mod m, uint a, uint b) {
        Ready();
        int n = 0;
        foreach (var f in m.Inis) {
            var t = File.ReadAllText(f, Encoding.Latin1);
            var u = Regex.Replace(t, @"(?im)^(\s*hash\s*=\s*)" + a.ToString("x8") + @"\b", q => { n++; return q.Groups[1].Value + b.ToString("x8"); });
            if (u == t)
                continue;
            SafeFile.Write(IniText.NewCopy(m, f), Encoding.Latin1.GetBytes(t));
            SafeFile.Write(f, Encoding.Latin1.GetBytes(u));
        }
        return n;
    }
}

public static class Folders {
    // point the loader at another mods folder; an empty one gets a copy of the current setup first
    public static void UseMods(Settings s, string d) {
        Game.NeedClosed();
        d = Path.GetFullPath(d).TrimEnd('\\');
        if (d.Equals(s.ModsDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return;
        if (d.StartsWith(s.ModsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Pick a folder outside the current mods folder.");
        if (!LoaderIni.HasDir(s.Win64r))
            throw new Exception("wwm_dx12.ini has no mods_dir line.");
        if (!File.Exists(Path.Combine(d, "d3dx.ini"))) {
            if (Directory.Exists(d) && Directory.EnumerateFileSystemEntries(d).Any())
                throw new Exception("That folder isn't empty and isn't a mods folder. Pick an empty one.");
            if (!Directory.Exists(s.ModsDir))
                throw new Exception("Your current mods folder is missing, so there's nothing to copy. Restore a backup first, or pick a folder that already has your mods.");
            Fill(s.ModsDir, d);
        }
        LoaderIni.SetModsDir(s.Win64r, d);
        s.ModsDir = d;
        s.Save();
    }

    // copies a mods folder into an empty one. d3dx.ini comes last, because it's what makes a folder count as a mods folder
    static void Fill(string from, string d) {
        bool made = !Directory.Exists(d);
        var part = Path.Combine(d, "copy.part");
        var there = new List<string>();
        try {
            Mods.CopyDir(from, part);
            foreach (var x in Directory.GetFileSystemEntries(part).OrderBy(x => Path.GetFileName(x).Equals("d3dx.ini", StringComparison.OrdinalIgnoreCase))) {
                var to = Path.Combine(d, Path.GetFileName(x));
                Directory.Move(x, to);
                there.Add(to);
            }
            Directory.Delete(part);
        } catch {
            foreach (var x in there)
                if (Directory.Exists(x))
                    SafeFile.Remove(x);
                else
                    SafeFile.Quietly("remove " + x, () => File.Delete(x));
            SafeFile.Remove(part);
            if (made && Directory.Exists(d))
                SafeFile.Quietly("remove " + d, () => Directory.Delete(d));
            throw;
        }
    }
}

public static class Backups {
    static readonly string[] GameFiles = { "dxgi.dll", "dxgi.dll.off", "wwm_dx12.ini" };

    public static string Make(Settings s, string why) {
        var to = Mods.Unique(Path.Combine(s.Backup, DateTime.Now.ToString("yyyy-MM-dd HH.mm") + " " + why));
        if ((s.Backup.TrimEnd('\\') + "\\").StartsWith(s.ModsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            throw new Exception("The backups folder can't be inside the mods folder.");
        if (!Directory.Exists(s.ModsDir))
            throw new Exception("The mods folder is missing, so there's nothing to back up.");
        var part = Mods.Unique(to + ".part");
        try {
            Mods.CopyDir(s.ModsDir, Path.Combine(part, "mods"));
            Directory.CreateDirectory(Path.Combine(part, "game"));
            foreach (var f in GameFiles) {
                var p = Path.Combine(s.Win64r, f);
                if (File.Exists(p))
                    File.Copy(p, Path.Combine(part, "game", f));
            }
            Directory.Move(part, to);
            return to;
        } catch {
            SafeFile.Remove(part);
            throw;
        }
    }

    public static List<string> List(Settings s) => Directory.Exists(s.Backup)
        ? Directory.GetDirectories(s.Backup).Where(d => !d.EndsWith(".part") && File.Exists(Path.Combine(d, "mods", "d3dx.ini"))).OrderByDescending(x => x).ToList()
        : new();

    // all of it or nothing: when a step fails, the mods and the game's files go back to how they were
    public static void Restore(Settings s, string b) {
        Game.NeedClosed();
        if (!File.Exists(Path.Combine(b, "mods", "d3dx.ini")))
            throw new Exception("That backup is incomplete, so nothing was changed.");
        if (s.ModsDir == "")
            throw new Exception("The game folder isn't set, so there's nowhere to restore to. In Tools, click Game to pick it.");
        bool had = Directory.Exists(s.ModsDir);
        if (had)
            Make(s, "before restore");
        var before = GameFiles.Select(f => Path.Combine(s.Win64r, f)).ToDictionary(p => p, p => File.Exists(p) ? File.ReadAllBytes(p) : null);
        var old = Mods.Unique(s.ModsDir.TrimEnd('\\') + ".old");
        if (had)
            Directory.Move(s.ModsDir, old);
        try {
            Mods.CopyDir(Path.Combine(b, "mods"), s.ModsDir);
            PutGameFiles(s, b);
        } catch {
            foreach (var (p, was) in before)
                SafeFile.Quietly("put back " + p, () => PutBack(p, was));
            if (Directory.Exists(s.ModsDir))
                Mods.Delete(s.ModsDir);
            if (had)
                Directory.Move(old, s.ModsDir);
            throw;
        }
        if (had)
            SafeFile.Remove(old);
    }

    static void PutBack(string p, byte[] was) {
        if (was == null)
            File.Delete(p);
        else if (!File.Exists(p) || !File.ReadAllBytes(p).AsSpan().SequenceEqual(was))
            SafeFile.Write(p, was);
    }

    static void PutGameFiles(Settings s, string b) {
        bool Ours(string f) => f.StartsWith("dxgi") && Game.IsLoader(Path.Combine(b, "game", f));
        bool loader = GameFiles.Any(Ours);   // another loader in an old backup stays there
        foreach (var f in GameFiles) {
            var p = Path.Combine(s.Win64r, f);
            var q = Path.Combine(b, "game", f);
            if (File.Exists(q) && (Ours(f) || !f.StartsWith("dxgi")))
                File.Copy(q, p, true);
            else if (loader && f.StartsWith("dxgi") && File.Exists(p))
                File.Delete(p);
        }
        if (File.Exists(Path.Combine(s.Win64r, "wwm_dx12.ini")))
            LoaderIni.SetModsDir(s.Win64r, s.ModsDir);
    }
}

public class Row {
    public int I;
    public uint Ib, Known, Count, Frame, Flag;
    public ulong Ps;
}

public class Mesh {
    public uint Ib;
    public bool Known;
    public uint Indices;
    public List<Row> Rows = new();
    public string Id => Ib.ToString("x8");
}

public sealed class Hunter : IDisposable {
    const int H = 632, R = 48, N = 8192;
    readonly MemoryMappedFile f;
    readonly MemoryMappedViewAccessor v;
    readonly System.Threading.Timer beat;
    volatile bool on;

    public Hunter(string name = null) {
        name ??= Environment.GetEnvironmentVariable("WWMTOOL_TEST_MEMORY") ?? @"Local\WwmHuntV1";
        f = MemoryMappedFile.CreateOrOpen(name, H + R * N);
        v = f.CreateViewAccessor();
        beat = new(_ => { if (on) v.Write(12, (uint)Environment.TickCount); }, null, 0, 250);
    }

    uint G(int o) => v.ReadUInt32(o);
    public bool Connected => G(0) == 0x544E5548 && unchecked((uint)Environment.TickCount - G(16)) < 3000;

    public bool Full => G(28) > 0;

    public bool CanReload => Connected && G(4) >= 2;
    public bool CanPreview => Connected && G(4) >= 4;

    public void Want(HashSet<uint> ids) {

        if (!CanPreview)
            return;
        SetFlags(r => (r.Flag & 5) | (ids.Contains(r.Ib) && r.Ps != 0 ? 2u : 0u));
    }

    public async Task<bool> Reload() {
        if (!CanReload)
            return false;
        uint q = G(568) + 1;
        v.Write(568, q);
        for (int i = 0; i < 40; i++) {
            await Task.Delay(50);
            if (G(572) == q)
                return true;
        }
        return false;
    }

    public void Start() {
        v.Write(8, 0u);
        Thread.Sleep(120);
        var z = new byte[R * N];
        v.WriteArray(H, z, 0, z.Length);
        v.Write(24, 0u);
        v.Write(28, 0u);
        v.Write(12, (uint)Environment.TickCount);
        on = true;
        v.Write(8, 1u);
    }

    public void Stop() {
        Blink(_ => false);
        on = false;
        v.Write(8, 0u);
    }

    public List<Row> Rows() {
        var b = new byte[R * N];
        v.ReadArray(H, b, 0, b.Length);
        var l = new List<Row>();
        for (int i = 0; i < N; i++) {
            var s = b.AsSpan(i * R, R);
            if (BitConverter.ToInt32(s) != 2)
                continue;
            l.Add(new Row {
                I = i, Ib = BitConverter.ToUInt32(s[4..]), Known = BitConverter.ToUInt32(s[8..]), Count = BitConverter.ToUInt32(s[12..]),
                Ps = BitConverter.ToUInt64(s[24..]), Frame = BitConverter.ToUInt32(s[40..]), Flag = BitConverter.ToUInt32(s[44..])
            });
        }
        return l;
    }

    public uint Frame => G(20);

    public List<Mesh> Meshes(bool nowOnly) {
        uint fr = Frame;
        return Rows().Where(r => !nowOnly || unchecked(fr - r.Frame) < 30).GroupBy(r => r.Ib)
            .Select(g => new Mesh { Ib = g.Key, Known = g.Any(r => r.Known != 0), Indices = g.Max(r => r.Count), Rows = g.ToList() }).ToList();
    }

    void SetFlags(Func<Row, uint> flag) {
        foreach (var r in Rows()) {
            uint w = flag(r);
            if (w != r.Flag)
                v.Write(H + R * r.I + 44, w);
        }
    }

    public void Blink(Func<uint, bool> pick) => SetFlags(r => (pick(r.Ib) ? 1u : 0u) | (r.Flag & 6));
    // two things to ask for instead of one mesh: who wears what, and all the meshes marked with Together
    public const uint Who = 1, Many = 2;
    public bool CanPeople => Connected && G(4) >= 6;
    public void Together(HashSet<uint> ids) => SetFlags(r => (r.Flag & 3) | (ids.Contains(r.Ib) ? 4u : 0u));

    public async Task<int> Export(uint ib, string dir) {
        Directory.CreateDirectory(dir);
        var b = new byte[520];
        if (dir.Length > 259)
            throw new Exception("The path of the Textures or Library folder is too long for the game. Pick a shorter one in Tools.");
        Encoding.Unicode.GetBytes(dir).CopyTo(b, 0);
        v.WriteArray(48, b, 0, b.Length);
        v.Write(36, ib);
        uint s = G(32) + 1;
        v.Write(32, s);
        for (int i = 0; i < 600; i++) {
            await Task.Delay(100);
            if (G(40) == s)
                return (int)G(44);
            if (!Connected || !on)
                break;
        }
        return -1;
    }

    public void Dispose() {
        try {
            Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        beat.Dispose();
        v.Dispose();
        f.Dispose();
    }
}

public class Tex {
    public string Png, AlphaPng;
    public int Slot;
}

public static unsafe class Tex_ {
    public static string Hint(int t) =>
        t switch {
            0 => " (colour)",
            1 => " (material mix)",
            3 => " (bumps)",
            4 => " (skin profile)",
            5 => " (glow)",
            6 => " (fine detail)",
            7 => " (function map)",
            11 => " (makeup colour)",
            13 => " (makeup bumps)",
            _ => ""
        };

    // a picture as the loader writes it: 48 bytes about it, then the pixels as RGBA
    static bool IsTex(byte[] b, out int w, out int h) {
        w = h = 0;
        if (b.Length < 48 || Encoding.ASCII.GetString(b, 0, 7) != "WWMTEX1")
            return false;
        w = BitConverter.ToInt32(b, 8);
        h = BitConverter.ToInt32(b, 12);
        return w >= 1 && h >= 1 && b.Length == 48 + (long)w * h * 4;
    }

    static void Describe(string stem, string mesh, int slot, int w, int h, byte[] b) =>
        File.WriteAllText(stem + ".json",
            JsonSerializer.Serialize(new {
                mesh, slot, w, h, srgb = BitConverter.ToInt32(b, 44) != 0, fmt = BitConverter.ToInt32(b, 16)
            }));

    static bool HasAlpha(byte[] b, int start) {
        for (int i = start + 3; i < b.Length; i += 4)
            if (b[i] != 255)
                return true;
        return false;
    }

    // a copy in memory, so the file itself is never held open
    public static Bitmap Open(string f) {
        using var m = new MemoryStream(File.ReadAllBytes(f));
        using var i = new Bitmap(m);
        return new Bitmap(i);
    }

    public static List<Tex> Convert(string dir, string mesh = "", string to = null) {
        to ??= dir;
        Directory.CreateDirectory(to);
        var l = new List<Tex>();
        var seen = new HashSet<string>();
        foreach (var p in Directory.GetFiles(dir, "*.wwmtex").OrderBy(x => x)) {
            var b = File.ReadAllBytes(p);
            if (!IsTex(b, out int w, out int h))
                continue;
            int t = BitConverter.ToInt32(b, 20);
            var key = t + ":" + System.Convert.ToHexString(SHA256.HashData(b.AsSpan(48)));
            if (!seen.Add(key)) {
                File.Delete(p);
                continue;
            }
            var x = new Tex { Slot = t };
            int n = l.Count(q => q.Slot == t);
            var stem = Path.Combine(to, (mesh == "" ? "" : mesh + "_") + "t" + t.ToString("00") + (n > 0 ? "_" + (n + 1) : ""));
            x.Png = stem + ".png";
            bool alpha = HasAlpha(b, 48);
            Save(b, 48, w, h, x.Png, false);
            if (alpha) {
                x.AlphaPng = stem + "_alpha.png";
                Save(b, 48, w, h, x.AlphaPng, true);
            }
            Describe(stem, mesh, t, w, h, b);
            File.Delete(p);
            l.Add(x);
        }
        return l;
    }

    // the same, for the library: a picture that's already there is only pointed to, which also saves the time to write it
    public static int ConvertShared(string dir, string mesh, string shared, Action<string, string> link) {
        int n = 0;
        var seen = new HashSet<string>();
        var slots = new Dictionary<int, int>();
        foreach (var p in Directory.GetFiles(dir, "*.wwmtex").OrderBy(x => x)) {
            var b = File.ReadAllBytes(p);
            File.Delete(p);
            if (!IsTex(b, out int w, out int h))
                continue;
            int t = BitConverter.ToInt32(b, 20);
            var hash = w + "x" + h + "_" + System.Convert.ToHexString(SHA256.HashData(b.AsSpan(48)))[..32];
            if (!seen.Add(t + hash))
                continue;
            int k = slots[t] = slots.GetValueOrDefault(t) + 1;
            var stem = Path.Combine(dir, mesh + "_t" + t.ToString("00") + (k > 1 ? "_" + k : ""));
            string a = Path.Combine(shared, hash + ".png"), q = Path.Combine(shared, hash + "_alpha.png");
            bool alpha = HasAlpha(b, 48);
            void Once(string f, bool al) {
                if (File.Exists(f))
                    return;
                Save(b, 48, w, h, f + ".new", al);
                File.Move(f + ".new", f, true);
            }
            Once(a, false);
            link(a, stem + ".png");
            if (alpha) {
                Once(q, true);
                link(q, stem + "_alpha.png");
            }
            Describe(stem, mesh, t, w, h, b);
            n++;
        }
        return n;
    }

    // someone's own picture for a w x h slot: kept as it is when the shape matches, otherwise stretched to fit
    public static void Fit(string from, string png, int w, int h) {
        using var i = Picture(from);
        bool same = Math.Abs((double)i.Width / i.Height - (double)w / h) < .01 && i.Width <= 4096 && i.Height <= 4096;
        using var r = Resize(i, same ? i.Width : w, same ? i.Height : h);
        r.Save(png, ImageFormat.Png);
    }

    static void Save(byte[] b, int o, int w, int h, string p, bool alpha) {
        using var bm = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        var d = bm.LockBits(new(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        fixed (byte* s0 = b)
            for (int y = 0; y < h; y++) {
                byte* s = s0 + o + (long)y * w * 4, q = (byte*)d.Scan0 + (long)y * d.Stride;
                for (int x = 0; x < w; x++, s += 4, q += 3)
                    if (alpha)
                        q[0] = q[1] = q[2] = s[3];
                    else {
                        q[0] = s[2];
                        q[1] = s[1];
                        q[2] = s[0];
                    }
            }
        bm.UnlockBits(d);
        bm.Save(p, ImageFormat.Png);
    }

    static Bitmap Resize(Bitmap b, int w, int h) {
        var r = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(r);
        using var x = new ImageAttributes();
        x.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, x);
        return r;
    }

    static byte[] Read(string p, out int w, out int h, int tw = 0, int th = 0) {
        using var i0 = Picture(p);
        using var i = tw > 0 && (i0.Width != tw || i0.Height != th) ? Resize(i0, tw, th) : (Bitmap)i0.Clone();
        w = i.Width;
        h = i.Height;
        var r = new byte[w * h * 4];
        var d = i.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        fixed (byte* q0 = r)
            for (int y = 0; y < h; y++) {
                byte* s = (byte*)d.Scan0 + (long)y * d.Stride, q = q0 + (long)y * w * 4;
                for (int x = 0; x < w; x++, s += 4, q += 4) {
                    q[0] = s[2];
                    q[1] = s[1];
                    q[2] = s[0];
                    q[3] = s[3];
                }
            }
        i.UnlockBits(d);
        return r;
    }

    static Bitmap Picture(string p) {
        try {
            return new Bitmap(p);
        } catch (Exception e) when (e is ArgumentException or OutOfMemoryException or ExternalException) {
            throw new Exception(Path.GetFileName(p)
            + " can't be read as a picture. Save it again as a normal .png.");
        }
    }

    // PNG (plus the separate alpha picture, if the texture had one) → uncompressed DDS with a full mip chain
    public static void ToDds(string png, string alphaPng, bool srgb, string dds, bool ownAlpha = false) {
        var a = Read(png, out int w, out int h);
        if (alphaPng != null && File.Exists(alphaPng)) {
            var m = Read(alphaPng, out _, out _, w, h);
            for (int i = 0; i < a.Length; i += 4)
                a[i + 3] = m[i];
        } else if (!ownAlpha)
            for (int i = 3; i < a.Length; i += 4)
                a[i] = 255;
        SafeFile.Make(dds, to => WriteDds(to, a, w, h, srgb));
    }

    static void WriteDds(Stream to, byte[] a, int w, int h, bool srgb) {
        int mips = 1 + (int)Math.Floor(Math.Log2(Math.Max(w, h)));
        using var f = new BinaryWriter(to);
        f.Write(0x20534444);
        f.Write(124);
        f.Write(0x2100F);
        f.Write(h);
        f.Write(w);
        f.Write(w * 4);
        f.Write(0);
        f.Write(mips);
        f.Write(new byte[44]);
        f.Write(32);
        f.Write(4);
        f.Write(Encoding.ASCII.GetBytes("DX10"));
        f.Write(new byte[20]);
        f.Write(0x401008);
        f.Write(new byte[16]);
        f.Write(srgb ? 29 : 28);
        f.Write(3);
        f.Write(0);
        f.Write(1);
        f.Write(0);
        for (int k = 0; ; k++) {
            f.Write(a);
            if (k == mips - 1)
                break;
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
            var c = new byte[nw * nh * 4];
            int ow = w, oh = h;
            var src = a;
            Parallel.For(0, nh,
                y => {
                    for (int x = 0; x < nw; x++)
                        for (int q = 0; q < 4; q++) {
                            int x0 = Math.Min(2 * x, ow - 1), x1 = Math.Min(2 * x + 1, ow - 1),
                        y0 = Math.Min(2 * y, oh - 1),
                        y1 = Math.Min(2 * y + 1,
                            oh - 1);
                            c[(y * nw + x) * 4
                                + q] = (byte)((src[(y0 * ow + x0) * 4 + q] + src[(y0 * ow + x1) * 4 + q] + src[(y1 * ow + x0) * 4 + q] + src[(y1 * ow + x1) * 4 + q]
                                + 2) / 4);
                        }
                });
            a = c;
            w = nw;
            h = nh;
        }
    }

    // one mod from edited pictures, an edited shape, or both; it can cover several meshes
    public static string MakeMod(Settings s, string name, string group, uint ib, IEnumerable<string> pngs, string setDir = null, string glb = null,
        List<string> notes = null) {
        Mods.Ready();
        var hide = Hiding.Load(setDir).ToDictionary(x => System.Convert.ToUInt32(x.Key, 16), x => x.Value);
        name = Mods.Clean(name);
        var id = Mods.Id(name);
        var tmp = Directory.CreateTempSubdirectory("wwmmake").FullName;
        var src = Path.Combine(tmp, name);
        Directory.CreateDirectory(src);
        try {
            var by = new SortedDictionary<uint, SortedDictionary<int, (string png, bool srgb)>>();
            foreach (var p in pngs) {
                using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(p, ".json")));
                var e = j.RootElement;
                uint m = e.TryGetProperty("mesh", out var q) && q.GetString() is { Length: 8 } h ? System.Convert.ToUInt32(h, 16) : ib;
                int t = e.GetProperty("slot").GetInt32();
                if (m == 0)
                    throw new Exception(Path.GetFileName(p) + " doesn't say which mesh it belongs to. Get the thing again in step 1.");
                if (!by.TryGetValue(m, out var d))
                    by[m] = d = new();
                if (!d.TryAdd(t, (p, e.GetProperty("srgb").GetBoolean())))
                    throw new Exception("Two pictures are for slot t" + t + " of " + s.Label(m) + ". Pick one of them.");
            }
            var shape = new Dictionary<uint, (GameMesh m, GameMesh.Edited e)>();
            if (glb != null)
                foreach (var (m, e) in Shapes.Changed(setDir, glb)) {
                    var k = System.Convert.ToUInt32(m.Id, 16);
                    shape[k] = (m, e);
                    if (!by.ContainsKey(k))
                        by[k] = new();
                }
            if (shape.Keys.FirstOrDefault(hide.ContainsKey) is not 0 and var both)
                throw new Exception(s.Label(both) + " has an edited shape and hidden parts. Delete those parts in Blender instead, or untick the edited shape.");
            foreach (var k in hide.Keys)
                by.TryAdd(k, new());
            if (by.Count == 0)
                throw new Exception(glb != null ? "The edited shape is the same as the original, so there's nothing to change yet."
                    : "Tick the pictures you changed, or use an edited shape.");
            Hiding.Free(s, by.Keys);
            var ini = new StringBuilder("; made with Windseal\n");
            var res = new StringBuilder();
            foreach (var (m, d) in by) {
                var x = by.Count == 1 ? id : id + "_" + m.ToString("x8");
                ini.Append("\n" + (s.Names.TryGetValue(m.ToString("x8"), out var n) ? "; " + n + "\n" : "") + "[TextureOverride_" + x + "]\nhash = "
                    + m.ToString("x8") + "\n");
                var tex = new StringBuilder();
                foreach (var (t, (p, srgb)) in d) {
                    var f = (by.Count == 1 ? "" : m.ToString("x8") + "_") + "t" + t.ToString("00") + ".dds";
                    ToDds(p, p[..^4] + "_alpha.png", srgb, Path.Combine(src, f));
                    tex.Append("ps-t" + t + " = Resource_" + x + "_t" + t + "\n");
                    res.Append("\n[Resource_" + x + "_t" + t + "]\nfilename = " + f + "\n");
                }
                if (shape.TryGetValue(m, out var sh)) {
                    var (over, rs, nt) = sh.m.Build(sh.e, src, x);
                    ini.Append(over.Replace("@TEX@", tex.ToString()));
                    res.Append(rs);
                    notes?.AddRange(nt);
                } else if (hide.TryGetValue(m, out var gone)) {
                    var (over, rs) = Hiding.Build(Hiding.Split(Shapes.Load(setDir).First(q => q.Id == m.ToString("x8"))), gone, tex.ToString(), src, x);
                    ini.Append(over);
                    res.Append(rs);
                } else
                    ini.Append(tex);
            }
            IniText.Write(Path.Combine(src, id + ".ini"), ini.ToString() + res);
            Mods.Install(s, src, group);
            return name;
        } finally { SafeFile.Remove(tmp); }
    }

    public static Bitmap Small(string f) {
        var b = File.ReadAllBytes(f);
        if (!IsTex(b, out int w, out int h))
            return null;
        var p = Path.GetTempFileName();
        try {
            Save(b, 48, w, h, p, false);
            return Open(p);
        } finally { File.Delete(p); }
    }

    // a picture that can't be read is left out and reported
    public static string OpenMod(Settings s, Mod m, List<string> left = null) {
        var l = Directory.GetFiles(m.Dir, "*.dds", SearchOption.AllDirectories);
        if (l.Length == 0)
            throw new Exception("This mod has no .dds pictures.");
        var d = Mods.Unique(Path.Combine(s.Textures, m.Name + " (mod)"));
        Directory.CreateDirectory(d);
        int k = 0, n = 0;
        string why = "";
        foreach (var f in l.OrderBy(x => x))
            try {
                DdsToPng(f,
                    Path.Combine(d,
                        Path.GetFileNameWithoutExtension(f)
                            + (l.Count(x => Path.GetFileName(x).Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase)) > 1 ? "_" + ++k : "") + ".png"),
                    f);
                n++;
            } catch (Exception e) { why = e.Message; left?.Add(Path.GetFileName(f)); }
        if (n == 0) {
            Mods.Delete(d);
            throw new Exception(why);
        }
        return d;
    }

    public static void DdsToPng(string f, string png, string file) {
        var b = Dds.Read(f, out int w, out int h, out bool srgb);
        bool alpha = HasAlpha(b, 0);
        if (alpha && File.Exists(png[..^4] + "_alpha.png"))
            throw new Exception(Path.GetFileName(png)[..^4] + "_alpha.png already exists. Move it away first.");
        Save(b, 0, w, h, png, false);
        if (alpha)
            Save(b, 0, w, h, png[..^4] + "_alpha.png", true);
        if (file != null)
            File.WriteAllText(Path.ChangeExtension(png, ".json"), JsonSerializer.Serialize(new {
                file, w, h, srgb
            }));
    }

    // where a mod's picture is now: the mod may have been turned on or off, or the whole mods folder moved, since it was opened
    static string Home(Settings s, string f) {
        var root = Mods.Root(s).TrimEnd('\\') + "\\";
        if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) {
            int at = f.LastIndexOf("\\Mods\\", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                return null;
            f = root + f[(at + 6)..];
        }
        if (File.Exists(f))
            return f;
        var seg = f[root.Length..].Split('\\');
        for (int i = 0; i < seg.Length - 1; i++) {
            var q = (string[])seg.Clone();
            q[i] = Mods.Bare(q[i]) != q[i] ? Mods.Bare(q[i]) : "DISABLED_" + q[i];
            var p = root + string.Join("\\", q);
            if (File.Exists(p))
                return p;
        }
        return null;
    }

    // write edited pictures back into their mod; the first original of each file is kept in the backups folder
    public static int SaveBack(Settings s, IEnumerable<string> pngs) {
        Mods.Ready();
        int n = 0;
        foreach (var p in pngs) {
            using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(p, ".json")));
            var f = j.RootElement.GetProperty("file").GetString();
            f = Home(s, f) ?? throw new Exception(Path.GetFileName(f) + " isn't in its mod any more. Open the mod's pictures again.");
            KeepOriginal(s, f);
            ToDds(p, p[..^4] + "_alpha.png", j.RootElement.GetProperty("srgb").GetBoolean(), f);
            n++;
        }
        return n;
    }

    // a mod's picture as it was before the first change, in the backups folder. every = also when it was changed before, under a new name
    public static void KeepOriginal(Settings s, string f, bool every = false) {
        var keep = Path.Combine(s.Backup, "Original pictures", string.Join("\\", Path.GetRelativePath(Mods.Root(s), f).Split('\\').Select(Mods.Bare)));
        if (File.Exists(keep)) {
            if (!every || File.ReadAllBytes(keep).AsSpan().SequenceEqual(File.ReadAllBytes(f)))
                return;
            keep = Path.ChangeExtension(keep, null) + DateTime.Now.ToString(" yyyyMMdd-HHmmss-fff") + Path.GetExtension(keep);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(keep));
        File.Copy(f, keep);
    }
}

// reads any .dds the graphics card understands (BC7 included) by letting it draw the picture
public static unsafe class Dds {
    [DllImport("d3d11")]
    static extern int D3D11CreateDevice(nint ad, int type, nint sw, uint flags, int* fl, uint nfl, uint sdk, out nint dev, out int got,
        out nint ctx);

    static readonly byte[] VS = { 68, 88, 66, 67, 74, 169, 159, 151, 54, 220, 19, 224, 235, 31, 234, 183, 192, 170, 154, 77, 1, 0, 0, 0, 124, 2, 0, 0, 5, 0, 0, 0,
        52, 0, 0, 0, 160, 0, 0, 0, 212, 0, 0, 0, 8, 1, 0, 0, 224, 1, 0, 0, 82, 68, 69, 70, 100, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 60, 0, 0, 0, 0, 5, 254,
        255, 0, 1, 0, 0, 60, 0, 0, 0, 82, 68, 49, 49, 60, 0, 0, 0, 24, 0, 0, 0, 32, 0, 0, 0, 40, 0, 0, 0, 36, 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0, 77, 105, 99, 114,
        111, 115, 111, 102, 116, 32, 40, 82, 41, 32, 72, 76, 83, 76, 32, 83, 104, 97, 100, 101, 114, 32, 67, 111, 109, 112, 105, 108, 101, 114, 32, 49, 48, 46, 49,
        0, 73, 83, 71, 78, 44, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 6, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 0, 83, 86, 95, 86, 101, 114,
        116, 101, 120, 73, 68, 0, 79, 83, 71, 78, 44, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 15, 0, 0, 0, 83,
        86, 95, 80, 111, 115, 105, 116, 105, 111, 110, 0, 83, 72, 69, 88, 208, 0, 0, 0, 80, 0, 1, 0, 52, 0, 0, 0, 106, 8, 0, 1, 96, 0, 0, 4, 18, 16, 16, 0, 0, 0, 0,
        0, 6, 0, 0, 0, 103, 0, 0, 4, 242, 32, 16, 0, 0, 0, 0, 0, 1, 0, 0, 0, 104, 0, 0, 2, 1, 0, 0, 0, 32, 0, 0, 10, 50, 0, 16, 0, 0, 0, 0, 0, 6, 16, 16, 0, 0, 0,
        0, 0, 2, 64, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 55, 0, 0, 15, 50, 0, 16, 0, 0, 0, 0, 0, 70, 0, 16, 0, 0, 0, 0, 0, 2, 64, 0, 0, 3, 0, 0,
        0, 253, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 2, 64, 0, 0, 255, 255, 255, 255, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 43, 0, 0, 5, 50, 32, 16, 0, 0, 0, 0, 0,
        70, 0, 16, 0, 0, 0, 0, 0, 54, 0, 0, 8, 194, 32, 16, 0, 0, 0, 0, 0, 2, 64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 128, 63, 62, 0, 0, 1, 83, 84, 65,
        84, 148, 0, 0, 0, 5, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        PS = { 68, 88, 66, 67, 82, 241, 73, 29, 123, 187, 47, 170, 90, 15, 45, 119, 90, 136, 220, 182, 1, 0, 0, 0, 108, 2, 0, 0, 5, 0, 0, 0, 52, 0, 0, 0, 196, 0, 0,
            0, 248, 0, 0, 0, 44, 1, 0, 0, 208, 1, 0, 0, 82, 68, 69, 70, 136, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 60, 0, 0, 0, 0, 5, 255, 255, 0, 1, 0, 0,
            94, 0, 0, 0, 82, 68, 49, 49, 60, 0, 0, 0, 24, 0, 0, 0, 32, 0, 0, 0, 40, 0, 0, 0, 36, 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0, 92, 0, 0, 0, 2, 0, 0, 0, 5, 0, 0,
            0, 4, 0, 0, 0, 255, 255, 255, 255, 0, 0, 0, 0, 1, 0, 0, 0, 13, 0, 0, 0, 116, 0, 77, 105, 99, 114, 111, 115, 111, 102, 116, 32, 40, 82, 41, 32, 72, 76,
            83, 76, 32, 83, 104, 97, 100, 101, 114, 32, 67, 111, 109, 112, 105, 108, 101, 114, 32, 49, 48, 46, 49, 0, 171, 171, 73, 83, 71, 78, 44, 0, 0, 0, 1, 0,
            0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 15, 3, 0, 0, 83, 86, 95, 80, 111, 115, 105, 116, 105, 111, 110, 0, 79,
            83, 71, 78, 44, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 32, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 15, 0, 0, 0, 83, 86, 95, 84, 97, 114, 103,
            101, 116, 0, 171, 171, 83, 72, 69, 88, 156, 0, 0, 0, 80, 0, 0, 0, 39, 0, 0, 0, 106, 8, 0, 1, 88, 24, 0, 4, 0, 112, 16, 0, 0, 0, 0, 0, 85, 85, 0, 0, 100,
            32, 0, 4, 50, 16, 16, 0, 0, 0, 0, 0, 1, 0, 0, 0, 101, 0, 0, 3, 242, 32, 16, 0, 0, 0, 0, 0, 104, 0, 0, 2, 1, 0, 0, 0, 27, 0, 0, 5, 50, 0, 16, 0, 0, 0, 0,
            0, 70, 16, 16, 0, 0, 0, 0, 0, 54, 0, 0, 8, 194, 0, 16, 0, 0, 0, 0, 0, 2, 64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 45, 0, 0, 137, 194,
            0, 0, 128, 67, 85, 21, 0, 242, 32, 16, 0, 0, 0, 0, 0, 70, 14, 16, 0, 0, 0, 0, 0, 70, 126, 16, 0, 0, 0, 0, 0, 62, 0, 0, 1, 83, 84, 65, 84, 148, 0, 0, 0,
            4, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    [StructLayout(LayoutKind.Sequential)]
    struct T2 {
        public uint W, H, Mips, Arr;
        public int Fmt;
        public uint Count, Quality;
        public int Usage;
        public uint Bind, Cpu, Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Sub {
        public nint P;
        public uint Row, Depth;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Vp {
        public float X, Y, W, H, A, B;
    }

    static nint V(nint o, int i) => ((nint*)*(nint*)o)[i];

    static void Ok(int hr, string what) {

        if (hr < 0)
            throw new Exception("The graphics card couldn't read this picture (" + what + ").");
    }

    static void Rel(nint o) {
        if (o != 0)
            ((delegate* unmanaged<nint, uint>)V(o, 2))(o);
    }

    public static byte[] Read(string f, out int w, out int h, out bool srgb) {
        var b = File.ReadAllBytes(f);
        if (b.Length < 128 || BitConverter.ToUInt32(b) != 0x20534444)
            throw new Exception(Path.GetFileName(f) + " isn't a DDS picture.");
        h = BitConverter.ToInt32(b, 12);
        w = BitConverter.ToInt32(b, 16);
        if (w < 1 || h < 1 || w > 16384 || h > 16384)
            throw new Exception(Path.GetFileName(f) + " has an odd size.");
        int o = 128, fmt;
        uint pf = BitConverter.ToUInt32(b, 80);
        var cc = Encoding.ASCII.GetString(b, 84, 4);
        if ((pf & 4) != 0) {
            if (cc == "DX10") {
                fmt = BitConverter.ToInt32(b, 128);
                o = 148;
            } else
                fmt = cc switch {
                    "DXT1" => 71,
                    "DXT2" or "DXT3" => 74,
                    "DXT4" or "DXT5" => 77,
                    "ATI1" or "BC4U" => 80,
                    "ATI2" or "BC5U" => 83,
                    _ => throw new Exception("This DDS type (" + cc + ") isn't supported.")
                };
        } else if (BitConverter.ToInt32(b, 88) == 32)
            fmt = BitConverter.ToUInt32(b, 92) == 0xff ? 28 : 87;
        else
            throw new Exception("This DDS type isn't supported.");
        bool bc = fmt is >= 70 and <= 84 or >= 94 and <= 99;
        int bs = fmt is >= 70 and <= 72 or >= 79 and <= 81 ? 8 : 16;
        int row = bc ? Math.Max(1, (w + 3) / 4) * bs : w * (fmt is 10 or 11 or 13 ? 8 : fmt is 61 or 63 ? 1 : fmt is 49 or 51 ? 2 : 4);
        long need = (long)row * (bc ? Math.Max(1, (h + 3) / 4) : h);
        if (b.Length < o + need)
            throw new Exception(Path.GetFileName(f) + " is cut short.");
        srgb = fmt is 29 or 72 or 75 or 78 or 91 or 93 or 99;
        int rf = srgb ? 29 : 28;
        nint dev = 0, ctx = 0, t = 0, srv = 0, rt = 0, rtv = 0, st = 0, vs = 0, ps = 0;
        // block formats need sizes in fours; a few tiny textures break that rule, so pad and crop
        int pw = bc ? (w + 3) & ~3 : w, ph = bc ? (h + 3) & ~3 : h;
        try {
            int hr = D3D11CreateDevice(0, 1, 0, 0, null, 0, 7, out dev, out _, out ctx);
            if (hr < 0)
                Ok(D3D11CreateDevice(0, 5, 0, 0, null, 0, 7, out dev, out _, out ctx), "start");
            fixed (byte* pb = b, pv = VS, pp = PS) {
                var d = new T2 { W = (uint)pw, H = (uint)ph, Mips = 1, Arr = 1, Fmt = fmt, Count = 1, Usage = 1, Bind = 8 };
                var sd = new Sub { P = (nint)(pb + o), Row = (uint)row };
                var mk = (delegate* unmanaged<nint, T2*, Sub*, nint*, int>)V(dev, 5);
                Ok(mk(dev, &d, &sd, &t), "format " + fmt);
                Ok(((delegate* unmanaged<nint, nint, void*, nint*, int>)V(dev, 7))(dev, t, null, &srv), "view");
                var r = d;
                r.Fmt = rf;
                r.Usage = 0;
                r.Bind = 32;
                Ok(mk(dev, &r, null, &rt), "target");
                Ok(((delegate* unmanaged<nint, nint, void*, nint*, int>)V(dev, 9))(dev, rt, null, &rtv), "target view");
                r.Bind = 0;
                r.Usage = 3;
                r.Cpu = 0x20000;
                Ok(mk(dev, &r, null, &st), "copy");
                Ok(((delegate* unmanaged<nint, void*, nint, nint, nint*, int>)V(dev, 12))(dev, pv, VS.Length, 0, &vs), "shader");
                Ok(((delegate* unmanaged<nint, void*, nint, nint, nint*, int>)V(dev, 15))(dev, pp, PS.Length, 0, &ps), "shader");
                var vp = new Vp { W = pw, H = ph, B = 1 };
                ((delegate* unmanaged<nint, uint, nint*, nint, void>)V(ctx, 33))(ctx, 1, &rtv, 0);
                ((delegate* unmanaged<nint, uint, Vp*, void>)V(ctx, 44))(ctx, 1, &vp);
                ((delegate* unmanaged<nint, int, void>)V(ctx, 24))(ctx, 4);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)V(ctx, 11))(ctx, vs, 0, 0);
                ((delegate* unmanaged<nint, nint, nint, uint, void>)V(ctx, 9))(ctx, ps, 0, 0);
                ((delegate* unmanaged<nint, uint, uint, nint*, void>)V(ctx, 8))(ctx, 0, 1, &srv);
                ((delegate* unmanaged<nint, uint, uint, void>)V(ctx, 13))(ctx, 3, 0);
                ((delegate* unmanaged<nint, nint, nint, void>)V(ctx, 47))(ctx, st, rt);
                Sub m;
                Ok(((delegate* unmanaged<nint, nint, uint, int, uint, Sub*, int>)V(ctx, 14))(ctx, st, 0, 1, 0, &m), "read");
                var x = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    Marshal.Copy(m.P + (nint)((long)y * m.Row), x, y * w * 4, w * 4);
                ((delegate* unmanaged<nint, nint, uint, void>)V(ctx, 15))(ctx, st, 0);
                return x;
            }
        } finally { foreach (var q in new[] { ps, vs, st, rtv, rt, srv, t, ctx, dev }) Rel(q); }
    }
}

// "Is it blinking?" – halves the candidates each time
public class Finder {
    public List<uint> Left;
    List<uint> half;

    public Finder(IEnumerable<uint> all) {

        Left = all.Distinct().ToList();
        Next();
    }

    public IReadOnlyList<uint> Half => half;
    public bool Done => Left.Count <= 1;

    void Next() => half = Left.Take((Left.Count + 1) / 2).ToList();

    public void Answer(bool yes) {

        var h = half.ToHashSet();
        Left = yes ? half : Left.Where(x => !h.Contains(x)).ToList();
        Next();
    }

    public int StepsLeft => (int)Math.Ceiling(Math.Log2(Math.Max(1, Left.Count)));
}

// the shape side of a set: <set>\shape\<id>.wwmmesh as the game had it, <set>\shape.glb for Blender, <set>\edited shape.glb coming back
public static class Shapes {
    public const string PartName = @"([0-9a-f]{8})_part([0-9]{1,6})(?![0-9])";   // what the parts of a mesh are called in Blender
    public static string Out(string set) => Path.Combine(set, "shape.glb");

    public static string Back(string set) => Path.Combine(set, "edited shape.glb");

    static string Raw(string set) => Path.Combine(set, "shape");

    public static List<GameMesh> Load(string set) => !Directory.Exists(Raw(set)) ? new()
        : Directory.GetFiles(Raw(set), "*.wwmmesh").OrderBy(x => x).Select(f => GameMesh.Load(f, Path.GetFileNameWithoutExtension(f))).ToList();

    public static void Keep(string set, string part, string id) {
        var f = Path.Combine(part, "mesh.wwmmesh");
        if (!File.Exists(f))
            return;
        Directory.CreateDirectory(Raw(set));
        File.Move(f, Path.Combine(Raw(set), id + ".wwmmesh"), true);
    }

    public static int Write(Settings s, string set) {
        var l = new List<(GameMesh, string, string)>();
        foreach (var m in Load(set)) {
            var p = Path.Combine(set, m.Id + "_t00.png");
            l.Add((m, s.Label(Convert.ToUInt32(m.Id, 16)), File.Exists(p) ? p : null));
        }
        if (l.Count > 0)
            GameMesh.ToGlb(Out(set), l);
        return l.Count;
    }

    public static List<(GameMesh m, GameMesh.Edited e)> Changed(string set, string glb) {
        var mine = Load(set).ToDictionary(m => m.Id);
        var r = new List<(GameMesh, GameMesh.Edited)>();
        foreach (var e in GameMesh.ReadGlb(glb)) {
            if (!mine.TryGetValue(e.Id, out var m))
                throw new Exception("The file has mesh " + e.Id + ", which isn't in this set. Pick the set it came from in the list.");
            if (!m.SameAs(e))
                r.Add((m, e));
        }
        return r;
    }

    // a dry run, so problems show up before anything is made
    public static (int changed, List<string> notes) Try(string set, string glb) {
        var n = new List<string>();
        var c = Changed(set, glb);
        var t = Directory.CreateTempSubdirectory("wwmtry").FullName;
        try {
            foreach (var (m, e) in c)
                n.AddRange(m.Build(e, t, "x").notes);
        } finally { Directory.Delete(t, true); }
        return (c.Count, n);
    }

    public static string FindBlender(Settings s) {
        if (s.Blender != "" && File.Exists(s.Blender))
            return s.Blender;
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
        return Directory.Exists(d) ? Directory.GetFiles(d, "blender.exe", SearchOption.AllDirectories).OrderByDescending(x => x).FirstOrDefault() : null;
    }

    public static string Script(string set) {
        string Q(string p) => "'" + p.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
        var src = File.Exists(Back(set)) ? Back(set) : Out(set);
        return """
import array, bpy, os, re, shutil
OUT = @OUT@
SRC = @SRC@
# swap a part for the person's own model: it takes the part's ID, and the tool gives its points the nearest original bones
def picture_of(objs):
    for a in objs:
        for mat in a.data.materials:
            if not mat or not mat.use_nodes: continue
            shader = next((x for x in mat.node_tree.nodes if x.type == 'BSDF_PRINCIPLED'), None)
            links = shader.inputs['Base Color'].links if shader else []
            if links and links[0].from_node.type == 'TEX_IMAGE' and links[0].from_node.image and links[0].from_node.image.size[0]: return links[0].from_node.image
    return None
class WWM_OT_mine(bpy.types.Operator):
    bl_idname = 'wwm.mine'; bl_label = 'Swap in my model'; bl_description = 'Replace this part with the model you have selected'; bl_options = {'UNDO'}
    part: bpy.props.StringProperty()
    weights_from: bpy.props.EnumProperty(name='Weights', items=[('KEEP', 'Keep my weights', 'Use the weighting your model already has on the original bone names'), ('COPY', 'Copy from original', 'Each point takes the bones of the nearest original point')])
    def mine_and_target(self, context):
        return bpy.data.objects.get(self.part), [a for a in context.selected_objects if a.type == 'MESH' and not part_id(a)]
    def invoke(self, context, event):
        target, mine = self.mine_and_target(context)
        if not target or not mine: return self.execute(context)
        self.weights_from = 'KEEP' if self.weighted(target, mine) else 'COPY'
        return context.window_manager.invoke_props_dialog(self, width=360)
    def weighted(self, target, mine):
        names = {g.name for g in target.vertex_groups}
        return sum(1 for a in mine for v in a.data.vertices if any(g.weight > 0 and a.vertex_groups[g.group].name in names for g in v.groups))
    def draw(self, context):
        target, mine = self.mine_and_target(context); c = self.layout.column()
        if not target or not mine: return
        total = sum(len(a.data.vertices) for a in mine); have = self.weighted(target, mine)
        c.label(text='%d of %d points are weighted to the original bones' % (have, total)); c.prop(self, 'weights_from', expand=True)
        if self.weights_from == 'KEEP' and have < total: c.label(text='The rest are copied from the original')
    def execute(self, context):
        import bmesh
        if context.object and context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
        target, mine = self.mine_and_target(context)
        if not target or not mine:
            self.report({'ERROR'}, 'Click your own model first, then press the button'); return {'CANCELLED'}
        mat = target.data.materials[0]; layers = [l.name for l in target.data.uv_layers]; picture = picture_of(mine)
        from mathutils.kdtree import KDTree
        bones = [g.name for g in target.vertex_groups]
        weights = [[(g.group, g.weight) for g in v.groups if g.weight > 0] for v in target.data.vertices]
        near = KDTree(len(weights))
        for v, w in zip(target.data.vertices, weights):
            if w: near.insert(v.co, v.index)
        near.balance()
        graph = context.evaluated_depsgraph_get()
        shaped = [(a, a.matrix_world.copy(), bpy.data.meshes.new_from_object(a.evaluated_get(graph))) for a in mine]
        for a, world, mesh in shaped:
            a.modifiers.clear(); a.parent = None; a.data = mesh
            own = [[(a.vertex_groups[g.group].name, g.weight) for g in v.groups if g.weight > 0 and a.vertex_groups[g.group].name in bones] for v in mesh.vertices] if self.weights_from == 'KEEP' else []
            a.vertex_groups.clear()
            move = target.matrix_world.inverted() @ world; mesh.transform(move)
            if move.determinant() < 0: mesh.flip_normals()
            a.matrix_world = target.matrix_world
            groups = [a.vertex_groups.new(name=n) for n in bones]
            for v in mesh.vertices:
                if own and own[v.index]:
                    for name, w in own[v.index]: groups[bones.index(name)].add([v.index], w, 'REPLACE')
                    continue
                hit = near.find(v.co)[1]
                if hit is not None:
                    for g, w in weights[hit]: groups[g].add([v.index], w, 'REPLACE')
            uv = [0.0] * (len(mesh.loops) * 2)
            if mesh.uv_layers.active: mesh.uv_layers.active.data.foreach_get('uv', uv)
            while mesh.uv_layers: mesh.uv_layers.remove(mesh.uv_layers[0])
            for name in layers: mesh.uv_layers.new(name=name).data.foreach_set('uv', uv)
            mesh.materials.clear(); mesh.materials.append(mat)
            for face in mesh.polygons: face.material_index = 0
        old = bmesh.new(); old.from_mesh(target.data); bmesh.ops.delete(old, geom=list(old.verts), context='VERTS'); old.to_mesh(target.data); old.free()
        bpy.ops.object.select_all(action='DESELECT')
        for a in mine: a.select_set(True)
        target.select_set(True); context.view_layer.objects.active = target; bpy.ops.object.join()
        if picture:
            target['wwm_picture'] = picture.name
            for node in mat.node_tree.nodes:
                if node.type == 'TEX_IMAGE': node.image = picture
        self.report({'INFO'}, 'Swapped in. Press Send to Windseal' + ('' if picture else '. No colour picture found on your model, so change it in the tool'))
        return {'FINISHED'}
# your model's colour picture goes in the part's place, at the original size; the original is kept beside it
def send_pictures(folder):
    for a in bpy.data.objects:
        image = bpy.data.images.get(a.get('wwm_picture', '')) if a.type == 'MESH' else None
        if not image: continue
        for stem in (part_id(a) + '_t00', 't00'):
            png = os.path.join(folder, stem + '.png')
            if not os.path.exists(png): continue
            keep = os.path.join(folder, stem + '.original.png')
            if not os.path.exists(keep): shutil.copy2(png, keep)
            alpha = os.path.join(folder, stem + '_alpha.png')
            if os.path.exists(alpha): os.replace(alpha, os.path.join(folder, stem + '.original_alpha.png'))
            size = bpy.data.images.load(keep); wide, high = size.size; bpy.data.images.remove(size)
            w0, h0 = image.size; pixels = array.array('f', [0.0]) * (w0 * h0 * 4); image.pixels.foreach_get(pixels); out = bpy.data.images.new('wwm out', w0, h0, alpha=True); out.pixels.foreach_set(pixels); out.scale(wide, high); out.filepath_raw = png; out.file_format = 'PNG'; out.save(); bpy.data.images.remove(out)
            break
def send(path=OUT):
    if bpy.context.object and bpy.context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
    want = dict(filepath=path + '.tmp.glb', export_format='GLB', export_yup=True, export_apply=False, export_normals=True, export_tangents=False, export_texcoords=True, export_skins=True, export_all_influences=False, export_animations=False, export_morph=False, export_materials='EXPORT', export_image_format='AUTO', export_rest_position_armature=True, export_def_bones=False, use_selection=False)
    have = bpy.ops.export_scene.gltf.get_rna_type().properties.keys()
    bpy.ops.export_scene.gltf(**{k: v for k, v in want.items() if k in have})
    os.replace(path + '.tmp.glb', path)
    send_pictures(os.path.dirname(path))
class WWM_OT_send(bpy.types.Operator):
    bl_idname = 'wwm.send'; bl_label = 'Send to Windseal'; bl_description = 'Save this shape for the mod tool. Go back to the tool to finish the mod'
    def execute(self, context):
        try: send()
        except Exception as e: self.report({'ERROR'}, str(e)); return {'CANCELLED'}
        self.report({'INFO'}, 'Sent. Go back to Windseal'); return {'FINISHED'}
class WWM_PT_panel(bpy.types.Panel):
    bl_label = 'Windseal'; bl_space_type = 'VIEW_3D'; bl_region_type = 'UI'; bl_category = 'WWM'
    def draw(self, context):
        c = self.layout.column(); c.scale_y = 1.6; c.operator('wwm.send', icon='EXPORT'); c = self.layout.column()
        for a in sorted([a for a in context.scene.objects if a.type == 'MESH' and a.name.startswith('Part ')], key=lambda a: a.name): c.label(text=a.name, icon='RADIOBUT_ON' if a == context.active_object else 'RADIOBUT_OFF'); c.operator('wwm.mine', icon='FILE_REFRESH').part = a.name
        c.separator()
        for t in ('1. Click a part, press Tab', '2. Drag a box around a spot', '3. Press S, roll the wheel,', '    click when it looks right', '4. Press the button above', '', 'Your own outfit or body:', 'File > Import it, move it', 'into place, click it, then', 'press Swap in my model.', '', 'Do not rename parts.'): c.label(text=t)
def button(self, context): self.layout.operator('wwm.send', icon='EXPORT')
for k in (WWM_OT_send, WWM_OT_mine, WWM_PT_panel): bpy.utils.register_class(k)
bpy.types.VIEW3D_HT_header.append(button)
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.import_scene.gltf(filepath=SRC, merge_vertices=False)
for a in bpy.data.objects:
    if a.type == 'ARMATURE': a.show_in_front = False; a.hide_set(True)
def part_id(a):
    m = re.search(r'(?<![0-9a-f])[0-9a-f]{8}(?![0-9a-f])', a.name); return m.group(0) if m else ''
meshes = sorted([a for a in bpy.context.scene.objects if a.type == 'MESH' and a.visible_get() and part_id(a)], key=part_id)
for n, a in enumerate(meshes):
    if not a.name.startswith('Part '): a.name = 'Part %d - %s' % (n + 1, a.name)
    for mat in a.data.materials:
        if not mat or not mat.use_nodes: continue
        for node in mat.node_tree.nodes:
            if node.type == 'TEX_IMAGE': mat.node_tree.nodes.active = node
if meshes: bpy.context.scene.tool_settings.use_proportional_edit = True
for area in (bpy.context.screen.areas if bpy.context.screen else []):
    if area.type != 'VIEW_3D': continue
    space = area.spaces.active; space.show_region_ui = True; space.shading.show_xray = True; space.shading.xray_alpha = 0.85; space.shading.color_type = 'TEXTURE'
    region = next(r for r in area.regions if r.type == 'WINDOW')
    with bpy.context.temp_override(area=area, region=region): bpy.ops.view3d.view_all()
ms = [o for o in bpy.data.objects if o.type == 'MESH' and o.name[:8] != 'Icospher']
for o in bpy.data.objects: o.select_set(o in ms)
if ms: bpy.context.view_layer.objects.active = ms[0]
def look():
    for w in bpy.context.window_manager.windows:
        for a in w.screen.areas:
            if a.type == 'VIEW_3D':
                a.spaces[0].shading.type = 'SOLID'; a.spaces[0].shading.color_type = 'TEXTURE'; a.spaces[0].show_region_ui = True
                for g in a.regions:
                    if g.type == 'WINDOW':
                        with bpy.context.temp_override(window=w, area=a, region=g): bpy.ops.view3d.view_selected()
if not bpy.app.background: bpy.app.timers.register(look, first_interval=0.5)
""".Replace("@OUT@", Q(Back(set))).Replace("@SRC@", Q(src));
    }
}
