namespace WwmTool;

public static class Folders {
    // the folder itself, or anywhere in it
    public static bool Within(string d, string of) => d != "" && of != "" && Same(d).StartsWith(Same(of), StringComparison.OrdinalIgnoreCase);
    static string Same(string d) => Path.GetFullPath(d).TrimEnd('\\') + "\\";

    // point the loader at another mods folder; an empty one gets a copy of the current setup first
    public static void UseMods(Settings s, string d) {
        Game.NeedClosed();
        d = Path.GetFullPath(d).TrimEnd('\\');
        if (d.Equals(s.ModsDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return;
        if (Within(d, s.ModsDir))
            throw new UserError("Pick a folder outside the current mods folder.");
        if (!LoaderIni.HasDir(s.Win64r))
            throw new UserError("wwm_dx12.ini has no mods_dir line.");
        if (!File.Exists(Path.Combine(d, "d3dx.ini"))) {
            if (Directory.Exists(d) && Directory.EnumerateFileSystemEntries(d).Any())
                throw new UserError("That folder isn't empty and isn't a mods folder. Pick an empty one.");
            if (!Directory.Exists(s.ModsDir))
                throw new UserError("Your current mods folder is missing, so there's nothing to copy. Restore a backup first, or pick a folder that already has your mods.");
            Fill(s.ModsDir, d);
        }
        LoaderIni.SetModsDir(s.Win64r, d);
        s.ModsDir = d;
        s.Save();
    }

    // copies a mods folder into an empty one. d3dx.ini comes last, because it's what makes a folder count as a mods folder
    internal static void Fill(string from, string d) {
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

// the files of ours in the game folder, as they were before something that may fail halfway
public sealed class GameFiles {
    public static readonly string[] Names = { "dxgi.dll", "dxgi.dll.off", "wwm_dx12.ini" };
    readonly Dictionary<string, byte[]> was;   // null for one that wasn't there

    public GameFiles(string w) => was = Names.Select(f => Path.Combine(w, f)).ToDictionary(p => p, p => File.Exists(p) ? File.ReadAllBytes(p) : null);

    // each by itself, so one that can't be written doesn't keep the others. False when one couldn't
    public bool PutBack() {
        bool all = true;
        foreach (var (p, b) in was)
            all &= SafeFile.Quietly("put back " + p, () => {
                if (b == null)
                    File.Delete(p);
                else if (!File.Exists(p) || !File.ReadAllBytes(p).AsSpan().SequenceEqual(b))
                    SafeFile.Write(p, b);
            });
        return all;
    }
}

public static class Backups {

    public static string Make(Settings s, string why) {
        var to = Mods.Unique(Path.Combine(s.Backup, DateTime.Now.ToString("yyyy-MM-dd HH.mm") + " " + why));
        if (Folders.Within(s.Backup, s.ModsDir))
            throw new UserError("The backups folder can't be inside the mods folder.");
        if (!Directory.Exists(s.ModsDir))
            throw new UserError("The mods folder is missing, so there's nothing to back up.");
        var part = Mods.Unique(to + ".part");
        try {
            Mods.CopyDir(s.ModsDir, Path.Combine(part, "mods"));
            Directory.CreateDirectory(Path.Combine(part, "game"));
            foreach (var f in GameFiles.Names) {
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

    // All of it or nothing. The backup is copied beside the mods folder first, and only when that and the game's files are done do the two
    // folders change places. So nothing half-made ever has to be deleted before your mods can come back
    // dlls: also load the DLLs that only the backup names. Those run inside the game, so the person is asked first
    public static void Restore(Settings s, string b, bool dlls = false) {
        Game.NeedClosed();
        if (!File.Exists(Path.Combine(b, "mods", "d3dx.ini")))
            throw new UserError("That backup is incomplete, so nothing was changed.");
        if (s.ModsDir == "")
            throw new UserError("The game folder isn't set, so there's nowhere to restore to. In Tools, click Game to pick it.");
        bool had = Directory.Exists(s.ModsDir);
        if (had)
            Make(s, "before restore");
        var before = new GameFiles(s.Win64r);
        string old = Mods.Unique(s.ModsDir.TrimEnd('\\') + ".old"), next = Mods.Unique(s.ModsDir.TrimEnd('\\') + ".new");
        try {
            Mods.CopyDir(Path.Combine(b, "mods"), next);
            PutGameFiles(s, b, dlls);
            Swap(s.ModsDir, old, next, had);
        } catch {
            before.PutBack();
            SafeFile.Remove(next);
            throw;
        }
        if (had)
            SafeFile.Remove(old);
    }

    static void Swap(string at, string old, string next, bool had) {
        if (had)
            Directory.Move(at, old);
        try {
            Directory.Move(next, at);
        } catch (Exception e) {
            if (had && !SafeFile.Quietly("put back " + at, () => Directory.Move(old, at)))
                throw new UserError("The restore stopped halfway. Your mods are safe, in this folder:\n" + old + "\n\nRename it back to \"" + Path.GetFileName(at.TrimEnd('\\')) + "\".", e);
            throw;
        }
    }

    // the DLLs a backup would load that aren't loaded now
    public static List<string> NewDlls(Settings s, string b) => LoaderIni.Dlls(Path.Combine(b, "game")).Except(LoaderIni.Dlls(s.Win64r), StringComparer.OrdinalIgnoreCase).ToList();

    static void PutGameFiles(Settings s, string b, bool dlls) {
        bool Ours(string f) => f.StartsWith("dxgi") && Game.Genuine(Path.Combine(b, "game", f));
        bool loader = GameFiles.Names.Any(Ours);   // another loader in an old backup stays there, also one that only says it's ours
        var fine = LoaderIni.Dlls(s.Win64r);
        if (dlls)
            fine.AddRange(NewDlls(s, b));   // the ones the person was told about, and no others
        foreach (var f in GameFiles.Names) {
            var p = Path.Combine(s.Win64r, f);
            var q = Path.Combine(b, "game", f);
            if (File.Exists(q) && (Ours(f) || !f.StartsWith("dxgi")))
                File.Copy(q, p, true);
            else if (loader && f.StartsWith("dxgi") && File.Exists(p))
                File.Delete(p);
        }
        if (File.Exists(Path.Combine(s.Win64r, "wwm_dx12.ini")))
            LoaderIni.SetModsDir(s.Win64r, s.ModsDir);
        LoaderIni.KeepDlls(s.Win64r, fine);
    }
}
