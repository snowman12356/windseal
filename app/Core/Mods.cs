using System.IO.Enumeration;
namespace WwmTool;

public class Mod {
    public string Dir, Name, Group = "";
    public bool On;

    public List<string> Keys = new(), RawKeys = new();

    public List<uint> Meshes = new();   // in Mods.List: the IDs they have in the game now
    public string[] AllInis => Mods.Files(Dir, "*.ini").ToArray();
    // the ones the game reads: the loader skips every file and folder whose name starts with DISABLED
    public string[] Inis => AllInis.Where(f => !Path.GetRelativePath(Dir, f).Split('\\').Any(Mods.IsOff)).ToArray();
}

public static partial class Mods {
    const string Off = "DISABLED_";

    public static string Root(Settings s) => Path.Combine(s.ModsDir, "Mods");

    public static Func<bool> CanReload = () => false;

    public static void Ready() {
        if (Game.Running && !CanReload())
            throw new UserError("Close the game first, then try again.");
    }

    // the keys of a "key =" line, as they are on the keyboard: "no_modifiers VK_F6" is F6
    public static string Nice(string k) {
        var o = new List<string>();
        foreach (var p in k.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            if (p.StartsWith("no_", StringComparison.OrdinalIgnoreCase))
                continue;
            o.Add(KeyNames.Shown.TryGetValue(p, out var n) ? n : p.StartsWith("VK_", StringComparison.OrdinalIgnoreCase) ? p[3..].ToUpperInvariant()
                : p.ToLowerInvariant() is "alt" or "ctrl" or "shift" ? char.ToUpper(p[0]) + p[1..].ToLowerInvariant() : char.ToUpper(p[0]) + p[1..]);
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
        var ids = MeshIds.Read(s);
        foreach (var m in l)
            m.Meshes = m.Meshes.ConvertAll(ids.Now);
        return Order.Sort(s, l);
    }

    // a folder with an .ini in it is a mod; a folder with only folders in it is a group
    static void Walk(Settings s, string at, string group, List<Mod> l, int deep) {
        foreach (var d in Directory.GetDirectories(at))
            try {
                var n = Path.GetFileName(d);
                if (n.EndsWith(".part"))
                    continue;
                if (Away(Exact(Path.GetFullPath(d))) is { } far) {
                    Log.Once("Left out of the list, a link in it leads to another computer", new IOException(far));
                    continue;
                }
                bool own = Directory.EnumerateFiles(d, "*.ini").Any(), below = own || Files(d, "*.ini").Any();
                if (!below)
                    continue;
                if (own || deep >= 2 || IsOff(n))
                    l.Add(Read(d, group));
                else
                    Walk(s, d, group == "" ? n : group + "\\" + n, l, deep + 1);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException) { Log.Once("Left out of the list, " + d, e); }
    }   // one that can't be opened doesn't take the others with it

    // Windows can't open a folder whose name ends in a space or a dot, but zips and other systems can bring one. It gets the name without
    public static List<string> Straighten(Settings s) {
        var done = new List<string>();
        void In(string at, int deep) {
            foreach (var x in Directory.GetDirectories(at).Where(x => !Remote(new DirectoryInfo(Exact(x)))))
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
        foreach (var sec in IniFile.Of(m).SelectMany(f => f.Sections))
            foreach (var l in sec.Lines) {
                if (sec.Is("Key") && l.Is("key")) {
                    m.RawKeys.Add(Nice(l.Value));
                    m.Keys.Add((Nice(l.Value) + " " + sec.Name[3..].Replace(m.Name, "").Replace('_', ' ').Trim()).Trim());
                }
                if (sec.Is("TextureOverride") && l.Is("hash") && uint.TryParse(l.Value, System.Globalization.NumberStyles.HexNumber, null, out var h))
                    m.Meshes.Add(h);
            }
        return m;
    }

    public static List<string> Groups(Settings s) => List(s).Select(m => m.Group).Where(g => g != "").Distinct().ToList();

    static string Place(Settings s, string group, string name, bool on) => Path.Combine(Root(s), group, (on ? "" : Off) + name);

    static void Free(Settings s, string group, string name) {
        var at = Path.Combine(Root(s), group);
        if (Directory.Exists(at) && Directory.GetDirectories(at).Any(d => Bare(Path.GetFileName(d)).Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new UserError("\"" + name + "\" already exists there. Pick another name or remove that one first.");
        NotInMod(s, Place(s, group, name, true));
    }

    public static string Clean(string n) {
        n = IniText.Halves(string.Concat((n ?? "").Split(Path.GetInvalidFileNameChars()))).Trim().TrimEnd('.', ' ');
        if (n == "" || IsOff(n) || n.EndsWith(".part", StringComparison.OrdinalIgnoreCase) || Reserved.IsMatch(n))
            throw new UserError("That name can't be used.");
        if (n.Length > 100)
            throw new UserError("That name is too long. Use up to 100 characters.");
        return n;
    }

    static string CleanGroup(string g) => string.Join("\\", (g ?? "").Split('\\', '/').Select(x => x.Trim()).Where(x => x != "").Take(2).Select(Clean));

    // a mod inside another mod would never be listed
    static void NotInMod(Settings s, string to) {
        for (var p = Path.GetDirectoryName(to); p.Length > Root(s).Length; p = Path.GetDirectoryName(p))
            if (Directory.Exists(p) && Directory.EnumerateFiles(p, "*.ini").Any())
                throw new UserError("\"" + Path.GetFileName(p) + "\" is a mod, so it can't be used as a group.");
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
            throw new UserError("Both an on and an off copy of this mod exist. Remove one of them.");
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
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException && Directory.Exists(from)) {
            throw new UserError("\"" + name
            + "\" couldn't be moved, so nothing was changed. One of its files or its folder is probably open in another program. Close that and try again.", e);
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
        var left = new List<string>();
        foreach (var d in dirs) {
            if (Directory.Exists(d) && !SafeFile.Quietly("delete " + d, () => Delete(d))) {
                left.Add(Path.GetFileName(d));
                continue;
            }
            s.Removals.RemoveAll(x => x.Equals(d, StringComparison.OrdinalIgnoreCase));
        }
        s.Save();
        StillInUse(left);
    }

    public static void StillInUse(List<string> left) {
        if (left.Count > 0)
            throw new UserError("Open in another program, so not deleted:\n• " + string.Join("\n• ", left.Take(12)) + (left.Count > 12 ? "\n• and " + (left.Count - 12) + " more" : "")
                + "\n\nClose that and try again.");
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

    // a file or folder that only points somewhere else. Not every one Windows marks as odd: OneDrive's files are too
    static bool Leads(FileSystemInfo f) => (f.Attributes & FileAttributes.ReparsePoint) != 0 && f.LinkTarget != null;

    // a link to another computer. Just looking there would tell that one who's asking, so it's never followed
    static bool Remote(FileSystemInfo f) => Leads(f) && Elsewhere(f.LinkTarget);

    internal static bool Elsewhere(string to) {
        foreach (var local in new[] { @"\\?\", @"\??\" })
            if (to.StartsWith(local))
                to = to[4..];
        if (to.StartsWith(@"\\") || to.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
            return true;
        try {
            return to.Length > 1 && to[1] == ':' && new DriveInfo(to[..1]).DriveType == DriveType.Network;
        } catch (ArgumentException) { return false; }
    }

    // the first such link in a folder, or null. Other links are the person's own business, and aren't followed here either
    static string Away(string d) {
        if (Remote(new DirectoryInfo(d)))
            return d;
        foreach (var x in new DirectoryInfo(d).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }))
            if (Remote(x))
                return x.FullName;
            else if (x is DirectoryInfo && !Leads(x) && Away(x.FullName) is { } y)
                return y;
        return null;
    }

    // The folders gone through on the way to this one, by where they really are. A link back to one of them would never end
    sealed record Way(string Real, Way Up) {
        const int MostFolders = 50000;   // no mod has that many, but links can make a few look like it

        static string Plain(string p) => Path.TrimEndingDirectorySeparator(p.StartsWith(@"\\?\") || p.StartsWith(@"\??\") ? p[4..] : p);
        public static Way From(string d) => new(Plain(Path.GetFullPath(d)), null);

        // the way into a folder in this one, or null for one that isn't gone into. n counts them all
        public Way Into(DirectoryInfo x, ref int n) {
            if (++n > MostFolders)
                throw new IOException("There are too many folders in \"" + x.Parent?.Name + "\". A link in it may lead back to itself.");
            if (!Leads(x))
                return new(Path.Combine(Real, x.Name), this);
            FileSystemInfo at = x;   // link by link: asking for the last one at once would also ask another computer
            for (int links = 0; at != null && Leads(at); at = at.ResolveLinkTarget(false))
                if (Remote(at) || ++links > 32)
                    return null;
            var real = Plain((at ?? x).FullName);
            for (var w = this; w != null; w = w.Up)
                if ((w.Real + "\\").StartsWith(Path.TrimEndingDirectorySeparator(real) + "\\", StringComparison.OrdinalIgnoreCase)) {
                    Log.Once("Not gone into, it leads back to a folder it's in", new IOException(x.FullName));
                    return null;
                }
            return new(real, this);
        }
    }

    // all files in a folder and the ones in it, the nearest first. As SearchOption.AllDirectories, which never ends when a link leads back
    public static IEnumerable<string> Files(string d, string name = "*") {
        int n = 0;
        var all = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        var like = FileSystemName.TranslateWin32Expression(name);
        var todo = new Queue<(string at, Way way)>();
        todo.Enqueue((d, Way.From(d)));
        while (todo.TryDequeue(out var x)) {
            var links = new List<DirectoryInfo>();   // looked at one by one afterwards
            List<string> here;
            try {
                here = new FileSystemEnumerable<string>(x.at, (ref FileSystemEntry e) => e.ToSpecifiedFullPath(), all) {
                    ShouldRecursePredicate = (ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0,
                    ShouldIncludePredicate = (ref FileSystemEntry e) => {
                        if (!e.IsDirectory)
                            return FileSystemName.MatchesWin32Expression(like, e.FileName);
                        if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                            links.Add(new(e.ToSpecifiedFullPath()));
                        return false;
                    }
                }.ToList();
            } catch (DirectoryNotFoundException) when (n > 0 && x.at != d) { continue; }   // a link to what's gone by now
            foreach (var l in links) {
                var up = Path.GetRelativePath(x.at, l.Parent.FullName);
                if ((up == "." ? x.way : new Way(Path.Combine(x.way.Real, up), x.way)).Into(l, ref n) is { } way)
                    todo.Enqueue((l.FullName, way));
            }
            foreach (var f in here)
                yield return f;
        }
    }

    // all of a folder, also through the person's own links
    static void Through(string d, List<string> dirs, List<string> files) {
        int n = 0;
        Through(d, dirs, files, Way.From(d), ref n);
    }

    static void Through(string d, List<string> dirs, List<string> files, Way way, ref int n) {
        foreach (var x in new DirectoryInfo(d).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            if (Remote(x))
                Log.Once("Not copied, it leads to another computer", new IOException(x.FullName));
            else if ((x.Attributes & FileAttributes.Directory) != 0) {
                if (way.Into((DirectoryInfo)x, ref n) is not { } next)
                    continue;
                dirs.Add(x.FullName);
                Through(x.FullName, dirs, files, next, ref n);
            } else
                files.Add(x.FullName);
    }

    // everything that's really in a folder. What leads out of it is left out: a download could bring in the person's own files that way
    public static void Inside(string d, List<string> dirs, List<string> files, List<string> links) {
        foreach (var x in new DirectoryInfo(d).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            if (Leads(x))
                links.Add(x.Name);
            else if (x is DirectoryInfo) {
                dirs.Add(x.FullName);
                Inside(x.FullName, dirs, files, links);
            } else
                files.Add(x.FullName);
    }

    // links: null to go through them, as for the person's own mods folder, where they put them themselves. Else the ones that were left out
    public static void CopyDir(string a, string b, List<string> links = null, Action<List<string>> look = null) {
        a = Exact(Path.GetFullPath(a));
        b = Exact(Path.GetFullPath(b)).TrimEnd('\\') + "\\";
        int cut = a.TrimEnd('\\').Length + 1;
        List<string> dirs = new(), files = new();
        if (links != null)
            Inside(a, dirs, files, links);
        else
            Through(a, dirs, files);
        look?.Invoke(files);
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
}
