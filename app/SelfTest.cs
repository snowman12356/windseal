using System.IO.Compression;
namespace WwmTool;
// runs on a throwaway copy: <dir>\game\Win64r and <dir>\mods
static class SelfTest {
    static StreamWriter o;
    static int bad;

    static void T(string n, bool ok, string more = "") {

        o.WriteLine((ok ? "ok    " : "FAIL  ") + n + (more == "" ? "" : "  [" + more + "]"));
        o.Flush();
        if (!ok)
            bad++;
    }

    static bool Throws(Action a) {
        try {
            a();
            return false;
        } catch { return true; }
    }

    static MainForm Form() => new() { StartPosition = FormStartPosition.Manual, Location = new(-4000, 0), ShowInTaskbar = false };

    public static int Run(string d) {
        o = new(Path.Combine(d, "selftest.txt"));
        try {
            var w = Path.Combine(d, "game", "Win64r");
            var s = new Settings {
                Win64r = w, ModsDir = LoaderIni.ModsDir(w), TexturesDir = Path.Combine(d, "my pictures"),
                BackupsDir = Path.Combine(d, "my backups"), RemovedDir = Path.Combine(d, "my removed")
            };
            T("mods folder read from the ini", s.ModsDir == Path.Combine(d, "mods"), s.ModsDir);
            bool run = Game.Running;
            T("real game closed (needed by the rest)", !run);
            if (run)
                return 1;
            var found = Game.Find();
            T("finds the real game through Steam", found != null, found);
            T("reads its build number", Game.Build(found ?? "") != "", Game.Build(found ?? ""));
            var l = Mods.List(s);
            T("lists the mods", l.Count == 2, string.Join(" / ", l.Select(m => m.Name + ": " + string.Join(", ", m.Keys))));
            var h = l.First(m => m.Name == "HideUI");
            Mods.Set(s, h, false);
            T("turns a mod off", !Mods.List(s).First(m => m.Name == "HideUI").On && Directory.Exists(Path.Combine(d, "mods", "Mods", "DISABLED_HideUI")));
            Mods.Set(s, Mods.List(s).First(m => m.Name == "HideUI"), true);
            T("and back on", Mods.List(s).First(m => m.Name == "HideUI").On);
            Game.SetLoader(w, false);
            T("loader off", !Game.LoaderOn(w));
            Game.SetLoader(w, true);
            T("loader on", Game.LoaderOn(w));
            var z = Path.Combine(d, "New Hat.zip");
            File.Delete(z);
            using (var a = ZipFile.Open(z, ZipArchiveMode.Create)) {
                void E(string n, string t) {
                    using var q = new StreamWriter(a.CreateEntry(n).Open());
                    q.Write(t);
                }
                E("Hat/hat.ini", "[TextureOverride_Hat]\nhash = 0a1b2c3d\n[KeyHat]\nkey = no_modifiers 7\n");
                E("Hat/sub/x.dds", "x");
                E("Hat/evil.dll", "x");
                E("Hat/run.bat", "x");
                E("readme.txt", "x");
            }
            var (n1, sk) = Mods.Install(s, z);
            T("installs a zip", n1.SequenceEqual(new[] { "Hat" }) && File.Exists(Path.Combine(d, "mods", "Mods", "Hat", "sub", "x.dds")));
            T("leaves programs out", sk.Count == 2 && !File.Exists(Path.Combine(d, "mods", "Mods", "Hat", "evil.dll")), string.Join(",", sk));
            T("won't overwrite an installed mod", Throws(() => Mods.Install(s, z)));
            var z2 = Path.Combine(d, "slip.zip");
            File.Delete(z2);
            using (var a = ZipFile.Open(z2, ZipArchiveMode.Create)) {
                using var q = new StreamWriter(a.CreateEntry("../../escaped.ini").Open());
                q.Write("x");
            }
            T("refuses an archive that writes outside its folder", Throws(() => Mods.Install(s, z2)));
            var b = Backups.Make(s, "test");
            int count = Directory.GetFiles(s.ModsDir, "*", SearchOption.AllDirectories).Length;
            T("backup is complete", Directory.GetFiles(Path.Combine(b, "mods"), "*", SearchOption.AllDirectories).Length == count, count + " files");
            var kept = Mods.Remove(s, Mods.List(s).First(m => m.Name == "Hat"));
            T("remove keeps a copy", File.Exists(Path.Combine(kept, "hat.ini")) && Mods.List(s).Count == 2);
            File.AppendAllText(Path.Combine(w, "wwm_dx12.ini"), "; changed");
            Backups.Restore(s, b);
            T("restore brings everything back",
                Mods.List(s).Count == 3 && !File.ReadAllText(Path.Combine(w, "wwm_dx12.ini")).Contains("; changed") && Game.LoaderOn(w));
            T("restore saved the state before it", Backups.List(s).Count == 2);
            {
                var other = Path.Combine(s.Removed, "not a mod");
                Directory.CreateDirectory(other);
                File.SetAttributes(Path.Combine(kept, "hat.ini"), FileAttributes.ReadOnly);
                var g = Mods.Gone(s);
                T("empty lists only what was removed", g.Count == 1 && g[0] == kept, string.Join(",", g));
                Mods.Purge(s, g);
                T("empty deletes it for good and nothing else", !Directory.Exists(kept) && Directory.Exists(other) && Mods.Gone(s).Count == 0);
                Directory.Delete(other);
            }
            var t = Path.Combine(d, "tex");
            Directory.CreateDirectory(t);
            var px = new byte[48 + 8 * 4 * 4];
            System.Text.Encoding.ASCII.GetBytes("WWMTEX1").CopyTo(px, 0);
            BitConverter.GetBytes(8).CopyTo(px, 8);
            BitConverter.GetBytes(4).CopyTo(px, 12);
            BitConverter.GetBytes(98).CopyTo(px, 16);
            BitConverter.GetBytes(3).CopyTo(px, 20);
            for (int i = 48; i < px.Length; i++)
                px[i] = (byte)(i * 7);
            File.WriteAllBytes(Path.Combine(t, "t03_a.wwmtex"), px);
            File.WriteAllBytes(Path.Combine(t, "t03_b.wwmtex"), px);
            var tx = Tex_.Convert(t);
            T("export becomes one picture plus its extra data", tx.Count == 1 && File.Exists(tx[0].Png) && File.Exists(tx[0].AlphaPng ?? ""));
            var md = Path.Combine(d, "mods", "Mods", "Made", Tex_.MakeMod(s, "My test!", "Made", 0x11223344, new[] { tx[0].Png }));
            var dd = File.ReadAllBytes(Path.Combine(md, "t03.dds"));
            T("picture → mod keeps every pixel", dd.AsSpan(148, 128).SequenceEqual(px.AsSpan(48)));
            T("dds size and small versions", dd.Length == 148 + (32 + 8 + 2 + 1) * 4 && BitConverter.ToInt32(dd, 28) == 4, dd.Length + " bytes");
            T("mod text", File.ReadAllText(Path.Combine(md, "My_test.ini")).Contains("hash = 11223344") && Mods.List(s).Any(m => m.Meshes.Contains(0x11223344u)));
            T("warns about two mods on one mesh", Throws(() => Tex_.MakeMod(s, "Other", "", 0x11223344, new[] { tx[0].Png })));
            var r = new Random(1);
            bool all = true;
            int most = 0;
            foreach (int n in new[] { 1, 2, 3, 100, 1777, 4096 }) {
                var ids = Enumerable.Range(1, n).Select(i => (uint)i * 7919).ToList();
                for (int k = 0; k < 40; k++) {
                    var want = ids[r.Next(n)];
                    var f = new Finder(ids);
                    int q = 0;
                    while (!f.Done) {
                        f.Answer(f.Half.Contains(want));
                        q++;
                    }
                    most = Math.Max(most, q);
                    all &= f.Left.Count == 1 && f.Left[0] == want;
                }
            }
            T("finder always finds it", all, "at most " + most + " questions for 4,096 meshes");
            T("groups show up", Mods.List(s).First(m => m.Name == "My test!").Group == "Made");
            var mt = Mods.List(s).First(m => m.Name == "My test!");
            Mods.Move(s, mt, "Outfits\\Red", "Red one", true);
            T("moves to a nested group and renames",
                Mods.List(s).Any(m => m.Group == "Outfits\\Red" && m.Name == "Red one") && !Directory.Exists(Path.Combine(d, "mods", "Mods", "Made")));
            mt = Mods.List(s).First(m => m.Name == "Red one");
            T("a mod can't be a group", Throws(() => Mods.Move(s, mt, "HideUI", "x", true)));
            T("bad names refused", Throws(() => Mods.Move(s, mt, "", "DISABLED_x", true)) && Throws(() => Mods.Blank(s, " ", "", "")));
            T("name can't leave the folder", !File.Exists(Path.Combine(d, "x")) && Mods.Clean("..\\..\\x") == "....x");
            T("clean mod has no mistakes", Mods.Check(s, mt).Count == 0, string.Join("; ", Mods.Check(s, mt)));
            Mods.AddKey(s, mt, "F6");
            mt = Mods.List(s).First(m => m.Name == "Red one");
            var it = File.ReadAllText(mt.Inis[0]);
            T("adds an on/off key",
                mt.RawKeys.Contains("F6") && it.Contains("if $on == 1\nps-t3") && it.Contains("endif\n\n[Resource") && Mods.Check(s, mt).Count == 0,
                it.Replace("\n", " ~ "));
            T("no second key on top", Throws(() => Mods.AddKey(s, mt, "F7")));
            var bl = Mods.Read(Mods.Blank(s, "Try me", "", ""), "");
            T("empty mod is flagged as unfinished", Mods.Check(s, bl).Any(x => x.Contains("still empty")));
            File.AppendAllText(bl.Inis[0], "\nps-t0 = Resource_nope\n[Resource_b]\nfilename = gone.dds\nif $x\n");
            var ck = Mods.Check(s, bl);
            T("finds typos and missing files", ck.Any(x => x.Contains("Resource_nope")) && ck.Any(x => x.Contains("gone.dds")) && ck.Any(x => x.Contains("endif")),
                string.Join("; ", ck));
            T("swaps a mesh ID", Mods.SwapId(bl, 0, 0xabcdef12) == 1 && Mods.Read(bl.Dir, "").Meshes[0] == 0xabcdef12);
            var keptIni = Directory.GetFiles(IniText.History(bl, bl.Inis[0]), "*.ini");
            T("and keeps the .ini as it was", keptIni.Length == 1 && File.ReadAllText(keptIni[0]).Contains("hash = 00000000"), keptIni.Length + " kept");
            Mods.SwapId(bl, 0x12345678, 1);
            T("nothing swapped, nothing kept", Directory.GetFiles(IniText.History(bl, bl.Inis[0]), "*.ini").Length == 1);
            var offIni = Path.Combine(bl.Dir, "disabled other.ini");
            var offDir = Path.Combine(bl.Dir, "DISABLED_sub", "x.ini");
            Directory.CreateDirectory(Path.GetDirectoryName(offDir));
            foreach (var x in new[] { offIni, offDir })
                File.WriteAllText(x, "[TextureOverride_Q]\nhash = 0badf00d\n[KeyQ]\nkey = F9\n");
            var rb = Mods.Read(bl.Dir, "");
            T("an .ini named DISABLED is left out, as the game does",
                rb.Inis.Length == 1 && rb.AllInis.Length == 3 && !rb.Meshes.Contains(0x0badf00d) && rb.RawKeys.Count == 0 && Mods.SwapId(rb, 0x0badf00d, 5) == 0
                    && File.ReadAllText(offIni).Contains("0badf00d"));
            File.Delete(offIni);
            Directory.Delete(Path.GetDirectoryName(offDir), true);
            foreach (var n in new[] { "DISABLED Cap", "disabledCape" }) {
                var cd = Path.Combine(d, "mods", "Mods", n);
                Directory.CreateDirectory(cd);
                File.WriteAllText(Path.Combine(cd, "c.ini"), "[TextureOverride_C]\nhash = 0c0c0c0c\n");
                var bare = n[8..].Trim();
                var cm = Mods.List(s).FirstOrDefault(m => m.Name == bare);
                T("\"" + n + "\" counts as off", cm is { On: false });
                T("its name is taken", Throws(() => Mods.Blank(s, bare, "", "")));
                Mods.Set(s, cm, true);
                T("and it can be turned on", Mods.List(s).First(m => m.Name == bare).On && !Directory.Exists(cd));
                Mods.Remove(s, Mods.List(s).First(m => m.Name == bare));
            }
            Mods.Duplicate(s, mt, "Red two");
            T("copy starts off, clash is reported",
                !Mods.List(s).First(m => m.Name == "Red two").On && Mods.Check(s, Mods.List(s).First(m => m.Name == "Red two")).Any(x => x.Contains("same mesh")));
            var zp = Path.Combine(d, "share.zip");
            Mods.Pack(mt, zp);
            Mods.Remove(s, mt);
            var back = Mods.Install(s, zp, "Shared");
            T("pack, remove, add again", back.names.Single() == "Red one" && Mods.List(s).Any(m => m.Group == "Shared"));
            var dt = Path.Combine(d, "dds");
            Directory.CreateDirectory(dt);
            foreach (var f in Directory.GetFiles(Path.Combine(d, "samples"), "*.dds")) {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Tex_.DdsToPng(f, Path.Combine(dt, Path.GetFileNameWithoutExtension(f) + ".png"), null);
                T("reads " + Path.GetFileName(f), true, sw.ElapsedMilliseconds + " ms");
            }
            var pm = Path.Combine(d, "mods", "Mods", "Pics");
            Directory.CreateDirectory(pm);
            File.WriteAllText(Path.Combine(pm, "p.ini"), "[Resource_a]\nfilename = bc7.dds\n");
            File.Copy(Path.Combine(d, "samples", "bc7.dds"), Path.Combine(pm, "bc7.dds"));
            var op = Tex_.OpenMod(s, Mods.List(s).First(m => m.Name == "Pics"));
            var o1 = Dds.Read(Path.Combine(pm, "bc7.dds"), out int aw, out int ah, out _);
            Tex_.SaveBack(s, new[] { Path.Combine(op, "bc7.png") });
            var o2 = Dds.Read(Path.Combine(pm, "bc7.dds"), out int bw, out _, out _);
            T("mod picture → png → back is identical", o1.AsSpan().SequenceEqual(o2) && aw == bw, aw + " wide");
            T("its original is kept", File.Exists(Path.Combine(d, "my backups", "Original pictures", "Pics", "bc7.dds")));
            File.WriteAllBytes(Path.Combine(d, "raw.rgba"), o1);
            var nd = Path.Combine(d, "new mods place");
            int before = Mods.List(s).Count;
            Folders.UseMods(s, nd);
            T("moves to a custom mods folder",
                LoaderIni.ModsDir(w) == nd && s.ModsDir == nd && Mods.List(s).Count == before && Directory.Exists(Path.Combine(d, "mods")));
            T("refuses a folder with other things in it", Throws(() => Folders.UseMods(s, d)));
            {
                var ini = Path.Combine(w, "wwm_dx12.ini");
                var was = File.ReadAllText(ini);
                var x64 = Path.Combine(d, "日本 é.dll");
                File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), x64, true);
                var x86 = Path.Combine(d, "old.dll");
                File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "version.dll"), x86, true);
                var fake = Path.Combine(d, "d3d11.dll");
                File.Copy(x64, fake, true);
                File.WriteAllText(Path.Combine(d, "text.dll"), "x");
                T("reads a list of DLLs", Extras.Read("\r\n \"" + x64 + "\" \r\n" + x64 + "\r\n").SequenceEqual(new[] { x64 }));
                foreach (var bad in new[] { x86, fake, Path.Combine(d, "text.dll"), Path.Combine(d, "gone.dll"), "version.dll", Path.Combine(d, "share.zip") })
                    T("refuses " + Path.GetFileName(bad), Throws(() => Extras.Read(bad)));
                LoaderIni.SetDlls(w, new() { x64, x86 });
                T("DLLs are saved for the loader", LoaderIni.Dlls(w).SequenceEqual(new[] { x64, x86 }) && LoaderIni.ModsDir(w) == s.ModsDir);
                LoaderIni.SetDlls(w, new() { x86 });
                T("and replaced", LoaderIni.Dlls(w).SequenceEqual(new[] { x86 }));
                LoaderIni.SetDlls(w, new());
                T("and taken out, with the rest as it was", File.ReadAllText(ini) == was);
                var bat = Path.Combine(d, "my run.bat");
                File.WriteAllText(bat, "echo %CD%> ran.txt\r\nexit 3\r\n");
                foreach (var c in new[] { bat, "\"" + bat + "\"" }) {
                    var ran = Path.Combine(d, "ran.txt");
                    File.Delete(ran);
                    using var p = Extras.Run(c, w);
                    p.WaitForExit(10000);
                    T("runs a file with a space in its name", p.ExitCode == 3 && File.Exists(ran) && File.ReadAllText(ran).Trim() == d);
                }
                using (var p = Extras.Run("echo a b>\"" + Path.Combine(d, "two words.txt") + "\" && exit 4", w)) {
                    p.WaitForExit(10000);
                    T("runs a whole command", p.ExitCode == 4 && File.ReadAllText(Path.Combine(d, "two words.txt")).Trim() == "a b");
                }
            }
            T("Steam's saved DirectX choice", Game.SavedDirectX() != null, "DirectX " + (Game.SavedDirectX() == 1 ? 12 : 11));
            if (File.Exists(Path.Combine(Settings.Home, "settings.json")))
                File.Delete(Path.Combine(Settings.Home, "settings.json"));
            {
                HashSet<uint> S(params uint[] x) => x.ToHashSet();
                var g = MainForm.OutfitOf(S(1, 2, 3), new() { S(1, 2, 8, 9), S(1, 8, 9, 50), S(1, 3, 8, 9), S(2, 8, 9), S(1, 8) });
                T("outfit = new and steady, passers-by ignored", g.OrderBy(x => x).SequenceEqual(new uint[] { 8, 9 }), string.Join(",", g));
            }
            using var m1 = Form();
            m1.Shown += async (_,
                _) => {
                    try {
                        await m1.Shots(d);
                        T("window opens and draws every page", true);
                    } catch (Exception e) {
                        T("window", false,
                    e.ToString());
                    }
                    m1.Close();
                };
            Application.Run(m1);
        } catch (Exception e) { T("unexpected error", false, e.ToString()); }
        o.WriteLine(bad == 0 ? "ALL OK" : bad + " FAILED");
        o.Dispose();
        return bad;
    }

    // write a shape for Blender, or read one back: --meshtest out|back <set folder>
    public static int Mesh(string what, string d) {
        o = new(Path.Combine(d, "mesh_" + what + ".txt"));
        try {
            var s = new Settings();
            if (what == "make")
                Synthetic(d);
            if (what is "make" or "out") {
                T("shapes written", Shapes.Write(s, d) > 0);
                foreach (var m in Shapes.Load(d))
                    o.WriteLine("      " + m.Id + ": " + m.Count + " points, " + m.Index.Length / 3 + " triangles, ranges "
                        + string.Join(" ", m.Ranges.Select(r => r.First + "+" + r.Count)) + ", format "
                        + string.Join(" ", m.Els.Select(e => e.Sem + e.Idx + ":" + e.Fmt + "@" + e.Slot + "/" + e.Off)) + ", skinned " + m.Skinned + ", moving "
                        + m.Moving);
                File.WriteAllText(Path.Combine(d, "open in blender.py"), Shapes.Script(d));
            }
            if (what == "back") {
                var t = Path.Combine(d, "built");
                Directory.CreateDirectory(t);
                foreach (var (m, e) in Shapes.Load(d).Join(GameMesh.ReadGlb(Shapes.Back(d)), m => m.Id, e => e.Id, (m, e) => (m, e))) {
                    var (over, res, notes) = m.Build(e, t, "x");
                    Compare(m, t);
                    o.WriteLine("      " + string.Join(" ", notes));
                }
                foreach (var f in Directory.GetFiles(t, "*.ib").OrderBy(x => x))
                    o.WriteLine("      " + Path.GetFileName(f) + " " + new FileInfo(f).Length);
                o.WriteLine("      changed: " + string.Join(", ", Shapes.Changed(d, Shapes.Back(d)).Select(x => x.m.Id)));
            }
        } catch (Exception e) { T("mesh", false, e.ToString()); }
        o.Dispose();
        return bad;
    }

    // are the rebuilt triangles the same as the game's, corner by corner?
    static void Compare(GameMesh m, string t) {
        var data = m.Slots.Select(x => File.ReadAllBytes(Path.Combine(t, m.Id + "_vb" + x.Slot + ".buf"))).ToArray();
        int n = data[0].Length / m.Slots[0].Stride;
        var b = new GameMesh {
            Id = m.Id, Els = m.Els, B0 = m.B0, Count = n,
            Slots = m.Slots.Select((x, i) => new GameMesh.Sl { Slot = x.Slot, Stride = x.Stride, Data = data[i] }).ToList()
        };
        List<string> Tri(GameMesh g, IEnumerable<uint[]> ix, GameMesh.Rg r, bool deep) {
            var l = new List<string>();
            foreach (var q in ix)
                for (int i = r.First; i + 2 < r.First + r.Count; i += 3) {
                    var c = new[] { q[i], q[i + 1], q[i + 2] };
                    if (c[0] == c[1] || c[1] == c[2] || c[0] == c[2])
                        continue;
                    var k = c.Select(v => {
                        var p = g.Pos((int)v);
                        var u = g.El("TEXCOORD") != null ? g.Uv((int)v, 0)
                        : default;
                        var f = $"{MathF.Round(p.X, 4) + 0f:0.0000} {MathF.Round(p.Y, 4) + 0f:0.0000} {MathF.Round(p.Z, 4) + 0f:0.0000} {MathF.Round(u.X, 3) + 0f:0.000}";
                        if (deep
                        && g.Skinned) {
                            var (j, w2) = g.Skin((int)v);
                            f += " "
                        + string.Join(",", j.Zip(w2).Where(z => z.Second > .02f).OrderBy(z => z.First).Select(z => z.First));
                        }
                        return f;
                    })
                        .ToArray();
                    int a = Array.IndexOf(k, k.Min(StringComparer.Ordinal));
                    l.Add(k[a] + "|" + k[(a + 1) % 3] + "|" + k[(a + 2) % 3]);
                }
            l.Sort(StringComparer.Ordinal);
            return l;
        }
        var ibs = Directory.GetFiles(t, m.Id + "_*.ib")
            .Select(f => { var x = File.ReadAllBytes(f); var q = new uint[x.Length / 4]; Buffer.BlockCopy(x, 0, q, 0, x.Length); return q; }).ToList();
        foreach (var r in m.Ranges) {
            var a = Tri(m, new[] { m.Index }, r, true);
            var c = Tri(b, ibs, r, true);
            int same = a.Intersect(c).Count();
            T(m.Id + " part at " + r.First + ": same triangles, winding, UVs and bones", a.SequenceEqual(c),
                a.Count + " before, " + c.Count + " after, " + same + " identical");
        }
        double nd = 0, td = 0;
        int nn = 0;
        var by = new Dictionary<string, int>();
        string K(GameMesh g, int v) {
            var p = g.Pos(v);
            var u = g.El("TEXCOORD") != null ? g.Uv(v, 0) : default;
            return $"{p.X:0.0000} {p.Y:0.0000} {p.Z:0.0000} {u.X:0.000} {u.Y:0.000}";
        }
        for (int i = 0; i < m.Count; i++)
            by[K(m, i)] = i;
        for (int i = 0; i < n; i++)
            if (by.TryGetValue(K(b, i), out var o1)) {
                nn++;
                nd = Math.Max(nd, (b.Dir(b.El("NORMAL"), i) - m.Dir(m.El("NORMAL"), o1)).Length());
                if (m.El("TANGENT") is { } te)
                    td = Math.Max(td, (b.Dir(te, i) - m.Dir(te, o1)).Length());
            }
        T(m.Id + " normals and tangents kept", nn > 0 && nd < .03 && td < .05,
            nn + " points matched, worst normal " + nd.ToString("0.0000") + ", worst tangent " + td.ToString("0.0000"));
    }

    // two made-up meshes in the two vertex formats the game uses: plain and packed
    static void Synthetic(string d) {
        Directory.CreateDirectory(Path.Combine(d, "shape"));
        foreach (bool packed in new[] { false, true }) {
            int R = 24, C = 32;
            var id = packed ? "0badcafe" : "0a1b2c3d";
            using var w = new BinaryWriter(File.Create(Path.Combine(d, "shape", id + ".wwmmesh")));
            var els = packed
                ? new (string, int, int, int, int)[] { ("POSITION", 0, 87, 0, 0), ("COLOR", 0, 87, 0, 4), ("NORMAL", 0, 28, 0, 8), ("TEXCOORD", 0, 35, 0, 12),
                ("TEXCOORD", 1, 35, 0, 16), ("TANGENT", 0, 13, 1, 0), ("BINORMAL", 0, 13, 1, 8), ("BLENDWEIGHT", 0, 28, 2, 0), ("BLENDINDICES", 0, 30, 2, 4) }
                : new (string, int, int, int, int)[] { ("POSITION", 0, 6, 0, 0), ("COLOR", 0, 87, 0, 12), ("NORMAL", 0, 28, 0, 16), ("TEXCOORD", 0, 16, 0, 20),
                ("TEXCOORD", 1, 16, 0, 28), ("TANGENT", 0, 13, 1, 0), ("BINORMAL", 0, 13, 1, 8), ("BLENDWEIGHT", 0, 28, 2, 0), ("BLENDINDICES", 0, 30, 2, 4) };
            int n = (R + 1) * (C + 1), s0 = packed ? 20 : 36;
            var ix = new List<uint>();
            for (int r = 0; r < R; r++)
                for (int c = 0; c < C; c++) {
                    uint a = (uint)(r * (C + 1) + c), b = a + 1, e = a + (uint)C + 1, f = e + 1;
                    ix.AddRange(new[] { a, b, e, b, f, e });
                }
            int cut = ix.Count / 2 / 3 * 3;
            w.Write(System.Text.Encoding.ASCII.GetBytes("WWMMESH1"));
            foreach (var x in new[] { els.Length, 3, ix.Count * 2, 2, 2, 1, 0, 0 })
                w.Write(x);
            foreach (var (sem, i, f, sl, off) in els) {
                var q = new byte[32];
                System.Text.Encoding.ASCII.GetBytes(sem).CopyTo(q, 0);
                w.Write(q);
                w.Write(i);
                w.Write(f);
                w.Write(sl);
                w.Write(off);
                w.Write(0);
            }
            foreach (var (k, st) in new[] { (0, s0), (1, 16), (2, 8) }) {
                w.Write(k);
                w.Write(st);
                w.Write(st * n);
                w.Write(0);
            }
            w.Write(cut);
            w.Write(0);
            w.Write(0);
            w.Write(ix.Count - cut);
            w.Write(cut);
            w.Write(0);
            var b0 = new float[148];
            b0[72] = -.5f;
            b0[73] = 0;
            b0[74] = -.5f;
            b0[76] = .5f;
            b0[77] = 2;
            b0[78] = .5f;
            b0[80] = packed ? 2 : 0;
            b0[81] = packed ? 1 : 0;
            foreach (var x in b0)
                w.Write(x);
            var v0 = new byte[s0 * n];
            var v1 = new byte[16 * n];
            var v2 = new byte[8 * n];
            for (int r = 0; r <= R; r++)
                for (int c = 0; c <= C; c++) {
                    int v = r * (C + 1) + c;
                    float a = c * MathF.Tau / C, rad = .2f + .1f * MathF.Sin(r * .4f);
                    var P = new System.Numerics.Vector3(MathF.Cos(a) * rad, r * 1.6f / R + .1f, MathF.Sin(a) * rad);
                    var N = new System.Numerics.Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                    var U = new System.Numerics.Vector2((float)c / C, 1 - (float)r / R);
                    void W(int slot, int off, int f, System.Numerics.Vector4 q) =>
                        Fmt.Write(slot == 0 ? v0 : slot == 1 ? v1 : v2, v * (slot == 0 ? s0 : slot == 1 ? 16 : 8) + off, f, q);
                    if (packed) {
                        uint qx = (uint)MathF.Round((P.X + .5f) * 2047), qy = (uint)MathF.Round(P.Y / 2 * 1023), qz = (uint)MathF.Round((P.Z + .5f) * 2047);
                        W(0, 0, 87, new((qz & 255) / 255f, (qy & 255) / 255f, (qx & 255) / 255f, ((qx >> 8) << 5 | (qy >> 8) << 3 | qz >> 8) / 255f));
                        W(0, 4, 87, new(.2f, .4f, .6f, 1));
                        W(0, 8, 28, new((N + System.Numerics.Vector3.One) / 2, 0));
                        W(0, 12, 35, new((U.X + .5f) / 2, (U.Y + .5f) / 2, 0, 0));
                        W(0, 16, 35, new(.5f, .5f, 0, 0));
                    } else {
                        W(0, 0, 6, new(P, 1));
                        W(0, 12, 87, new(.2f, .4f, .6f, 1));
                        W(0, 16, 28, new((N + System.Numerics.Vector3.One) / 2, 0));
                        W(0, 20, 16, new(U.X, U.Y, 0, 0));
                        W(0, 28, 16, new(U.Y, U.X, 0, 0));
                    }
                    W(1, 0, 13, new(-MathF.Sin(a), 0, MathF.Cos(a), 0));
                    W(1, 8, 13, new(0, -1, 0, 0));
                    float t = (float)r / R * 6;
                    int j = Math.Min(5, (int)t);
                    float k = t - j;
                    int wa = (int)MathF.Round((1 - k) * 255);
                    W(2, 0, 28, new(wa / 255f, (255 - wa) / 255f, 0, 0));
                    W(2, 4, 30, new(j, j + 1, 0, 0));
                }
            w.Write(v0);
            w.Write(v1);
            w.Write(v2);
            foreach (var x in ix)
                w.Write((ushort)x);
        }
    }

    public static int Hunt(string d, string send = null, string edit = null) {
        o = new(Path.Combine(d, "hunttest.txt"));
        try {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            MainForm.Note = x => { o.WriteLine(sw.ElapsedMilliseconds + " ms " + x); o.Flush(); };
            MainForm.Fault = e => { o.WriteLine(e); o.Flush(); };
            using var f = Form();
            f.Shown += async (_,
                _) => {
                    try {
                        if (send != null)
                            await f.ShapeFlow(d, 0xb08e2121, send, edit, MainForm.Note);
                        else
                            await f.Flow(d, 0xb08e2121,
                    MainForm.Note);
                    } catch (Exception e) { o.WriteLine(e); bad++; }
                    f.Close();
                };
            Application.Run(f);
        } catch (Exception e) { o.WriteLine(e); bad++; }
        o.Dispose();
        return bad;
    }
}
