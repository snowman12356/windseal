using System.Text;
namespace WwmTool;

// From pictures and shapes to mods, and from a mod's pictures back into it
public static class ModMaker {
    // one mod from edited pictures, an edited shape, or both; it can cover several meshes
    public static string MakeMod(Settings s, string name, string group, uint ib, IEnumerable<string> pngs, string setDir = null, string glb = null,
        List<string> notes = null) {
        Mods.Ready();
        Sets.NeedNotes(setDir);
        var hide = Hiding.Load(setDir).ToDictionary(x => System.Convert.ToUInt32(x.Key, 16), x => x.Value);
        name = Mods.Clean(name);
        var id = Mods.Id(name);
        var tmp = Directory.CreateTempSubdirectory("wwmmake").FullName;
        var src = Path.Combine(tmp, name);
        Directory.CreateDirectory(src);
        try {
            var by = new SortedDictionary<uint, SortedDictionary<int, (string png, bool srgb)>>();
            foreach (var p in pngs) {
                var note = PictureNote.Of(p);
                uint m = note.Mesh != "" ? System.Convert.ToUInt32(note.Mesh, 16) : ib;
                int t = note.Slot;
                if (m == 0)
                    throw new UserError(Path.GetFileName(p) + " doesn't say which mesh it belongs to. Get the thing again in step 1.");
                if (!by.TryGetValue(m, out var d))
                    by[m] = d = new();
                if (!d.TryAdd(t, (p, note.Srgb)))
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
            // and the far LOD, where it's known what's where on it
            var farWork = FarLod.Carry(s, setDir, by, shape, mine, hide, tmp, notes);
            // what's also seen from afar gets folders of its own: close, LOD and far LOD
            var same = Sets.Same(setDir);
            var lods = Lods.Far(setDir);
            var farLod = FarLod.All(setDir);
            var where = Sets.Layout(s, by.Keys, same, farLod, by.Keys.Any(m => lods.Contains(m) || farLod.Contains(m)));
            Hiding.Free(s, by.Keys);
            var ids = MeshIds.Read(s);
            foreach (var m in shape.Keys.Concat(hide.Keys).Where(m => ids.Now(m) != m))
                notes?.Add("The game has changed " + s.Label(m) + " since you got this shape. If it looks wrong, get it again in step 1.");
            var ini = new StringBuilder("; made with Windseal\n");
            var res = new StringBuilder();
            foreach (var (m, d) in by.OrderBy(q => where[q.Key], StringComparer.Ordinal).ThenBy(q => q.Key)) {
                var x = by.Count == 1 ? id : id + "_" + m.ToString("x8");
                var dir = Path.Combine(src, where[m]);
                var pre = where[m] == "" ? "" : where[m] + "\\";   // as the .ini names what's in that folder
                Directory.CreateDirectory(dir);
                void Res(string l) => res.Append(l.Replace("\nfilename = ", "\nfilename = " + pre));
                ini.Append("\n" + (pre == "" ? "" : "; " + where[m] + "\n") + (s.Names.TryGetValue(m.ToString("x8"), out var n) ? "; " + n + "\n" : "")
                    + "[TextureOverride_" + x + "]\nhash = " + ids.Now(m).ToString("x8") + "\n");
                var tex = new StringBuilder();
                foreach (var (t, (p, srgb)) in d) {
                    var f = (by.Count == 1 ? "" : m.ToString("x8") + "_") + "t" + t.ToString("00") + ".dds";
                    TextureFile.ToDds(p, p[..^4] + "_alpha.png", srgb, Path.Combine(dir, f));
                    tex.Append("ps-t" + t + " = Resource_" + x + "_t" + t + "\n");
                    Res("\n[Resource_" + x + "_t" + t + "]\nfilename = " + f + "\n");
                }
                foreach (var ((_, t), o) in from.Where(q => q.Key.m == m))
                    tex.Append("ps-t" + t + " = Resource_" + id + "_" + o.ToString("x8") + "_t" + t + "\n");
                if (farWork.TryGetValue(m, out var work)) {
                    // the far LOD without what's no longer there, then the new shapes in its place
                    if (work.Gone.Count > 0) {
                        var (over, rs) = Hiding.Build(work.Thing, work.Gone, tex.ToString(), dir, x);
                        ini.Append(over);
                        Res(rs);
                    } else
                        ini.Append(tex);
                    foreach (var (near, e, pieces) in work.Redraw) {
                        var k = near.ToString("x8");
                        var (over, rs, nt) = work.Thing.M.Build(e, dir, x + "_" + k, true, FarLod.Points(work.Thing, pieces), m.ToString("x8") + "_" + k);
                        var colour = "Resource_" + id + "_" + k + "_t0";
                        if (!by[near].ContainsKey(0)) {   // its square isn't used by a new shape, so it needs the picture by itself
                            var p = Sets.Find(setDir, k + "_t00.png");
                            colour = "Resource_" + x + "_" + k + "_t0";
                            TextureFile.ToDds(p, p[..^4] + "_alpha.png", PictureNote.Of(p).Srgb, Path.Combine(dir, k + "_t00.dds"));
                            Res("\n[" + colour + "]\nfilename = " + k + "_t00.dds\n");
                        }
                        ini.Append(over.Replace("handling = skip\n", "").Replace("@TEX@", "ps-t0 = " + colour + "\n"));
                        Res(rs);
                        notes?.AddRange(nt);
                    }
                } else if (skip.Contains(m))
                    ini.Append("handling = skip\n");
                else if (shape.TryGetValue(m, out var sh)) {
                    var (over, rs, nt) = sh.m.Build(sh.e, dir, x, !mine.Contains(m));
                    ini.Append(over.Replace("@TEX@", tex.ToString()));
                    Res(rs);
                    notes?.AddRange(nt);
                } else if (hide.TryGetValue(m, out var gone)) {
                    var (over, rs) = Hiding.Build(Hiding.Split(Shapes.Load(setDir).First(q => q.Id == m.ToString("x8"))), gone, tex.ToString(), dir, x);
                    ini.Append(over);
                    Res(rs);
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
        var root = Path.GetFullPath(Mods.Root(s)).TrimEnd('\\') + "\\";
        f = Path.GetFullPath(f);   // with .. in it, it could start in the mods folder and end elsewhere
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
            var note = PictureNote.Of(p);
            var f = note.File_;
            f = Home(s, f) ?? throw new UserError(Path.GetFileName(f) + " isn't in its mod any more. Open the mod's pictures again.");
            KeepOriginal(s, f);
            TextureFile.ToDds(p, p[..^4] + "_alpha.png", note.Srgb, f);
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
