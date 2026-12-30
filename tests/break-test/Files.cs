using System.Text;
namespace WwmTool;

public static partial class Drive {
    static string Seven(string args, string cwd) {
        var p = new System.Diagnostics.ProcessStartInfo((string)typeof(Mods).GetMethod("SevenZip", All).Invoke(null, null) ?? throw new Exception("this test needs 7-Zip"), args) {
            CreateNoWindow = true, UseShellExecute = false,
            WorkingDirectory = cwd,
            RedirectStandardOutput = true
        };
        using var q = System.Diagnostics.Process.Start(p);
        q.StandardOutput.ReadToEnd();
        q.WaitForExit();
        return q.ExitCode.ToString();
    }

    // everything about the mods folder: names, groups, installs, removing
    static void Run_mods() {
        var b = New("a");
        var s = b.S;
        // a preset picked while the mod is off
        Mods.Set(s, Find(b, "Body"), false);
        var off = Find(b, "Body");
        var c = Presets.Read(s, off).First(x => x.Values.Length == 3);
        Presets.Set(s, c, "2");
        Mods.Set(s, off, true);
        var on = Find(b, "Body");
        T("a preset chosen while a mod is off is used once it's on", Presets.Current(s, Presets.Read(s, on).First(x => x.Values.Length == 3)) == "2",
            File.ReadAllText(Path.Combine(b.Mods, "d3dx_user.ini")));
        // presets survive a rename and a move to a group
        c = Presets.Read(s, on).First(x => x.Values.Length == 3);
        Presets.Set(s, c, "0");
        Mods.Move(s, on, "Bodies", "Body B", true);
        var mv = Find(b, "Body B");
        T("a preset choice survives renaming and grouping the mod", Presets.Current(s, Presets.Read(s, mv).First(x => x.Values.Length == 3)) == "0");
        // names
        var hat = Find(b, "Hat");
        var e = Err(() => Mods.Move(s, hat, "", "Hat.part", true));
        T("a name ending in .part doesn't make the mod vanish",
            e != null || Mods.List(s).Any(m => m.Name.StartsWith("Hat")), e);
        foreach (var d in Directory.GetDirectories(b.M(""), "*.part"))
            Directory.Move(d, b.M("Hat"));
        foreach (var n in new[] { "abc .", "abc. .", "  x  ", "a/b", "CON", "nul", "COM1", "aux.txt", new string('n', 300), "😀", "帽子", "a'b\"c", "%TEMP%", "#x;y=z",
            "[x]" }) {
            hat = Mods.List(s).First(m => m.Meshes.Contains(0x0a1b2c3du));
            var count = Mods.List(s).Count;
            e = Err(() => Mods.Move(s, hat, "", n, true));
            var after = Mods.List(s).FirstOrDefault(m => m.Meshes.Contains(0x0a1b2c3du));
            bool listed = after != null && Mods.List(s).Count == count
            && Err(() => { Mods.Set(s, after, false); Mods.Set(s, Mods.List(s).First(m => m.Meshes.Contains(0x0a1b2c3du)), true); }) == null;
            T("rename to \"" + (n.Length > 20 ? n[..20] + "…" : n) + "\" works or is refused clearly",
            listed && (e == null || Friendly(e)), e ?? after?.Name);
        }
        hat = Mods.List(s).First(m => m.Meshes.Contains(0x0a1b2c3du));
        if (hat.Name != "Hat")
            Mods.Move(s, hat, "", "Hat", true);
        e = Err(() => Mods.Move(s, Find(b, "Hat"), "Group.part", "Hat", true));
        T("a group ending in .part doesn't make the mod vanish",
            e != null || Find(b, "Hat") != null, e);
        if (Directory.Exists(b.M(@"Group.part\Hat")))
            Directory.Move(b.M(@"Group.part\Hat"), b.M("Hat"));
        // folders someone made by hand
        Mod(b, "DISABLED_", "[KeyX]\nkey = 9\n", "x.ini");
        T("a folder called just DISABLED_ doesn't break the list", Err(() => Mods.List(s)) == null, Err(() => Mods.List(s)));
        Directory.Delete(b.M("DISABLED_"), true);
        Mod(b, "Odd", "[Key]\nkey =\n[KeyY\nkey = =\n=\n[TextureOverrideZ]\nhash = zzz\nhash=\n");
        e = Err(() => {
            Mods.List(s);
            Mods.Check(s, Find(b, "Odd"));
        });
        T("a badly broken .ini doesn't break the list",
            e == null, e);
        Directory.Delete(b.M("Odd"), true);
        using (var lk = new FileStream(b.M(@"Hat\Hat.ini"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            e = Err(() => Mods.List(s));
            T("one .ini held open by another program doesn't hide every mod", e == null, e);
        }
        // read-only files, common in downloads
        foreach (var f in Directory.GetFiles(b.M("Hat")))
            File.SetAttributes(f, FileAttributes.ReadOnly);
        int had = Directory.GetFiles(b.M("Hat")).Length;
        e = Err(() => Mods.Remove(s, Find(b, "Hat")));
        T("removing a mod with read-only files works",
            e == null && !Directory.Exists(b.M("Hat")),
            e + "; files left " + (Directory.Exists(b.M("Hat")) ? Directory.GetFiles(b.M("Hat")).Length : 0) + " of " + had);
        T("and it can be emptied afterwards", Mods.Gone(s).Count == 1 && Err(() => Mods.Purge(s, Mods.Gone(s))) == null);
        // text encodings
        var lat = Mod(b, "Cafe", "");
        File.WriteAllBytes(Path.Combine(lat, "Cafe.ini"),
            Encoding.Latin1.GetBytes("; café\r\n[TextureOverride_C]\r\nhash = 11112222\r\nps-t0 = Resource_C\r\n\r\n[Resource_C]\r\nfilename = café.dds\r\n"));
        Dds4(Path.Combine(lat, "café.dds"), 4, 4);
        Mods.AddKey(s, Find(b, "Cafe"), "F6");
        var raw = File.ReadAllBytes(Path.Combine(lat, "Cafe.ini"));
        T("adding a key keeps accented letters in an old .ini",
            Encoding.UTF8.GetString(raw).Contains("café.dds"), Encoding.UTF8.GetString(raw));
        T("adding a key keeps Windows line endings", Encoding.Latin1.GetString(raw).Replace("\r\n", "").IndexOf('\n') < 0);
        Mod(b, "Shader", "[ShaderOverride_S]\nhash = 8578c65abaf0f97b\nhandling = skip\n");
        e = Err(() => Mods.AddKey(s, Find(b, "Shader"), "F7"));
        var st = File.ReadAllText(b.M(@"Shader\Shader.ini"));
        T("a key added to a shader mod really switches it", Friendly(e) || st.Contains("if $on == 1\nhandling"), e ?? st);
        Mod(b, "Left out", "[TextureOverride_L]\nhash = 33334445\nmatch_first_vertex = 5\nhandling = skip\n[CustomShaderL]\nhs = a.hlsl\no0 = set_viewport bb\ngs = null\ndepth_enable = false\n[KeyL]\nkey = F9\ntransition = 200\ndelay = 0\n[PresetL]\n$x = 1\n");
        var lo = Mods.Check(s, Find(b, "Left out"));
        T("what the loader can't do is named, and what makes no difference isn't", lo.Count(x => x.Contains("can't do")) == 4 && new[] { "match_first_vertex = 5", "hs = a.hlsl", "transition = 200", "[Preset]" }.All(x => lo.Any(y => y.Contains(x))), string.Join(" | ", lo));
        Mods.Delete(Find(b, "Left out").Dir);
        Mod(b, "Filter", "[TextureOverride_F]\nhash = 33334444\nfilter_index = 3\nhandling = skip\nmatch_first_index = 5\n");
        Mods.AddKey(s, Find(b, "Filter"), "F8");
        st = File.ReadAllText(b.M(@"Filter\Filter.ini")).Replace("\r", "");
        T("settings like filter_index stay outside the on/off part", st.IndexOf("filter_index") < st.IndexOf("if $on"), st);
        T("so do match lines written after the commands",
            st.IndexOf("match_first_index") < st.IndexOf("if $on") || st.IndexOf("match_first_index") > st.IndexOf("endif"), st);
        Mod(b, "Paren", "[TextureOverride_P]\nhash = 55556666\nif($x==1)\nhandling = skip\nendif\n");
        T("if( without a space isn't reported as a mistake",
            Mods.Check(s, Find(b, "Paren")).Count == 0, string.Join("; ", Mods.Check(s, Find(b, "Paren"))));
        // a mod that names itself
        Mod(b, "Spaced", "namespace = my\\space\n[Constants]\nglobal persist $v = 1\n[KeyV]\nkey = 8\ntype = cycle\n$v = 1,2,3\n");
        T("a mod with its own namespace saves presets under that name",
            Presets.Read(s, Find(b, "Spaced")).Single().UserName.Equals("$\\my\\space\\v", StringComparison.OrdinalIgnoreCase),
            Presets.Read(s, Find(b, "Spaced")).Single().UserName);
        // same name in two groups
        Mod(b, @"G1\Twin", "[TextureOverride_1]\nhash = 77770001\n");
        Mod(b, @"G2\Twin", "[TextureOverride_2]\nhash = 77770002\n");
        T("same name in two groups are two mods", Mods.List(s).Count(m => m.Name == "Twin") == 2);
        Mods.Set(s, Mods.List(s).First(m => m.Group == "G1"), false);
        Directory.CreateDirectory(b.M(@"G1\Twin"));
        File.WriteAllText(b.M(@"G1\Twin\x.ini"), "a=b");
        e = Err(() => Mods.Set(s, Mods.List(s).First(m => m.Group == "G1" && !m.On), true));
        T("on and off copies side by side are explained", Friendly(e), e);
        // packing
        var zp = Path.Combine(b.Dir, "pack.zip");
        File.WriteAllText(zp, "old");
        using (var hold = File.OpenRead(zp)) {
            e = Err(() => Mods.Pack(b.S, Find(b, "Body B"), zp));
        }
        T("packing over a zip that's in use fails without losing it", e != null && File.Exists(zp), e);
        e = Err(() => Mods.Pack(b.S, Find(b, "Body B"), zp));
        T("packing over an old zip works", e == null, e);
    }

    static void Run_install() {
        var b = New("a");
        var s = b.S;
        string e;
        var z = Zip(b, "two.zip", ("Red/Dress/a.ini", "[TextureOverride_A]\nhash = 00000001\n"),
            ("Blue/Dress/a.ini", "[TextureOverride_B]\nhash = 00000002\n"));
        e = Err(() => Mods.Install(s, z));
        var got = Mods.List(s).Where(m => m.Meshes.Contains(1u) || m.Meshes.Contains(2u)).ToList();
        T("a download with two mods of the same name installs both", got.Count == 2,
            (e ?? "") + " installed: " + string.Join(", ", got.Select(m => m.Name)));
        File.WriteAllText(Path.Combine(b.Dir, "bad.zip"), "this is not a zip");
        e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "bad.zip")));
        T("a damaged .zip gets a clear message", Friendly(e), e);
        File.WriteAllText(Path.Combine(b.Dir, "bad.rar"), "nope");
        e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "bad.rar")));
        T("a damaged .rar gets a clear message", Friendly(e), e);
        Png(Path.Combine(b.Dir, "photo.png"), 8, 8, Color.Red);
        e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "photo.png")));
        T("dropping a picture says what can be dropped", Friendly(e) && !e.Contains("7-Zip"), e);
        e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "gone.zip")));
        T("a file that has gone gets a clear message", Friendly(e), e);
        var z0 = Zip(b, "empty.zip");
        e = Err(() => Mods.Install(s, z0));
        T("an empty .zip gets a clear message", Friendly(e), e);
        // password-protected archives must not wait for a password nobody can type
        Seven("a -psecret -mhe=on locked.7z two.zip", b.Dir);
        var t = Task.Run(() => Err(() => Mods.Install(s, Path.Combine(b.Dir, "locked.7z"))));
        bool done = t.Wait(9000);
        T("a password-protected .7z doesn't freeze the tool", done && Friendly(t.Result), done ? t.Result : "still waiting after 9 seconds");
        if (!done)
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("7z"))
                if ((DateTime.Now - p.StartTime).TotalSeconds < 20)
                    p.Kill();
        Seven("a -psecret locked.zip two.zip", b.Dir);
        int n0 = Mods.List(s).Count;
        e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "locked.zip")));
        T("a password-protected .zip gets a clear message",
            Friendly(e) && Mods.List(s).Count == n0, e);
        // a failed install must not leave half a mod
        var big = Zip(b, "half.zip", ("Half/a.ini", "[TextureOverride_H]\nhash = 0000000a\n"),
            ("Half/" + new string('d', 120) + "/" + new string('e', 110) + ".dds", "x"));
        e = Err(() => Mods.Install(s, big));
        T("an install that fails leaves nothing behind", e == null || Find(b, "Half") == null, e);
        var dis = Zip(b, "dis.zip", ("DISABLED_Cape/c.ini", "[TextureOverride_C]\nhash = 0000000b\n"));
        Mods.Install(s, dis);
        T("a mod zipped while off installs under its own name", Find(b, "Cape") != null);
        var self = b.M("Hat");
        e = Err(() => Mods.Install(s, self));
        T("dropping a mod that's already there is explained", Friendly(e), e);
        var loose = Zip(b, "Loose mod.zip", ("mod.ini", "[TextureOverride_L]\nhash = 0000000c\n"), ("tex/a.dds", "x"));
        Mods.Install(s, loose);
        T("a zip with loose files is named after the zip", Find(b, "Loose mod") != null && File.Exists(b.M(@"Loose mod\tex\a.dds")));
        var root = Zip(b, "whole.zip", ("Mods/Boots/b.ini", "[TextureOverride_B]\nhash = 0000000d\n"), ("d3dx.ini", "x"), ("dxgi.dll", "x"));
        var r = Mods.Install(s, root);
        T("a whole setup zip only gives its mods",
            r.names.SequenceEqual(new[] { "Boots" }) && File.ReadAllText(Path.Combine(b.Mods, "d3dx.ini")).Length > 100);
        var ro = Path.Combine(b.Dir, "ReadOnly");
        Directory.CreateDirectory(ro);
        File.WriteAllText(Path.Combine(ro, "r.ini"), "[TextureOverride_R]\nhash = 0000000e\nps-t0 = Resource_R\n[Resource_R]\nfilename = r.dds\n");
        File.SetAttributes(Path.Combine(ro, "r.ini"), FileAttributes.ReadOnly);
        Mods.Install(s, ro);
        e = Err(() => { Mods.AddKey(s, Find(b, "ReadOnly"), "F9"); });
        T("a mod from read-only files can still be changed", e == null, e);
    }

    static void Run_backup() {
        var b = New("a");
        var s = b.S;
        string e;
        var one = Backups.Make(s, "one");
        T("backup made", Backups.List(s).Count == 1);
        // the mods folder itself is what got lost
        Directory.Move(b.Mods, b.Mods + "-lost");
        e = Err(() => Backups.Restore(s, one));
        T("restore works when the mods folder is gone", e == null && Mods.List(s).Count == 3, e);
        if (!Directory.Exists(b.Mods))
            Directory.Move(b.Mods + "-lost", b.Mods);
        else
            Directory.Delete(b.Mods + "-lost", true);
        foreach (var f in Directory.GetFiles(b.M("Hat")))
            File.SetAttributes(f, FileAttributes.ReadOnly);
        e = Err(() => Backups.Restore(s, one));
        T("restore works over read-only files",
            e == null && !Directory.GetDirectories(b.Dir, "mods.old*").Any(),
            e + " left: " + string.Join(",", Directory.GetDirectories(b.Dir, "mods.old*").Select(Path.GetFileName)));
        foreach (var d in Directory.GetDirectories(b.Dir, "mods.old*")) {
            foreach (var f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(d, true);
        }
        // the game's settings file can't be written, and a scanner has a file open in whatever was restored so far
        File.WriteAllText(b.M(@"Hat\mine.txt"), "newer than the backup");
        using (new FileStream(Path.Combine(b.W, "wwm_dx12.ini"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
            FileStream scan = null;
            bool stop = false;
            var t = new Thread(() => {
                while (!stop)
                    if (Directory.GetDirectories(b.Dir, "mods.old*").Length > 0)
                        try {
                            scan = new FileStream(b.M(@"Hat\hat.dds"), FileMode.Open, FileAccess.Read, FileShare.Read);
                            return;
                        } catch (IOException) { }
            });
            t.Start();
            e = Err(() => Backups.Restore(s, one));
            stop = true;
            t.Join();
            scan?.Dispose();
        }
        T("a restore that fails leaves your mods as they were", e != null && File.Exists(b.M(@"Hat\mine.txt")) && Mods.List(s).Count == 3, e);
        T("and nothing beside them", !Directory.GetDirectories(b.Dir, "mods*").Any(d => d != b.Mods), string.Join(",", Directory.GetDirectories(b.Dir, "mods*").Select(Path.GetFileName)));
        T("and the game's settings", LoaderIni.ModsDir(b.W) == b.Mods, LoaderIni.ModsDir(b.W));
        File.Delete(b.M(@"Hat\mine.txt"));
        s.BackupsDir = b.Mods + " backups";
        e = Err(() => Backups.Make(s, "beside"));
        T("a backups folder beside the mods folder is allowed", e == null, e);
        s.BackupsDir = Path.Combine(b.Mods, "in");
        e = Err(() => Backups.Make(s, "inside"));
        T("one inside the mods folder is refused", Friendly(e), e);
        s.BackupsDir = "";
        // a backup that failed halfway, then another try in the same minute
        using (var lk = new FileStream(b.M(@"Hat\hat.dds"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            e = Err(() => Backups.Make(s, "locked"));
        int part = Directory.GetDirectories(s.Backup, "*.part").Length;
        var e2 = Err(() => Backups.Make(s, "locked"));
        T("a backup works right after one that failed", e != null && e2 == null, e + " | then " + (e2 ?? "fine") + " | leftovers " + part);
        T("a failed backup leaves no half copy", part == 0, part + " left");
        // no loader in the backup: a restore mustn't take the loader away from the game folder without a word
        var w = b.W;
        File.Move(Path.Combine(w, "dxgi.dll"), Path.Combine(b.Dir, "loader"));
        var bare = Backups.Make(s, "no loader");
        File.Move(Path.Combine(b.Dir, "loader"), Path.Combine(w, "dxgi.dll"));
        Backups.Restore(s, bare);
        T("restoring a backup made without a loader keeps the loader that's there", Game.LoaderKnown(w));
        if (!Game.LoaderKnown(w))
            File.Copy(Path.Combine(TestFiles, "dxgi.dll"), Path.Combine(w, "dxgi.dll"));
        Game.SetLoader(w, false);
        var offb = Backups.Make(s, "off");
        Game.SetLoader(w, true);
        Backups.Restore(s, offb);
        T("restoring a backup made with the loader off leaves it off", !Game.LoaderOn(w) && Game.LoaderKnown(w));
        Game.SetLoader(w, true);
        // both files there after a game repair or a new loader
        File.Copy(Path.Combine(w, "dxgi.dll"), Path.Combine(w, "dxgi.dll.off"));
        e = Err(() => Game.SetLoader(w, false));
        T("two copies of the loader are explained", Friendly(e), e);
        File.Delete(Path.Combine(w, "dxgi.dll.off"));
        // settings
        foreach (var (what, text) in new[] { ("empty", ""), ("cut short", "{\"Win64r\": \"C:"),
            ("nulls", "{\"Win64r\":null,\"ModsDir\":null,\"Names\":null,\"TexturesDir\":null,\"Paint\":null,\"Blender\":null,\"Removals\":null,\"LastBuild\":null}"),
            ("wrong types", "{\"Names\": 5}"),
            ("a list", "[]") }) {
            File.WriteAllText(Path.Combine(b.Home, "settings.json"), text);
            e = Err(() => {
                var q = Settings.Load();
                q.Label(5);
                _ = q.Textures + q.Backup + q.Removed;
                Mods.Gone(q);
                Shapes.FindBlender(q);
                q.Win64r = b.W;
                Game.Health(q);
            });
            T("settings.json that is " + what + " still opens", e == null, e);
        }
        s.Names["b08e2121"] = "Body";
        s.Save();
        File.WriteAllText(Path.Combine(b.Home, "settings.json"), File.ReadAllText(Path.Combine(b.Home, "settings.json"))[..^20]);
        Settings.Load();
        T("a damaged settings.json is kept aside, not lost",
            Directory.GetFiles(b.Home, "settings*").Length > 1, string.Join(",", Directory.GetFiles(b.Home).Select(Path.GetFileName)));
        s.Win64r = b.W;
        File.Move(Path.Combine(b.Dir, @"steamapps\appmanifest_3564740.acf"), Path.Combine(b.Dir, "acf"));
        var h = Game.Health(s);
        T("a missing Steam file isn't reported as a game update",
            !h.Any(x => !x.ok && x.text.Contains("has updated")), string.Join(" | ", h.Where(x => !x.ok).Select(x => x.text)));
        var h2 = Game.Health(new Settings { Win64r = Path.Combine(b.Dir, "nowhere") });
        T("the help for a missing game names a button that exists", !h2[0].text.Contains("Choose game folder below"), h2[0].text);
        // moving the mods folder
        e = Err(() => Folders.UseMods(s, b.Mods + "2"));
        T("a mods folder with a similar name is allowed", e == null && s.ModsDir == b.Mods + "2", e);
        e = Err(() => Folders.UseMods(s, Path.Combine(s.ModsDir, "Mods", "x")));
        T("one inside the current folder is refused", Friendly(e), e);
        e = Err(() => Folders.UseMods(s, Path.Combine(b.Dir, "モッズ")));
        T("a non-English path is fine", e == null, e);
        Folders.UseMods(s, b.Mods + "2");
        var ini = File.ReadAllText(Path.Combine(w, "wwm_dx12.ini"));
        File.WriteAllText(Path.Combine(w, "wwm_dx12.ini"), "[wwm-dx12]\n");
        e = Err(() => Folders.UseMods(s, b.Mods + "3"));
        T("no mods_dir line is explained", Friendly(e), e);
        T("and no stray copy is left behind", !Directory.Exists(b.Mods + "3"));
        File.WriteAllText(Path.Combine(w, "wwm_dx12.ini"), ini);
        // the pictures folder the loader reads must not end up inside the mods folder by the back door
        s.BackupsDir = Path.Combine(b.Dir, "later");
        Backups.Make(s, "x");
        e = Err(() => Folders.UseMods(s, Path.Combine(b.Dir, "later")));
        T("the backups folder can't become the mods folder", Friendly(e), e);
    }

    static void Run_pictures() {
        var b = New("a");
        var s = b.S;
        string e;
        string P(string n) => Path.Combine(b.Dir, n);
        // transparency
        Png(P("glass.png"), 16, 16, Color.FromArgb(80, 200, 10, 10), true);
        TextureFile.ToDds(P("glass.png"), null, false, P("glass.dds"));
        T("(how a picture's own transparency is stored)", true, "alpha byte " + File.ReadAllBytes(P("glass.dds"))[148 + 3]);
        foreach (var (w, h) in new[] { (1, 1), (3, 5), (1, 64), (100, 7) }) {
            Png(P("s.png"), w, h, Color.FromArgb(9, 99, 199));
            e = Err(() => {
                TextureFile.ToDds(P("s.png"), null, true, P("s.dds"));
                var px = Dds.Read(P("s.dds"), out int a, out int c, out _);
                if (a != w || c != h || px[0] != 9 || px[2] != 199)
                    throw new Exception("came back different");
            });
            T("a " + w + "×" + h + " picture survives there and back", e == null, e);
        }
        // damaged .dds files
        var good = File.ReadAllBytes(b.M(@"Hat\hat.dds"));
        var rnd = new Random(5);
        int odd = 0;
        string worst = "";
        for (int i = 0; i < 150; i++) {
            var x = (byte[])good.Clone();
            for (int k = 0; k < 1 + i % 6; k++)
                x[rnd.Next(4, 148)] = (byte)rnd.Next(256);
            if (i % 5 == 0)
                x = x[..rnd.Next(1, x.Length)];
            File.WriteAllBytes(P("f.dds"), x);
            e = Err(() => Dds.Read(P("f.dds"), out _, out _, out _));
            if (e != null && !Friendly(e)) {
                odd++;
                worst = e;
            }
        }
        T("150 damaged .dds files: each opens or is explained",
            odd == 0, odd + " raw errors, such as " + worst);
        File.WriteAllText(P("x.png"), "no");
        e = Err(() => TextureFile.ToDds(P("x.png"), null, false, P("x.dds")));
        T("a damaged .png is explained", Friendly(e),
            e);
        T("and leaves no broken .dds", !File.Exists(P("x.dds")));
        // editing a mod's own pictures
        var deep = Mod(b, "Deep", "[Resource_a]\nfilename = tex\\a.dds\n");
        Directory.CreateDirectory(deep + "\\tex");
        Dds4(deep + "\\tex\\a.dds", 8, 8, Color.Red);
        var deep2 = Mod(b, "Deep2", "[Resource_a]\nfilename = tex\\a.dds\n");
        Directory.CreateDirectory(deep2 + "\\tex");
        Dds4(deep2 + "\\tex\\a.dds", 8, 8, Color.Blue);
        var o1 = ModMaker.OpenMod(s, Find(b, "Deep"));
        var o2 = ModMaker.OpenMod(s, Find(b, "Deep2"));
        ModMaker.SaveBack(s, new[] { o1 + "\\a.png" });
        ModMaker.SaveBack(s, new[] { o2 + "\\a.png" });
        var kept = Directory.GetFiles(Path.Combine(s.Backup, "Original pictures"), "*.dds", SearchOption.AllDirectories);
        T("originals of two mods with the same picture names are both kept", kept.Length == 2,
            string.Join(", ", kept.Select(f => Path.GetRelativePath(s.Backup, f))));
        Mods.Set(s, Find(b, "Deep"), false);
        e = Err(() => ModMaker.SaveBack(s, new[] { o1 + "\\a.png" }));
        T("pictures in a subfolder save back after the mod is turned off", e == null, e);
        Mods.Set(s, Find(b, "Deep"), true);
        File.WriteAllText(deep + "\\tex\\broken.dds", "junk");
        int before = Directory.GetDirectories(s.Textures).Length;
        e = Err(() => o1 = ModMaker.OpenMod(s, Find(b, "Deep")));
        T("one unreadable picture doesn't stop the rest from opening", e == null && File.Exists(o1 + "\\a.png"), e);
        T("and no empty set is left behind", e == null || Directory.GetDirectories(s.Textures).Length == before);
        // damaged files from the loader
        Directory.CreateDirectory(P("tex"));
        foreach (var (n, w, h) in new[] { ("zero", 0, 0), ("neg", -4, -4), ("huge", 1 << 20, 1 << 20) }) {
            var x = new byte[48 + (w == -4 ? 64 : 0)];
            Encoding.ASCII.GetBytes("WWMTEX1").CopyTo(x, 0);
            BitConverter.GetBytes(w).CopyTo(x, 8);
            BitConverter.GetBytes(h).CopyTo(x, 12);
            File.WriteAllBytes(P("tex\\" + n + ".wwmtex"), x);
            e = Err(() => TextureFile.Small(P("tex\\" + n + ".wwmtex")));
            T("a preview with a bad size (" + n + ") is skipped", e == null, e);
        }
        e = Err(() => TextureFile.Convert(P("tex")));
        T("so are exports with bad sizes", e == null, e);
        T("and the log names them", new[] { "zero", "neg", "huge" }.All(n => Log.Tail(Log.At, 4000).Contains("damaged: " + n + ".wwmtex")), Log.Tail(Log.At, 300));
        // shapes
        Directory.CreateDirectory(P("shp"));
        Synthetic(P("shp"));
        T("made two shapes", Shapes.Write(new Settings(), P("shp")) == 2);
        var glb = File.ReadAllBytes(Shapes.Out(P("shp")));
        T("an untouched shape counts as unchanged", Shapes.Changed(P("shp"), Shapes.Out(P("shp"))).Count == 0);
        odd = 0;
        worst = "";
        for (int i = 0; i < 120; i++) {
            var x = (byte[])glb.Clone();
            int js = BitConverter.ToInt32(x, 12);
            for (int k = 0; k < 1 + i % 4; k++)
                x[rnd.Next(4, 20 + js)] = (byte)rnd.Next(32, 126);
            if (i % 4 == 0)
                x = x[..rnd.Next(1, x.Length)];
            File.WriteAllBytes(P("f.glb"), x);
            var t = Task.Run(() => Err(() => Shapes.Try(P("shp"), P("f.glb"))));
            if (!t.Wait(6000)) {
                odd++;
                worst = "never finished";
                break;
            }
            if (t.Result != null && !Friendly(t.Result)) {
                odd++;
                worst = t.Result;
            }
        }
        T("120 damaged .glb files: each is explained",
            odd == 0, odd + " raw errors, such as " + worst);
        var ms = File.ReadAllBytes(Directory.GetFiles(P("shp\\shape"))[0]);
        odd = 0;
        for (int i = 0; i < 80; i++) {
            var x = (byte[])ms.Clone();
            for (int k = 0; k < 2; k++)
                x[rnd.Next(8, 500)] = (byte)rnd.Next(256);
            if (i % 4 == 0)
                x = x[..rnd.Next(1, x.Length)];
            File.WriteAllBytes(P("f.wwmmesh"), x);
            e = Err(() => GameMesh.Load(P("f.wwmmesh"), "0a1b2c3d"));
            if (e != null && !Friendly(e)) {
                odd++;
                worst = e;
            }
        }
        T("80 damaged saved meshes: each is explained", odd == 0, odd + " raw errors, such as " + worst);
    }
}
