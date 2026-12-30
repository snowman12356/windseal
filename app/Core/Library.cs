using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;

// One thing collected from the game: <library>\<id>\ holds its pictures, its shape and a small picture of it.
public class Asset {
    public string Id, Dir;

    public int Triangles, Pictures;

    public DateTime Added;
    public uint Ib;   // the ID it has in the game now; Id is the one it was collected under
    public string Thumb => Path.Combine(Dir, "thumb.png");
}

// Everything the game has drawn while collecting. Nothing is read from the game's own files, and what's in here is
// never edited: using a thing copies it to the pictures folder first.
public static class Library {
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string file, nint none);
    const string Shared = ".pictures";   // each different picture is kept once here; the things that use it only point to it
    public const long KeepFree = 5L << 30;

    public static List<Asset> List(Settings s) {
        var list = new List<Asset>();
        var ids = MeshIds.Read(s);
        if (Directory.Exists(s.Library))
            foreach (var d in Directory.GetDirectories(s.Library))
                if (Read(d) is { } a) {
                    a.Ib = ids.Now(a.Ib);
                    list.Add(a);
                }
        return list.OrderByDescending(a => a.Added).ToList();
    }

    static Asset Read(string d) {
        if (!Regex.IsMatch(Path.GetFileName(d), "^[0-9a-f]{8}$"))
            return null;
        try {
            using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(d, "item.json")));
            var e = j.RootElement;
            return new Asset {
                Id = Path.GetFileName(d), Ib = Convert.ToUInt32(Path.GetFileName(d), 16), Dir = d,
                Triangles = e.GetProperty("triangles").GetInt32(), Pictures = e.GetProperty("pictures").GetInt32(),
                Added = e.GetProperty("added").GetDateTime()
            };
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) {
            Log.Once("Left out of the Library, " + Path.GetFileName(d), e);
            return null;
        }
    }

    public static bool Room(Settings s) {
        try {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(s.Library))).AvailableFreeSpace > KeepFree;
        } catch (Exception e) when (e is IOException or ArgumentException) { return true; }
    }

    // turns what the loader wrote into one finished thing; it appears in the library only when it's complete
    public static Asset Add(Settings s, uint ib, string part) {
        var id = ib.ToString("x8");
        var shared = Path.Combine(s.Library, Shared);
        Directory.CreateDirectory(shared);
        int n = TextureFile.ConvertShared(part, id, shared, Link);
        Shapes.Keep(part, part, id);
        GameMesh m = null;
        try {
            m = Shapes.Load(part).FirstOrDefault();
        } catch (Exception e) { Log.Error("No shape for " + id, e); }   // an unusual shape still leaves its pictures
        if (n == 0 && m == null)
            return null;
        var pic = Colour(part, id);
        using (var small = Thumbs.Render(m, pic) ?? Thumbs.Flat(pic))
            small.Save(Path.Combine(part, "thumb.png"), ImageFormat.Png);
        File.WriteAllText(Path.Combine(part, "item.json"), JsonSerializer.Serialize(new {
            triangles = m == null ? 0 : m.Ranges.Sum(r => r.Count) / 3, pictures = n, added = DateTime.Now
        }));
        var to = Path.Combine(s.Library, id);
        if (Directory.Exists(to))
            Mods.Delete(to);
        Directory.Move(part, to);
        return Read(to);
    }

    static void Link(string file, string to) {
        if (!CreateHardLink(to, file, 0))
            File.Copy(file, to);
    }

    // the main colour picture: the biggest one in slot 0
    public static string Colour(string dir, string id) =>
        Directory.GetFiles(dir, id + "_t00*.png").Where(p => !p.EndsWith("_alpha.png") && File.Exists(Path.ChangeExtension(p, ".json")))
            .OrderByDescending(p => { var (w, h) = Size(p); return (long)w * h; }).ThenBy(p => p.Length).FirstOrDefault();

    public static (int w, int h) Size(string png) {
        using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
        return (j.RootElement.GetProperty("w").GetInt32(), j.RootElement.GetProperty("h").GetInt32());
    }

    public static string Use(Settings s, List<Asset> list, string set) {
        try {
            Directory.CreateDirectory(set);
            foreach (var a in list) {
                foreach (var f in Directory.GetFiles(a.Dir))
                    if (Path.GetFileName(f).StartsWith(a.Id))
                        File.Copy(f, Path.Combine(set, Path.GetFileName(f)));
                var shape = Path.Combine(a.Dir, "shape", a.Id + ".wwmmesh");
                if (File.Exists(shape)) {
                    Directory.CreateDirectory(Path.Combine(set, "shape"));
                    File.Copy(shape, Path.Combine(set, "shape", a.Id + ".wwmmesh"));
                }
            }
            Shapes.Write(s, set);
            return set;
        } catch { if (Directory.Exists(set)) Mods.Delete(set); throw; }
    }

    public static void Delete(Settings s, List<Asset> list) {
        var left = new List<string>();
        foreach (var a in list)
            // renaming is refused when anything in it is open, so a thing goes completely or stays whole. Sweep deletes what's renamed
            if (Directory.Exists(a.Dir) && !SafeFile.Quietly("delete " + a.Dir, () => Directory.Move(a.Dir, a.Dir + "." + Guid.NewGuid().ToString("N") + ".part")))
                left.Add(s.Label(a.Ib));
        Sweep(s);
        Mods.StillInUse(left);
    }

    // the folder the game is saving a thing into right now, or null. That one is no leftover
    public static volatile string Reading;

    // pictures nothing points to any more, and what a stopped run left behind. It may not run beside Add, which makes both
    public static void Sweep(Settings s) {
        if (!Directory.Exists(s.Library))
            return;
        foreach (var d in Directory.GetDirectories(s.Library, "*.part"))
            if (!d.Equals(Reading, StringComparison.OrdinalIgnoreCase))
                SafeFile.Remove(d);
        var shared = Path.Combine(s.Library, Shared);
        if (Directory.Exists(shared))
            foreach (var f in Directory.GetFiles(shared))
                if (Links(f) == 1)
                    SafeFile.Quietly("remove " + f, () => File.Delete(f));
    }

    [DllImport("kernel32", SetLastError = true)] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, [Out] byte[] info);

    static uint Links(string f) {
        try {
            using var h = File.OpenHandle(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[52];
            return GetFileInformationByHandle(h, b) ? BitConverter.ToUInt32(b, 40) : 2;
        } catch (IOException) { return 2; }
    }

    // a picture file from the person, put on a thing: a one-picture mod, or the picture inside the mod that already does it
    public static string Swap(Settings s, Asset a, string picture, Mod into) {
        var old = Colour(a.Dir, a.Id) ?? throw new Exception("This has no colour picture to swap. Press Use it to see what it has.");
        var (w, h) = Size(old);
        var tmp = Directory.CreateTempSubdirectory("wwmswap").FullName;
        try {
            var png = Path.Combine(tmp, a.Id + "_t00.png");
            TextureFile.Fit(picture, png, w, h);
            File.Copy(Path.ChangeExtension(old, ".json"), Path.ChangeExtension(png, ".json"));
            var alpha = old[..^4] + "_alpha.png";
            if (File.Exists(alpha))
                File.Copy(alpha, png[..^4] + "_alpha.png");
            if (into != null) {
                Mods.Ready();
                var dds = Path.Combine(into.Dir, "t00.dds");
                using var j = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
                ModMaker.KeepOriginal(s, dds, true);
                TextureFile.ToDds(png, png[..^4] + "_alpha.png", j.RootElement.GetProperty("srgb").GetBoolean(), dds);
                return into.Name;
            }
            var name = Mods.Clean(s.Names.TryGetValue(a.Ib.ToString("x8"), out var n) ? n : "Picture for " + a.Id);
            var used = Mods.List(s).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var free = name;
            for (int i = 2; used.Contains(free); i++)
                free = name + " " + i;
            return ModMaker.MakeMod(s, free, "", a.Ib, new[] { png });
        } finally { SafeFile.Remove(tmp); }
    }
}
