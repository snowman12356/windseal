using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// Bringing mods in and sending them out: zips, folders, a blank one, a pack to share
public static partial class Mods {
    // far more than any mod has. A small file can unpack to more than a drive holds
    const int MostFiles = 20000;
    const long MostBytes = 8L << 30, MostIni = 16 << 20;
    public static long Limit = MostBytes;   // tests make it small

    static UserError TooBig(string arc) => new(Path.GetFileName(arc.TrimEnd('\\')) + " unpacks to more than a mod can be (" + MostFiles + " files or " + (Limit >> 30) + " GB), so it wasn't added.");

    // returns the installed names; programs inside a download are left out and reported, never copied into the game
    public static (List<string> names, List<string> skipped) Install(Settings s, string arc, string group = "") {
        Ready();
        group = CleanGroup(group);
        if (!Directory.Exists(arc)) {
            if (!File.Exists(arc))
                throw new UserError(Path.GetFileName(arc) + " isn't there any more.");
            if (!Regex.IsMatch(arc, @"\.(zip|rar|7z)$", RegexOptions.IgnoreCase))
                throw new UserError(Path.GetFileName(arc) + " isn't a mod. Add a .zip, .rar or .7z, or drop the mod's folder here.");
        }
        var tmp = Directory.CreateTempSubdirectory("wwmmod").FullName;
        var skipped = new List<string>();
        var names = new List<string>();
        try {
            if (Directory.Exists(arc))
                CopyDir(arc, Path.Combine(tmp, Path.GetFileName(arc.TrimEnd('\\'))), skipped, l => {
                    if (l.Count > MostFiles || l.Sum(f => new FileInfo(f).Length) > Limit)
                        throw TooBig(arc);
                });
            else if (!Unzip(arc, tmp)) {
                var z = SevenZip() ?? throw new UserError("Opening this archive needs 7-Zip. Install it, or extract the mod and drop its folder here.");
                // before 25.01 it could be led out of the folder it unpacks to by links in a zip (CVE-2025-11001)
                var v = FileVersionInfo.GetVersionInfo(z);
                // 7-Zip goes by what's in the file, so a zip called .7z is a zip all the same
                if (TooOld(v.FileMajorPart, v.FileMinorPart))
                    throw new UserError(Path.GetFileName(arc) + " needs 7-Zip 25.01 or newer to be opened: yours is " + v.FileVersion
                        + ", which isn't safe with downloads. Update 7-Zip, or extract the mod yourself and drop its folder here.");
                Look(z, arc);
                // what an archive says about its sizes needn't be true, so what comes out is counted too
                bool much = false;
                int code = Seven(z, null, () => much = Much(tmp), "x", arc, "-o" + tmp, "-y", "-pnone");
                if (much || Much(tmp))
                    throw TooBig(arc);
                if (code != 0)
                    throw CantOpen(arc);
            }
            List<string> dirs = new(), all = new();
            Inside(tmp, dirs, all, skipped);
            if (all.FirstOrDefault(f => f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && new FileInfo(f).Length > MostIni) is { } huge)
                throw new UserError(Path.GetFileName(huge) + " is too big for a mod's .ini file, so the mod wasn't added.");
            var inis = all.Where(f => f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                .Where(f => !Path.GetFileName(f).StartsWith("d3dx", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(f).Equals("wwm_dx12.ini", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetDirectoryName).Distinct().OrderBy(x => x.Length).ToList();
            var roots = new List<string>();
            foreach (var d in inis)
                if (!roots.Any(r => d == r || d.StartsWith(r + Path.DirectorySeparatorChar)))
                    roots.Add(d);
            if (roots.Count == 0)
                throw new UserError("No mod was found in there (a mod needs an .ini file).");
            var plan = roots.Select(r => (r, n: Clean(IniText.Whole(Bare(r == tmp ? Path.GetFileNameWithoutExtension(arc) : Path.GetFileName(r)))))).ToList();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // two mods with one name get the folder they were in added: Dress (Red), Dress (Blue)
            plan = plan.Select(x => {
                var n = x.n;
                if (plan.Count(y => y.n.Equals(x.n, StringComparison.OrdinalIgnoreCase)) > 1)
                    n = Clean(x.n + " (" + Path.GetFileName(Path.GetDirectoryName(x.r)) + ")");
                var u = n;
                for (int i = 2; !taken.Add(u); i++)
                    u = n + " " + i;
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
                    foreach (var f in all.Where(f => f.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) {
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

    static UserError CantOpen(string arc) => new(Path.GetFileName(arc) + " couldn't be opened. It's damaged or needs a password. If you can extract it yourself, drop its folder here.");

    static bool Much(string d) {
        long bytes = 0;
        int files = 0;
        try {
            foreach (var f in new DirectoryInfo(d).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })) {
                f.Refresh();   // the folder's own list is behind while a file is being written
                if (++files > MostFiles || (bytes += f.Length) > Limit)
                    return true;
            }
        } catch (IOException) { }   // it's still being unpacked; the next look gets it
        return false;
    }

    // stop: asked twice a second while it runs, true ends it
    static int Seven(string exe, Action<string> line, Func<bool> stop, params string[] args) {
        var p = new ProcessStartInfo(exe) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = line != null };
        if (line != null)
            p.StandardOutputEncoding = Encoding.UTF8;
        foreach (var a in args)
            p.ArgumentList.Add(a);
        using var q = Process.Start(p);
        while (line != null && q.StandardOutput.ReadLine() is { } l)
            line(l);
        while (stop != null && !q.WaitForExit(500))
            if (stop()) {
                q.Kill();
                break;
            }
        q.WaitForExit();
        return q.ExitCode;
    }

    internal static bool TooOld(int major, int minor) => (major, minor).CompareTo((25, 1)) < 0;

    // a line of 7-Zip's list that says it's a link. Without Windows' own letters there are two spaces: "Attributes =  lrwxrwxrwx"
    internal static bool Link(string l) => Regex.IsMatch(l, @"^(Symbolic|Hard) Link = .") || Regex.IsMatch(l, @"^Attributes = +(\S*L\S*|(\S+ +)?l[r-][w-]\S*)( |$)");

    // what's in an archive, before anything is unpacked: how much, and nothing that leads elsewhere
    static void Look(string exe, string arc) {
        long bytes = 0;
        int files = 0;
        bool leads = false, silent = false, blank = false, folder = false;
        void Next() {
            silent |= blank && !folder;
            blank = folder = false;
        }
        int code = Seven(exe, l => {
            if (l == "")
                Next();
            else if (l.StartsWith("Path = "))
                files++;
            else if (l.StartsWith("Size = ")) {
                if (long.TryParse(l[7..], out var n))
                    bytes += Math.Min(n, Limit + 1);
                else
                    blank = true;
            } else if (Link(l))   // before the next: a link can be a folder too
                leads = true;
            else if (l == "Folder = +" || l.StartsWith("Attributes = D"))
                folder = true;
        }, null, "l", "-slt", "-ba", "-pnone", "-sccUTF-8", arc);
        if (code != 0)
            throw CantOpen(arc);
        if (leads)
            throw new UserError(Path.GetFileName(arc) + " has links to other places in it, so it wasn't added. If you trust it, extract it yourself and drop its folder here.");
        Next();
        if (silent)
            throw new UserError(Path.GetFileName(arc) + " doesn't say how much it unpacks to, so it wasn't added. If you trust it, extract it yourself and drop its folder here.");
        if (files > MostFiles || bytes > Limit)
            throw TooBig(arc);
    }

    // where 7-Zip says it is, or else in the usual places. What only this account says doesn't count with an administrator's rights: any program could write that
    static string SevenZip() {
        var places = new List<string>();
        foreach (var hive in Setup.Elevated() ? new[] { "HKEY_LOCAL_MACHINE" } : new[] { "HKEY_LOCAL_MACHINE", "HKEY_CURRENT_USER" })
            if (Microsoft.Win32.Registry.GetValue(hive + @"\SOFTWARE\7-Zip", "Path", null) is string d)
                places.Add(d);
        foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            places.Add(Path.Combine(Environment.GetFolderPath(f), "7-Zip"));
        return places.Select(d => Path.Combine(d, "7z.exe")).FirstOrDefault(File.Exists);
    }

    // false means Windows' own unzipping can't read it; 7-Zip knows more kinds and gets the next try
    static bool Unzip(string arc, string to) {
        if (!arc.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return false;
        try {
            using var z = ZipFile.Open(arc, ZipArchiveMode.Read, IniText.ZipNames(arc));
            long left = Limit;
            if (z.Entries.Count > MostFiles)
                throw TooBig(arc);
            foreach (var e in z.Entries) {
                var p = e.FullName.Split('/', '\\').Where(x => x != "" && x != ".").ToArray();
                if (p.Contains(".."))
                    throw new UserError(Path.GetFileName(arc) + " tries to put files outside its own folder, so it wasn't added.");
                if (p.Length == 0)
                    continue;
                var f = Path.Combine(p.Select(Fit).Prepend(to).ToArray());
                if (e.FullName[^1] is '/' or '\\') {
                    Directory.CreateDirectory(f);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                // counted while it's unpacked: what a zip says about its sizes needn't be true
                using (var from = e.Open())
                using (var file = new FileStream(f, FileMode.CreateNew)) {
                    var b = new byte[1 << 16];
                    for (int n; (n = from.Read(b)) > 0; file.Write(b, 0, n))
                        if ((left -= n) < 0)
                            throw TooBig(arc);
                }
                try {
                    File.SetLastWriteTime(f, e.LastWriteTime.DateTime);
                } catch (ArgumentOutOfRangeException) { }   // an odd date is no reason to refuse a mod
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

    public static void Pack(Settings s, Mod m, string zip) {
        var ids = MeshIds.Read(s);
        var part = zip + ".part";
        File.Delete(part);
        try {
            using (var z = ZipFile.Open(part, ZipArchiveMode.Create))
                foreach (var f in Files(m.Dir))
                    if (Fine.Contains(Path.GetExtension(f))) {
                        var n = m.Name + "/" + Path.GetRelativePath(m.Dir, f).Replace('\\', '/');
                        if (f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && MeshIds.Put(Order.Strip(IniText.Read(f)), ids) is var t && t != IniText.Read(f)) {
                            using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false));
                            w.Write(t);
                        } else
                            z.CreateEntryFromFile(f, n);
                    }
            File.Move(part, zip, true);
        } finally { File.Delete(part); }
    }
}
