using System.Text;
using System.Text.Json;
namespace WwmTool;

// From pictures and shapes to mods, and from a mod's pictures back into it
public static class ModMaker {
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
                    throw new UserError(Path.GetFileName(p) + " doesn't say which mesh it belongs to. Get the thing again in step 1.");
                if (!by.TryGetValue(m, out var d))
                    by[m] = d = new();
                if (!d.TryAdd(t, (p, e.GetProperty("srgb").GetBoolean())))
                    throw new UserError("Two pictures are for slot t" + t + " of " + s.Label(m) + ". Pick one of them.");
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
                throw new UserError(s.Label(both) + " has an edited shape and hidden parts. Delete those parts in Blender instead, or untick the edited shape.");
            foreach (var k in hide.Keys)
                by.TryAdd(k, new());
            if (by.Count == 0)
                throw new UserError(glb != null ? "The edited shape is the same as the original, so there's nothing to change yet."
                    : "Tick the pictures you changed, or use an edited shape.");
            // the same thing seen from afar: it follows in shape, in hidden parts, and in every picture that was the same
            var mine = shape.Keys.ToHashSet();
            foreach (var (m, e) in Lods.Follow(setDir, shape.Values.ToList(), notes)) {
                var k = System.Convert.ToUInt32(m.Id, 16);
                if (hide.ContainsKey(k))
                    continue;
                shape[k] = (m, e);
                by.TryAdd(k, new());
            }
            var skip = new HashSet<uint>();
            var from = new SortedDictionary<(uint m, int slot), uint>();
            foreach (var g in Sets.Same(setDir).Where(g => g.Count > 1)) {
                uint thing = g[0];
                if (hide.TryGetValue(thing, out var gone)) {
                    var near = Hiding.Split(GameMesh.Load(Shapes.Raw(setDir, thing.ToString("x8")), thing.ToString("x8")));
                    bool whole = Enumerable.Range(0, near.Pieces).All(gone.Contains);
                    foreach (var m in g.Where(m => !hide.ContainsKey(m) && !shape.ContainsKey(m)).ToList()) {
                        var f = Shapes.Raw(setDir, m.ToString("x8"));
                        if (whole)
                            skip.Add(m);
                        else if (File.Exists(f) && GameMesh.Load(f, m.ToString("x8")) is var fm && Lods.Fits(fm, near.M)) {
                            if (Lods.Hidden(near, gone, Hiding.Split(fm)) is not { Count: > 0 } l)
                                continue;
                            hide[m] = l;
                        } else {
                            notes?.Add(s.Label(m) + " wasn't read from afar yet, so nothing is hidden there.");
                            continue;
                        }
                        by.TryAdd(m, new());
                    }
                }
                // new pictures on the old shape would look torn, so without the shape it gets no pictures either
                bool shaped = mine.Contains(thing);
                foreach (var t in by.TryGetValue(thing, out var own) ? own.Keys.ToList() : new()) {
                    foreach (var m in g.Skip(1).Where(m => !(by.TryGetValue(m, out var d) && d.ContainsKey(t)) && (!shaped || shape.ContainsKey(m)) && (t == 0 || Lods.Alike(setDir, thing, m, t))).ToList()) {
                        by.TryAdd(m, new());
                        from[(m, t)] = thing;
                    }
                }
            }
            Hiding.Free(s, by.Keys);
            var ids = MeshIds.Read(s);
            foreach (var m in shape.Keys.Concat(hide.Keys).Where(m => ids.Now(m) != m))
                notes?.Add("The game has changed " + s.Label(m) + " since you got this shape. If it looks wrong, get it again in step 1.");
            var ini = new StringBuilder("; made with Windseal\n");
            var res = new StringBuilder();
            foreach (var (m, d) in by) {
                var x = by.Count == 1 ? id : id + "_" + m.ToString("x8");
                ini.Append("\n" + (s.Names.TryGetValue(m.ToString("x8"), out var n) ? "; " + n + "\n" : "") + "[TextureOverride_" + x + "]\nhash = "
                    + ids.Now(m).ToString("x8") + "\n");
                var tex = new StringBuilder();
                foreach (var (t, (p, srgb)) in d) {
                    var f = (by.Count == 1 ? "" : m.ToString("x8") + "_") + "t" + t.ToString("00") + ".dds";
                    TextureFile.ToDds(p, p[..^4] + "_alpha.png", srgb, Path.Combine(src, f));
                    tex.Append("ps-t" + t + " = Resource_" + x + "_t" + t + "\n");
                    res.Append("\n[Resource_" + x + "_t" + t + "]\nfilename = " + f + "\n");
                }
                foreach (var ((_, t), o) in from.Where(q => q.Key.m == m))
                    tex.Append("ps-t" + t + " = Resource_" + id + "_" + o.ToString("x8") + "_t" + t + "\n");
                if (skip.Contains(m))
                    ini.Append("handling = skip\n");
                else if (shape.TryGetValue(m, out var sh)) {
                    var (over, rs, nt) = sh.m.Build(sh.e, src, x, !mine.Contains(m));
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

    // a picture that can't be read is left out and reported
    public static string OpenMod(Settings s, Mod m, List<string> left = null) {
        var l = Directory.GetFiles(m.Dir, "*.dds", SearchOption.AllDirectories);
        if (l.Length == 0)
            throw new UserError("This mod has no .dds pictures.");
        var d = Mods.Unique(Path.Combine(s.Textures, m.Name + " (mod)"));
        Directory.CreateDirectory(d);
        int k = 0, n = 0;
        string why = "";
        foreach (var f in l.OrderBy(x => x))
            try {
                TextureFile.DdsToPng(f,
                    Path.Combine(d,
                        Path.GetFileNameWithoutExtension(f)
                            + (l.Count(x => Path.GetFileName(x).Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase)) > 1 ? "_" + ++k : "") + ".png"),
                    f);
                n++;
            } catch (Exception e) {
                Log.Told(e);
                why = Plain.Words(e);
                left?.Add(Path.GetFileName(f));
            }
        if (n == 0) {
            Mods.Delete(d);
            throw new UserError(why);
        }
        return d;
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
            f = Home(s, f) ?? throw new UserError(Path.GetFileName(f) + " isn't in its mod any more. Open the mod's pictures again.");
            KeepOriginal(s, f);
            TextureFile.ToDds(p, p[..^4] + "_alpha.png", j.RootElement.GetProperty("srgb").GetBoolean(), f);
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
