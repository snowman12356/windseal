namespace WwmTool;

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

    internal static void PutBack(string p, byte[] was) {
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
