using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// Bringing mods in and sending them out: zips, folders, a blank one, a pack to share
public static partial class Mods {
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
                var z = SevenZip() ?? throw new Exception("Opening this archive needs 7-Zip. Install it, or extract the mod and drop its folder here.");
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

    // where 7-Zip says it is, or else in the usual places
    static string SevenZip() {
        var places = new List<string>();
        foreach (var hive in new[] { "HKEY_LOCAL_MACHINE", "HKEY_CURRENT_USER" })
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

    public static void Pack(Settings s, Mod m, string zip) {
        var ids = MeshIds.Read(s);
        var part = zip + ".part";
        File.Delete(part);
        try {
            using (var z = ZipFile.Open(part, ZipArchiveMode.Create))
                foreach (var f in Directory.GetFiles(m.Dir, "*", SearchOption.AllDirectories))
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
