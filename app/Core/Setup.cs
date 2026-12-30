namespace WwmTool;

// Everything a first start needs, in one go: the mod loader in the game folder, its settings file, and a mods folder.
// All of it or nothing: when a step fails, the game folder is as it was
public static class Setup {
    public const string KeptName = "dxgi (before Windseal).dll";   // Uninstall looks for it
    const string Settings0 = "[Include]\r\ninclude_recursive = Mods\r\nexclude_recursive = DISABLED*\r\nexclude_recursive = desktop.ini\r\n";

    // everything that Windseal opens then has the same rights, so that shouldn't last longer than Set up needs it
    public static Func<bool> Elevated = () => Environment.IsPrivilegedProcess;

    // the loader that came with Windseal
    public static string Bundled => Path.Combine(Settings.Home, "Loader", "dxgi.dll");
    public static string BundledVersion => Game.LoaderVersion(Path.GetDirectoryName(Bundled));
    public static string OldLoaders(Settings s) => Path.Combine(s.Backup, "Mod loader");

    static bool HasGame(string w) => w != "" && File.Exists(Path.Combine(w, "wwm.exe"));
    static bool HasMods(string d) => d != "" && File.Exists(Path.Combine(d, "d3dx.ini"));

    public static bool Ready(Settings s) => HasGame(s.Win64r) && Game.LoaderKnown(s.Win64r) && LoaderIni.HasDir(s.Win64r) && HasMods(s.ModsDir);

    // the one in the game folder is older than the one that came with Windseal
    public static bool Old(string w) => Version.TryParse(Game.LoaderVersion(w), out var a) && Version.TryParse(BundledVersion, out var b) && a < b;

    public static bool Needed(Settings s) => !Ready(s) || Old(s.Win64r) || Game.Strange(s.Win64r);

    public static string SuggestMods(Settings s) => HasMods(s.ModsDir) ? s.ModsDir : Path.Combine(Settings.Home, "WWM Mods");

    // a dxgi.dll of something else, such as ReShade or another mod loader
    public static List<string> Others(string w) => GameFiles.Names.Take(2).Select(f => Path.Combine(w, f)).Where(f => File.Exists(f) && !Game.IsLoader(f)).ToList();

    static string CheckMods(string w, string d) {
        if (string.IsNullOrWhiteSpace(d) || !Path.IsPathFullyQualified(d))
            throw new UserError("Pick a folder for your mods.");
        d = Path.GetFullPath(d).TrimEnd('\\');
        if (Path.GetPathRoot(d).TrimEnd('\\').Equals(d, StringComparison.OrdinalIgnoreCase))
            throw new UserError("Pick a folder for your mods, not a whole drive.");
        if (Folders.Within(d, w))
            throw new UserError("Pick a mods folder outside the game's folder, so a game update can't touch it.");
        if (!HasMods(d) && Directory.Exists(d) && Directory.EnumerateFileSystemEntries(d).Any())
            throw new UserError("That folder has other things in it. Pick an empty one, or make a new one.");
        return d;
    }

    // returns where someone else's dxgi.dll was kept
    public static List<string> Run(Settings s, string w, string mods) {
        Game.NeedClosed();
        if (!HasGame(w))
            throw new UserError("The game wasn't found. Pick its wwm.exe, in Engine\\Binaries\\Win64r.");
        if (!Game.IsLoader(Bundled))
            throw new UserError("The Loader folder with dxgi.dll isn't next to Windseal.exe. Unzip the whole download again, then press Set up.\n\n"
                + "If it's gone after unzipping, your antivirus may have taken it. README.txt says what to do.");
        mods = CheckMods(w, mods);
        var before = new GameFiles(w);
        bool there = Directory.Exists(mods), made = !HasMods(mods);
        var kept = new List<string>();
        try {
            if (made)
                MakeMods(s, mods);
            try {
                PutLoader(s, w, kept);
                LoaderIni.Put(w, mods);
            } catch (UnauthorizedAccessException e) {
                throw new UserError("Windows doesn't let Windseal write in the game folder. Close Windseal, right-click Windseal.exe, pick Run as administrator, then press Set up again. After that, open it the normal way.", e);
            }
        } catch {
            if (before.PutBack())
                foreach (var k in kept)
                    SafeFile.Quietly("remove " + k, () => File.Delete(k));
            if (made) {   // it was empty or not there, so all that's in it now is from here
                SafeFile.Remove(mods);
                if (there)
                    SafeFile.Quietly("make " + mods, () => Directory.CreateDirectory(mods));
            }
            throw;
        }
        if (!w.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase))
            s.LastBuild = "";
        s.Win64r = w;
        s.ModsDir = mods;
        s.Save();
        return kept;
    }

    // with mods already somewhere else, the new folder starts as a copy of that one
    static void MakeMods(Settings s, string d) {
        if (HasMods(s.ModsDir)) {
            if (Folders.Within(d, s.ModsDir))
                throw new UserError("Pick a folder outside the current mods folder.");
            Folders.Fill(s.ModsDir, d);
            return;
        }
        Directory.CreateDirectory(Path.Combine(d, "Mods"));
        IniText.Write(Path.Combine(d, "d3dx.ini"), Settings0);
    }

    static void PutLoader(Settings s, string w, List<string> kept) {
        string on = Path.Combine(w, "dxgi.dll"), off = on + ".off";
        foreach (var f in Others(w)) {
            var to = Mods.Unique(Path.Combine(w, KeptName));
            File.Copy(f, to);
            kept.Add(to);
            Trust.AddFile("kept", to);   // only that one is put back by Uninstall
            File.Delete(f);
        }
        // Play without mods switches it off by its name; an update leaves it that way
        var at = File.Exists(on) || !File.Exists(off) ? on : off;
        if (File.Exists(at)) {
            bool strange = Game.Strange(w);
            if (!Old(w) && !strange)
                return;
            var keep = Path.Combine(OldLoaders(s), strange ? "dxgi (not Windseal's) " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".dll.off" : "dxgi " + Game.LoaderVersion(w) + ".dll");
            if (!File.Exists(keep)) {
                Directory.CreateDirectory(Path.GetDirectoryName(keep));
                File.Copy(at, keep);
            }
        }
        SafeFile.Write(at, File.ReadAllBytes(Bundled));
        if (at == on && File.Exists(off))
            File.Delete(off);
    }
}
