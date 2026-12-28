using System.Text;
namespace WwmTool;
// odd letters, numbers and names, in every place a mod can bring them in. Nothing here may stop the tool
public static partial class Drive {
    static readonly string[] OddNames = {
        "帽子", "모자 두번째", "着物カワイイ", "Шляпа", "Ελληνικά", "قبعة", "כובע", "หมวก", "टोपी", "Mũ đẹp", "ÅÄÖ åäö ß ẞ", "İstanbul ılık", "e\u0301te\u0301",
            "👘👩‍👩‍👧‍👦🇯🇵", "𠮷野家 𝔉𝔞𝔫𝔠𝔶",
        "١٢٣", "१२३", "１２３", "𝟙𝟚𝟛", "①②③ Ⅳ ½ ²", "2", "007", "-1", "1e999", "Owner's hat", "100% & more; {0} %s %n", "[Key] = $x", "#@!~`^()+=,.x",
            "a\u200Bb\uFEFFc", "\u202Egnp.exe", "ﷺ ﷽", "Z̸̢͓a̷͉l̶͇g̵̱o̶", "~", "x\u00A0y\u3000z" };

    static string Sec(string n) =>
        n.Replace("[", "")
            .Replace("]", ""); static string OMod(Box b, string p,
            string ini) {
        var d = b.M(p);
        Directory.CreateDirectory(d);
        IniText.Write(d + "\\m.ini", ini);
        return d;
    }
    static string OddIni(string n) =>
        "[Constants]\nglobal persist $v = 1\n[Key" + Sec(n) + "]\nkey = 8\ntype = cycle\n$v = 1, 2\n[TextureOverride_" + Sec(n)
            + "]\nhash = 0a0b0c0d\nif $v == 1\nps-t0 = Resource_" + Sec(n) + "\nendif\n[Resource_" + Sec(n) + "]\nfilename = " + n + ".dds\n";
    // everything the tool does with a list of mods by itself, without being asked
    static string Everything(Box b) =>
        Err(() => {
            var s = b.S;
            Mods.Straighten(s);
            var l = Mods.List(s);
            Mods.Fix(s);
            Order.Apply(s);
            l = Mods.List(s);
            Conflicts.Find(s,
            l);
            Mods.Groups(s);
            foreach (var m in l) {
                Mods.Check(s, m);
                foreach (var c in Presets.Read(s, m))
                    Presets.Current(s, c);
                ModKeys.Read(s, m);
            }
        });
    static void Raw(string dir, string ini) {
        Directory.CreateDirectory(@"\\?\" + dir);
        File.WriteAllText(@"\\?\" + dir + @"\m.ini", ini);
    }

    static void Run_oddnames() {
        var b = New("a");
        var s = b.S;
        int i = 0;
        foreach (var n in OddNames) {
            i++;
            string where = "", name = n;
            var e = Err(() => {
                where = "zip";
                var z = Pack8(b, "z" + i + ".zip", Encoding.UTF8, (n + "/" + n + ".ini", Encoding.UTF8.GetBytes(OddIni(n))),
                    (n + "/" + n + ".dds", File.ReadAllBytes(b.M(@"Hat\hat.dds"))));
                name = Mods.Install(s, z, "组 ١").names.Single();
                Mod F(string x) =>
                    Mods.List(s).Single(m => m.Name == x);
                var m = F(name);
                where = "read";
                if (Mods.Check(s, m).Where(x => !x.StartsWith("Changes the same") && !x.StartsWith("Uses the same"))
                    .ToList() is { Count: > 0 } c)
                    throw new Exception(string.Join(" | ", c));
                if (m.Meshes.Count != 1)
                    throw new Exception("mesh not read");
                where = "preset";
                Presets.Set(s, Presets.Read(s, m).Single(),
                    "2");
                if (!Presets.Is(s, Presets.Read(s, m).Single(), "2"))
                    throw new Exception("preset not kept");
                where = "off";
                Mods.Set(s, m, false);
                m = F(name);
                where = "rename";
                Mods.Move(s, m, "", name + " x",
                    true);
                m = F(name + " x");
                if (!Presets.Is(s, Presets.Read(s, m).Single(), "2"))
                    throw new Exception("preset lost by renaming");
                where = "key";
                var k = ModKeys.Read(s, m)
                    .Single();
                ModKeys.Change(m, k, "VK_F9");
                where = "id";
                if (Mods.SwapId(m, 0x0a0b0c0d, 0x0a0b0c0e) != 1)
                    throw new Exception("ID not changed");
                where = "copy";
                Mods.Duplicate(s, m, name);
                where = "pack";
                Mods.Pack(m, Path.Combine(b.Dir, n + ".zip"));
                where = "pack and add again";
                Mods.Remove(s,
                    m);
                Mods.Install(s,
                    Path.Combine(b.Dir, n + ".zip"));
                m = F(name + " x");
                if (Mods.Check(s, m).Any(x => x.Contains("missing")))
                    throw new Exception("lost its picture");
                where = "blank";
                Mods.Remove(s, F(name));
                Mods.Remove(s, m);
                Mods.Blank(s, name, name, "0a0b0c0d");
                m = F(name);
                where = "on/off key";
                Mods.Remove(s,
                    m);
                var set = Path.Combine(s.Textures, "0a0b0c0d " + n);
                Directory.CreateDirectory(set);
                var png = set
                    + "\\0a0b0c0d_t00.png";
                Png(png, 8, 8, Color.Red);
                File.WriteAllText(set + "\\0a0b0c0d_t00.json",
                    "{\"mesh\":\"0a0b0c0d\",\"slot\":0,\"w\":8,\"h\":8,\"srgb\":false,\"fmt\":28}");
                Tex_.MakeMod(s, name, "", 0x0a0b0c0d,
                    new[] { png });
                Mods.AddKey(s, F(name), "F6");
                if (Mods.Check(s, F(name)).Count > 0)
                    throw new Exception(string.Join("|", Mods.Check(s, F(name))));
                where = "backup";
                if (i % 8 == 0)
                    Backups.Restore(s, Backups.Make(s, name));
                where = "order";
                Order.Move(s, F(name),
                    0);
                if (Settings.Load().Order[0] != name)
                    throw new Exception("order not kept");
                where = "remove";
                Mods.Remove(s, F(name));
            });
            T("name " + string.Concat(n.Select(c => c < 127 ? c.ToString() : "\\u" + ((int)c).ToString("x4"))), e == null,
                where + ": " + e);
            if (e != null)
            foreach (var m in Mods.List(s).Where(m => m.Name.Contains(name)))
                Err(() => Mods.Delete(m.Dir));
        }
        T("the usual round", Everything(b) == null, Everything(b));
    }

    static void Run_oddini() {
        var b = New("a");
        var s = b.S;
        void One(string what, string ini, Func<Mod,
            string> also = null) {
            OMod(b, "Odd", ini);
            var e = Everything(b);
            var m = Find(b,
                "Odd");
            if (e == null && also != null) {
                string r = null;
                e = Err(() => r = also(m));
                e ??= r;
            }
            T(what, e == null, e);
            Mods.Delete(b.M("Odd"));
        }
        One("a huge match_priority", "[TextureOverride_A]\nhash = b08e2121\nmatch_priority = 99999999999999999999\nps-t0 = null\n");
        One("Arabic digits in a priority", "[TextureOverride_A]\nhash = b08e2121\nmatch_priority = ٣٤\nps-t0 = null\n");
        One("full-width digits in an ID",
            "[TextureOverride_A]\nhash = ｂ０８ｅ２１２１\nps-t0 = null\n");
        One("Arabic digits in an ID", "[TextureOverride_A]\nhash = ١٢٣٤٥٦٧٨\nps-t0 = null\n");
        One("odd keys",
            "[KeyA]\nkey = é\n[KeyB]\nkey = 键 VK_\n[KeyC]\nkey = VK_\n[Key]\nkey = \U0001F511\n[Key👘]\nkey = ß\ntype = cycle\n$x = 1,\n[KeyD]\nkey = no_\n[KeyE\nkey = ٣\n");
        One("odd presets", "[Constants]\nglobal persist $变 = 1\nglobal persist $v = ١\n[KeyA]\nkey = 8\ntype = cycle\n$变 = ١, ٢, 1e999, NaN, -0\n$v = 1, ∞\n",
            m => {
                foreach (var c in Presets.Read(s, m))
                foreach (var v in c.Values) {
                    Presets.Set(s, c, v);
                    if (!Presets.Is(s, c, v))
                        return "not kept: "
                + v;
                }
                return null;
            });
        One("an empty byte in a file name",
            "[TextureOverride_A]\nhash = b08e2121\nps-t0 = Resource_A\n[Resource_A]\nfilename = a\0b.dds\n");
        One("forbidden letters in a file name",
            "[Resource_A]\nfilename = <>:\"|?*\\\\?\\..\\....\\con\n");
        One("a very long file name",
            "[Resource_A]\nfilename = " + new string('帽', 40000) + ".dds\n");
        One("half of an emoji",
            "[Resource_A]\nfilename = x.dds\n[KeyA]\nkey = 8\n; \ud83d\n");
        // text formats
        var want = OddIni("帽子");
        foreach (var (n, enc, bom) in new (string, Encoding, bool)[] { ("UTF-16", Encoding.Unicode, true),
            ("UTF-16 without its mark", Encoding.Unicode, false), ("UTF-16 the other way round", Encoding.BigEndianUnicode, true),
            ("the same without its mark", Encoding.BigEndianUnicode, false), ("UTF-32", Encoding.UTF32, true),
            ("UTF-8 with a mark", new UTF8Encoding(true), true) })
        foreach (var (lang, text) in new[] { ("Chinese", want),
            ("English", OddIni("Hat")) }) {
            var d = b.M("Fmt");
            Directory.CreateDirectory(d);
            var by = enc.GetBytes(text);
            File.WriteAllBytes(d + "\\m.ini", bom
                ? enc.GetPreamble().Concat(by).ToArray()
                : by);
            File.Copy(b.M(@"Hat\hat.dds"), d + "\\" + (lang == "Chinese" ? "帽子" : "Hat") + ".dds");
            var e = Everything(b);
            var m = Find(b,
                "Fmt");
            T(lang + " .ini saved as " + n,
                e == null && m.Meshes.Count == 1 && IniText.Read(m.Inis[0]) == text
                    && Encoding.UTF8.GetString(File.ReadAllBytes(m.Inis[0])).TrimStart('\uFEFF') == text,
                e + " meshes " + m.Meshes.Count);
            Mods.Delete(d);
        }
    }

    // damaged and made-up files: the same ones every time
    static void Run_oddfuzz() {
        var b = New("a");
        var r = new Random(7);
        var fails = new Dictionary<string,
        string>();
        int n = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var d = Mod(b, "Fuzz", "");
        var bits = new[] { "[", "]", "[Key", "[KeyA]",
            "[TextureOverride_A]", "[Resource_A]", "[Constants]", "key = ", "hash = ", "filename = ", "match_priority = ", "global persist $a = ", "$a = 1,2",
            "type = cycle", "if ", "endif", "namespace = ", "; load order, set by Windseal (was ", ")", "=", ";", "$", "\\", "..", "\n", "\n", "\r", "\r\n", "\0",
            "\ud83d", "👘", "帽", "١", "é", "VK_", "no_", " ", "99999999999", "b08e2121", "-1", "/", ":", "|" };
        while (sw.Elapsed.TotalSeconds < 14) {
            n++;
            byte[] by;
            if (n % 3 == 0) {
                by = new byte[r.Next(200)];
                r.NextBytes(by);
                by = Encoding.UTF8.GetBytes("[KeyA]\nkey = ")
            .Concat(by)
            .ToArray();
            } else {
                var t = string.Concat(Enumerable.Range(0, r.Next(4, 60))
            .Select(_ => bits[r.Next(bits.Length)] + (r.Next(5) == 0 ? "\n" : "")));
                by = (n % 3 == 1
            ? new UTF8Encoding(false) : n % 2 == 0 ? Encoding.Unicode : Encoding.GetEncoding(936)).GetBytes(t);
            }
            File.WriteAllBytes(d + "\\m.ini",
                by);
            var e = Everything(b);
            if (e != null
                    && fails.TryAdd(e.Length > 70 ? e[..70] : e, Convert.ToHexString(by[..Math.Min(90, by.Length)])))
                Note(e + "  file "
                    + Convert.ToHexString(by[..Math.Min(60, by.Length)]));
        }
        T(n + " made-up .ini files read", fails.Count == 0 && n > 200, fails.Count + " kinds of failure");
    }

    static void Run_oddfolders() {
        var b = New("a");
        var s = b.S;
        var ini = "[TextureOverride_A]\nhash = 0a0b0c0d\nps-t0 = null\n";
        var made = new List<string>();
        try {
            foreach (var (what, n) in new[] { ("a space at the end", "Hat2 "), ("a dot at the end", "Hat3."), ("a name Windows keeps for itself", "aux"),
            ("half an emoji", "Half\ud83d"),
            ("only an invisible letter", "\u200B") }) {
                var d = b.M(n);
                made.Add(d);
                Raw(d,
                ini);
                string e = null;
                List<Mod> l = null;
                e = Err(() => l = Mods.List(s));
                T("folder with " + what + ": the other mods are still listed",
                e == null && l.Any(m => m.Name == "Hat"), e);
                e = Everything(b);
                T("  the usual round", e == null,
                e);
                if (n.TrimEnd(' ', '.') != n)
                    T("  it is there under a name Windows can open",
                Mods.List(s).Any(m => m.Name == n.TrimEnd(' ', '.') && m.Meshes.Count == 1),
                string.Join(", ",
                    Mods.List(s)
                        .Select(m => m.Name)));
                e = Err(() => {
                    var k = Backups.Make(s,
                        "t");
                    if (!File.Exists(k + @"\mods\Mods\Hat\Hat.ini"))
                        throw new Exception("Hat isn't in the backup");
                });
                T("  a backup",
                e == null || Friendly(e),
                e);
                Err(() => Directory.Delete(@"\\?\" + d, true));
                foreach (var x in Mods.List(s).Where(m => m.Name is not ("Hat" or "Body" or "HideUI"))
                    .ToList())
                    Mods.Delete(x.Dir);
            }
            Raw(b.M("Two "), ini);
            OMod(b, "Two", ini);
            Mods.Straighten(s);
            T("two folders that would get one name are both kept",
                Mods.List(s).Count(m => m.Name.StartsWith("Two")) == 2,
                string.Join(", ", Mods.List(s).Select(m => m.Name)));
            foreach (var x in Mods.List(s).Where(m => m.Name.StartsWith("Two"))
                    .ToList())
                Mods.Delete(x.Dir);
            var inner = b.M(@"Deep");
            OMod(b, "Deep",
                ini.Replace("null", "Resource_A") + "[Resource_A]\nfilename = sub \\x.dds\n");
            Directory.CreateDirectory(@"\\?\" + inner
                    + @"\sub ");
            File.WriteAllText(@"\\?\" + inner + @"\sub \x.dds",
                "x");
            made.Add(inner);
            string kept = null;
            var q = Err(() => {
                kept = Backups.Make(s, "deep");
                Mods.Duplicate(s, Find(b, "Deep"),
                    "Deep copy");
            });
            T("a folder inside a mod with a space at the end is backed up and copied as it is",
                q == null && File.Exists(@"\\?\" + kept + @"\mods\Mods\Deep\sub \x.dds") && File.Exists(@"\\?\" + b.M("DISABLED_Deep copy") + @"\sub \x.dds"),
                q);
            made.Add(b.M("DISABLED_Deep copy"));
            foreach (var d in new[] { inner,
                    b.M("DISABLED_Deep copy") })
                Err(() => Directory.Delete(@"\\?\" + d, true));
            // a group with such a folder in it
            Raw(b.M("Group\\In "), ini);
            made.Add(b.M("Group\\In "));
            var g = Err(() => Mods.List(s));
            T("the same inside a group", g == null,
                g);
        } finally { foreach (var d in made) Err(() => Directory.Delete(@"\\?\" + d, true)); }
        // zips with names Windows can't have
        foreach (var n in new[] { "a:b?.ini", "Hat ./m.ini", "Hat./m.ini", "aux/m.ini", "con.ini", "x\u0001y/m.ini", "\u202E/m.ini", "\u200B/m.ini",
            new string('帽', 120) + "/m.ini", new string('é', 230) + ".ini", "Half\ud83d/m.ini", "Tab\t/m.ini", "* ? | <>/m.ini",
            "a//b\\c/m.ini" }) {
            var z = Pack8(b, "n.zip", Encoding.UTF8,
                (n, Encoding.UTF8.GetBytes(ini)));
            List<string> got = null;
            var e = Err(() => got = Mods.Install(s, z).names);
            var e2 = Everything(b);
            T("zip with "
                    + string.Concat(n.Take(12).Select(c => c is > ' ' and < '\x7f' ? c.ToString() : "\\u" + ((int)c).ToString("x4"))) + (n.Length > 12 ? "…" : ""),
                (e == null && Mods.List(s).Any(m => m.Name == got[0]) || Friendly(e)) && e2 == null,
                e + " " + e2);
            if (got != null)
            foreach (var x in got)
            foreach (var m in Mods.List(s).Where(m => m.Name == x))
                Err(() => Mods.Delete(m.Dir));
        }
        // the loader's own settings, saved by hand in each way
        var far = Path.Combine(b.Dir, "모드 帽子 é");
        Mods.CopyDir(b.Mods,
            far);
        foreach (var (n, enc) in new (string, Encoding)[] { ("UTF-8", new UTF8Encoding(false)), ("UTF-8 with a mark", new UTF8Encoding(true)),
                ("UTF-16", Encoding.Unicode) }) {
            File.WriteAllText(Path.Combine(b.W, "wwm_dx12.ini"), "[wwm-dx12]\r\nmods_dir = " + far + "\r\nmods_on = 1\r\n",
                    enc);
            T("mods folder path read from " + n, LoaderIni.ModsDir(b.W) == far, LoaderIni.ModsDir(b.W));
        }
        LoaderIni.SetModsDir(b.W, b.Mods);
        T("and set back", LoaderIni.ModsDir(b.W) == b.Mods);
        // names in a Blender script
        var set = Path.Combine(b.Dir, "Owner's 帽子 \"set\"".Replace("\"", ""));
        Directory.CreateDirectory(set);
        var py = Path.Combine(b.Dir,
            "p.py");
        File.WriteAllText(py, Shapes.Script(set));
        File.WriteAllText(Path.Combine(b.Dir, "set.txt"), set);
        // shapes that come back from Blender with odd numbers in their names
        foreach (var part in new[] { "99999999999",
            "٣" }) {
            var e = Err(() => Part(part));
            T("a material called _part" + (part[0] > 127 ? "(Arabic 3)" : part), e == null || Friendly(e), e);
        }
        // shortcuts and a program folder in other languages
        var lk = Path.Combine(b.Dir, "링크 帽子");
        Directory.CreateDirectory(lk);
        var exe = Path.Combine(lk,
            "Windseal 帽.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"),
            exe);
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        var tmp = Path.Combine(b.Dir,
            "links");
        Directory.CreateDirectory(tmp);
        var plain = Path.Combine(tmp,
            "a.lnk");
        dynamic sc = sh.CreateShortcut(plain);
        sc.TargetPath = Path.Combine(Environment.SystemDirectory, "whoami.exe");
        sc.Save();
        File.Copy(plain,
            Path.Combine(lk, "other 帽.lnk"));
        dynamic ap = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        dynamic li = ap.NameSpace(tmp)
            .ParseName("a.lnk").GetLink;
        li.Path = exe;
        li.Save();
        File.Copy(plain, Path.Combine(lk, "바로 가기.lnk"));
        File.Copy(plain,
            Path.Combine(lk, "a.lnk"));
        File.WriteAllText(Path.Combine(lk, "broken 帽.lnk"), "not a shortcut");
        List<string> found = null;
        var le = Err(() => found = Uninstall.Links(new[] { lk },
            exe));
        T("the uninstaller finds shortcuts in any language, and only its own",
            le == null && found.Count == 2 && found.All(x => !x.Contains("other")),
            le + " " + (found == null ? "" : string.Join(", ", found.Select(Path.GetFileName))));
    }

    static void Part(string n) {
        var m = System.Text.RegularExpressions.Regex.Match("0a0b0c0d_part" + n, PartName);
        if (m.Success)
            int.Parse(m.Groups[2].Value);
    }
    static string PartName => (string)(typeof(Shapes).GetField("PartName", All)?.GetValue(null) ?? @"([0-9a-f]{8})_part(\d+)");

    // the window itself, with all of them in the list
    static void Run_oddgui() {
        var b = New("a");
        foreach (var n in OddNames.Append("Half\ud83d"))
            OMod(b, n,
        OddIni(n));
        b.S.Names["0a0b0c0d"] = "帽子 \ud83d 👘";
        b.S.Save();
        Gui(async f => {
            var s = Get<Settings>(f,
            "s");
            f.Go("My mods");
            await Task.Delay(300);
            var g = Get<DataGridView>(f, "mg");
            T("all of them are in the list", g.RowCount >= OddNames.Length + 3,
            g.RowCount + "");
            Call(f, "ShowKeys", true);
            for (int i = 0; i < g.RowCount; i++) {
                g.CurrentCell = g[1, i];
                await Task.Delay(25);
                var m = (Mod)g.Rows[i].Tag;
                if (i % 3 == 0)
                    Pic(f,
                "row");
                foreach (var w in new Func<Form>[] { () => new PresetWindow(s, m, () => Task.FromResult(false)),
                    () => new IniEditor(s, m, () => Task.FromResult(false)),
                    () => new AskWindow("Rename " + m.Name, "Rename",
                        new[] { ("", m.Name,
                            (string[])null) }) }) {
                    var e = Err(() => {
                        using var x = w();
                        x.StartPosition = FormStartPosition.Manual;
                        seen.Add(x);
                        x.Show();
                        Application.DoEvents();
                        using var p = new Bitmap(x.Width,
                            x.Height);
                        x.DrawToBitmap(p, new(0, 0, x.Width, x.Height));
                        x.Close();
                    });
                    if (e != null
                        && !Friendly(e))
                        T("window for " + m.Dir,
                        false, e);
                }
            }
            Pic(f, "list");
            var box = Get<Control>(f,
                "modFind");
            foreach (var q in new[] { "帽", "١", "👘", "\ud83d", "[(*\\",
                    "%" }) {
                box.Text = q;
                await Task.Delay(120);
            }
            var half = string.Concat(Enumerable.Repeat("👘",
                        40));
            T("a long emoji name isn't cut through the middle",
                !Call(f, "Tidy", " " + half).ToString().Any(c => c == '\uFFFD')
                    && Err(() => new UTF8Encoding(false, true).GetBytes((string)Call(f, "Tidy", "a" + half))) == null);
            T("searching",
                g.RowCount >= 0);
            box.Text = "";
            foreach (var p in new[] { "Library", "Make a mod", "Tools", "Play", "My mods" }) {
                f.Go(p);
                await Task.Delay(120);
            }
            var ed = new IniEditor(s, Find(b, "帽子"), () => Task.FromResult(false));
            IniText.Write(Find(b, "帽子").Inis[0],
                "[KeyA]\nkey = 8\n;a\0b\n; the end\n");
            using (var e2 = new IniEditor(s, Find(b, "帽子"),
                    () => Task.FromResult(false)))
                T("the editor shows a file with an empty byte whole",
                e2.Box.Text.Contains("the end"), e2.Box.Text);
            ed.Dispose();
        });
    }

    // in the stand-in game: a mods folder in other languages, the settings file saved in every way, and an old-format mod put there by hand
    static void Run_oddlive() {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var wini = Path.Combine(TestFiles,
        "wwm_dx12.ini");
        var b = LiveBox();
        var saved = File.ReadAllBytes(wini);
        var s = b.S;
        wide = Path.Combine(b.Dir, "wide.dds");
        Dds4(wide, 4096, 8);
        void Put(string mods, string name,
            Encoding enc) {
            var d = Path.Combine(mods, "Mods", name);
            Directory.CreateDirectory(d);
            var t = IniFor("颜色.dds",
                "帽子");
            File.WriteAllBytes(d + "\\设置.ini", enc.GetPreamble().Concat(enc.GetBytes(t)).ToArray());
            File.Copy(wide, d + "\\颜色.dds");
        }
        var far = Path.Combine(b.Dir, "모드 帽子 é 👘 'x' & y");
        Directory.CreateDirectory(far + "\\Mods");
        File.Copy(Path.Combine(b.Mods, "d3dx.ini"),
            far + "\\d3dx.ini");
        Put(far, "红帽 ١٢٣", new UTF8Encoding(false));
        try {
            Gui(async f => {
                s = Get<Settings>(f, "s");
                b.S = s;
                var hunter = Get<Hunter>(f, "hunter");
                async Task Loads(string what) {
                    StartHeard();
                    await Wait(() => Drawn() > 4000, 9000);
                    T(what, Drawn() > 4000,
                    "drawn " + Drawn());
                    StopGame();
                    await Wait(() => !hunter.Connected, 5000);
                }
                var e = Err(() => Folders.UseMods(s, far));
                T("a mods folder in other languages can be picked", e == null && LoaderIni.ModsDir(b.W) == far,
                    e);
                await Loads("its mods load, as Windseal saves it");
                foreach (var (n, enc) in new (string, Encoding)[] { ("UTF-8", new UTF8Encoding(false)),
                ("UTF-8 with a mark", new UTF8Encoding(true)) }) {
                    File.WriteAllText(wini, "[wwm-dx12]\r\nmods_dir = " + far + "\\\r\nmods_on = 1\r\n",
                    enc);
                    await Loads("and saved by hand as " + n);
                }
                File.WriteAllText(wini, "[wwm-dx12]\r\nmods_dir = " + far + "\r\nmods_on = 0\r\n", Encoding.Unicode);
                StartHeard();
                await Wait(() => Drawn() > 4000,
                    4000);
                T("mods_on = 0 is still understood", Drawn() < 4000, "drawn " + Drawn());
                StopGame();
                File.WriteAllBytes(wini, saved);
                Folders.UseMods(s, far);
                Folders.UseMods(s, b.Mods);
                foreach (var m in Mods.List(s))
                    Mods.Delete(m.Dir);
                StartHeard();
                await Wait(() => hunter.Connected,
                    9000);
                await Task.Delay(1500);
                Put(b.Mods, "手", Encoding.GetEncoding(936));
                var ok = await (Task<bool>)Call(f, "Reload");
                T("reload answers, and the file is put right",
                    ok && IniText.Good(File.ReadAllBytes(Find(b, "手").Inis[0])));
                await Task.Delay(500);
                T("an old-format mod put there by hand loads", Drawn() > 4000,
                    "drawn " + Drawn());
            });
        } finally {
            StopGame();
            File.WriteAllBytes(wini,
                    saved);
        }
    }

    // the older loader is gone: a backup that still holds one doesn't bring it back, and its files are only cleaned up where it isn't used
    static void Run_oddold() {
        var b = New("a");
        var s = b.S;
        var ours = File.ReadAllBytes(Path.Combine(b.W, "dxgi.dll"));
        var k = Backups.Make(s,
        "old");
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(k, "game", "dxgi.dll"),
        true);
        File.WriteAllText(Path.Combine(k, "game", "wwmfix.dll"), "x");
        Backups.Restore(s, k);
        T("an old backup keeps Windseal's loader",
        File.ReadAllBytes(Path.Combine(b.W, "dxgi.dll")).SequenceEqual(ours) && !File.Exists(Path.Combine(b.W, "wwmfix.dll")) && Mods.List(s).Count == 3);
        File.WriteAllText(Path.Combine(b.W, "wwmfix.dll"), "x");
        T("leftovers are cleaned up with our loader",
            Uninstall.Make(s, true, false, Array.Empty<string>()).Loader.Any(x => x.EndsWith("wwmfix.dll")));
        File.Copy(Path.Combine(Environment.SystemDirectory,
                "version.dll"),
            Path.Combine(b.W, "dxgi.dll"), true);
        T("but not while another one is there",
            !Uninstall.Make(s, true, false, Array.Empty<string>()).Loader.Any(x => x.EndsWith(".dll")));
        var z = Pack8(b, "body.zip", Encoding.UTF8, ("Body 2/m.ini", Encoding.UTF8.GetBytes("[TextureOverride_A]\nhash = 0a0b0c0d\n")),
            ("Body 2/ShaderFixes_DX12/7dc9a482c246f44e-vs.dxil", new byte[64]));
        var r = Mods.Install(s, z);
        T("a mod's own shaders come along",
            r.skipped.Count == 0 && File.Exists(b.M(@"Body 2\ShaderFixes_DX12\7dc9a482c246f44e-vs.dxil"))
                && !Mods.Check(s, Find(b, "Body 2")).Any(x => x.Contains("isn't something")),
            string.Join(",", r.skipped));
    }
}
