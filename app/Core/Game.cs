using System.Diagnostics;
using System.Text.RegularExpressions;
namespace WwmTool;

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
    public static bool LoaderKnown(string w) => IsLoader(LoaderFile(w));

    static string LoaderText(string f) {
        try {
            return File.Exists(f) ? FileVersionInfo.GetVersionInfo(f).FileDescription ?? "" : "";
        } catch (IOException) { return ""; }
    }

    public static bool IsLoader(string f) => LoaderText(f).Contains("Windseal loader");

    // really one of ours, not just called so: loaders.txt has a checksum of each
    static readonly Lazy<HashSet<string>> ours = new(() => Legal.Text("loaders.txt").Split('\n').Select(x => x.Split('#')[0].Trim().Split(' ')).Where(x => x.Length == 2)
        .Select(x => x[1]).ToHashSet(StringComparer.OrdinalIgnoreCase));
    public static bool Genuine(string f) {
        try {
            return IsLoader(f) && ours.Value.Contains(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))));
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static string LoaderFile(string w) => Path.Combine(w, LoaderOn(w) ? "dxgi.dll" : "dxgi.dll.off");

    // says it's our loader, but it isn't one that came with Windseal, and the person didn't say that they built it
    public static bool Strange(string w) => LoaderFile(w) is var f && IsLoader(f) && !Genuine(f) && !Trust.Holds("loader", f);
    public static void TrustLoader(string w) => Trust.AddFile("loader", LoaderFile(w));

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
            // by its name: the loader leaves out the folders
            return File.Exists(LoaderLog(w)) && Regex.IsMatch(ReadLog(w), @"couldn't load ([^\r\n]*\\)?" + Regex.Escape(Path.GetFileName(dll)) + @" \(", RegexOptions.IgnoreCase);
        } catch (IOException) { return false; }
    }

    public static void SetLoader(string w, bool on) {
        NeedClosed();
        string a = Path.Combine(w, "dxgi.dll"), b = a + ".off";
        if (on && File.Exists(a) && !IsLoader(a))
            throw new UserError("The dxgi.dll in the game folder isn't Windseal's mod loader. Move it somewhere else and put Windseal's there.");
        if (on && !File.Exists(a)) {
            if (!File.Exists(b))
                throw new UserError("The mod loader (dxgi.dll) isn't in the game folder.");
            File.Move(b, a);
        }
        if (!on && File.Exists(a)) {
            if (File.Exists(b))
                throw new UserError("Both dxgi.dll and dxgi.dll.off exist. Remove one of them first.");
            if (!IsLoader(a))
                throw new UserError("dxgi.dll isn't Windseal's mod loader, so it was left alone.");
            File.Move(a, b);
        }
    }

    public static void NeedClosed() {
        if (Running)
            throw new UserError("Close the game first, then try again.");
    }

    // a test run never starts anything through Steam
    public static void Launch(string w) {
        if (pretendClosed)
            return;
        if (!File.Exists(Path.Combine(w, "wwm.exe")))
            throw new UserError("The game wasn't found. In Tools, click Game to pick it.");
        var (file, args) = Versions.Start(w);
        Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, WorkingDirectory = file.Contains("://") ? "" : w });
    }

    // Steam's own Properties window: its launch option can be changed there without starting the game, which its pick-one window always does
    public static void PickDirectX() {
        if (!pretendClosed)
            Shell.Open("steam://gameproperties/" + App);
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
        if (Strange(w))
            A(false, "", "The dxgi.dll in the game folder says it's Windseal's mod loader, but it isn't one that came with Windseal. Press Set up to put the right one in");
        else if (Setup.Old(w))
            A(false, "", "Windseal brought a newer mod loader, " + Setup.BundledVersion + ". Press Set up to put it in");
        A(Directory.Exists(s.ModsDir) && File.Exists(Path.Combine(s.ModsDir, "d3dx.ini")), "Mods folder found: " + s.ModsDir,
            s.ModsDir == "" ? "There's no mods folder yet" : "The mods folder in wwm_dx12.ini doesn't exist: " + s.ModsDir);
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
                    : "Mod loader has started before", "Last start: the mod loader ran into a problem and switched mods off. Tools, Logs and report, says more");
            }
        } catch (IOException) { }   // the game is writing it right now; the next look gets it
        return r;
    }
}
