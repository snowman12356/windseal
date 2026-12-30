namespace WwmTool;

// What happens when something inside goes wrong: it's said in plain words, it's in the log, and nothing stays stuck
public static partial class Drive {
    // the memory Windseal and the loader share: every place by its name, as the loader's own source has it
    static void Run_wire() {
        var src = System.Text.RegularExpressions.Regex.Replace(string.Join("\n", typeof(Drive).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("hunt.")).Select(Inside)), "//[^\n]*", "");
        Dictionary<string, int> Places(string name, out int size) {
            var r = new Dictionary<string, int>();
            var body = System.Text.RegularExpressions.Regex.Match(src, "struct " + name + " \\{(.*?)\\};", System.Text.RegularExpressions.RegexOptions.Singleline).Groups[1].Value;
            int at = 0;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, "(?:volatile )?(\\w+) ([^;]+);")) {
                int one = m.Groups[1].Value switch { "UINT" or "LONG" => 4, "UINT64" => 8, "wchar_t" => 2, "HuntRow" => 48, var x => throw new Exception("a type this test doesn't know: " + x) };
                foreach (var f in m.Groups[2].Value.Split(',')) {
                    var p = f.Trim().TrimEnd(']').Split('[');
                    r[p[0].ToLowerInvariant()] = at;
                    at += one * (p.Length > 1 ? int.Parse(p[1]) : 1);
                }
            }
            size = at;
            return r;
        }
        var all = Places("Hunt", out int whole);
        var row = Places("HuntRow", out int one);
        T("the loader's source is there", all.Count > 18 && row.Count > 8, all.Count + ", " + row.Count);
        var mine = typeof(Wire).GetFields(All).Where(f => f.FieldType == typeof(int)).ToDictionary(f => f.Name, f => (int)f.GetRawConstantValue());
        int seen = 0;
        foreach (var (n, at) in mine) {
            if (n is "RowSize" or "MostRows" or "ColourAt")
                continue;
            bool inRow = n.StartsWith("Row") && n is not ("Row" or "Rows");
            var from = inRow ? row : all;
            var name = (inRow ? n[3..] : n == "Pressed" ? "pressed" : n).ToLowerInvariant();
            if (!from.TryGetValue(name, out var theirs) || theirs != at)
                T(n + " is where the loader has it", false, at + ", there " + (from.ContainsKey(name) ? theirs + "" : "nothing of that name"));
            else
                seen++;
        }
        T("every place is where the loader has it", seen == mine.Count - 3 && seen > 25, seen + " of " + (mine.Count - 3));
        T("a row, how many, and all of it", one == Wire.RowSize && whole == Wire.Row + Wire.RowSize * Wire.MostRows, one + ", " + whole);
        T("the word that says the loader is there", src.Contains("magic = 0x" + Wire.Hello.ToString("X8")));
        T("a row's flags", src.Contains("flag >> " + Wire.ColourAt + " & 7") && src.Contains("flag & " + Wire.Together + ")") && src.Contains("flag & " + Wire.Picture + ")") && src.Contains("flag & " + Wire.Marked + ")"));
    }

    static void Run_errors() {
        var b = New("a");
        string Logged() => File.Exists(Log.At) ? File.ReadAllText(Log.At) : "";
        T("our own words stay as they are", Plain.Words(new UserError("Pick a mod first.")) == "Pick a mod first.");
        foreach (var e in new Exception[] { new NullReferenceException(), new IndexOutOfRangeException(), new ArgumentException("Parameter is not valid."), new Exception("raw") })
            T("a fault isn't shown raw: " + e.GetType().Name, Plain.Words(e).Contains("Logs and report"), Plain.Words(e));
        Log.Told(new UserError("Close the game first.", new IOException("the reason")));
        T("a message for the person is no fault in the log, but its reason is there", Logged().Contains("told: Close the game first.  because of") && Logged().Contains("the reason") && !Logged().Contains("! Told"));
        Log.Told(new NullReferenceException("inside"));
        T("a fault is", Logged().Contains("! Told to the person: System.NullReferenceException: inside"));

        // the same words for a key everywhere
        foreach (var (raw, want) in new[] { ("no_modifiers VK_F6", "F6"), ("ctrl no_alt VK_UP", "Ctrl+Up"), ("ALT 1", "Alt+1"), ("vk_f6", "F6"), ("VK_OEM_5", "\\"), ("", "") })
            T("a key is called what's on it: " + raw, Mods.Nice(raw) == want, Mods.Nice(raw));
        Mod(b, "Choices", "[Constants]\nglobal persist $size = 1\n[KeySize]\nkey = no_modifiers VK_F6\ntype = cycle\n$size = 0, 1, 2\n");
        T("also in Presets", Presets.Read(b.S, Find(b, "Choices")).Single().Key == "F6");
        foreach (var (d, of, want) in new[] { (@"Q:\a\b", @"Q:\a", true), (@"Q:\a", @"Q:\A\", true), (@"Q:\ab", @"Q:\a", false), (@"Q:\a", @"Q:\a\b", false), (@"Q:\a\x\..\..\c", @"Q:\a", false), (@"Q:\a", "", false), ("", @"Q:\a", false) })
            T("a folder in a folder: " + d + " in " + of, Folders.Within(d, of) == want);

        // a .glb whose inside makes no sense: the person hears what to do, the log says where it broke
        var glb = Path.Combine(b.Dir, "odd.glb");
        var json = System.Text.Encoding.ASCII.GetBytes("{\"nodes\":[{\"mesh\":7,\"name\":\"0a1b2c3d_part0\"}],\"meshes\":[],\"scenes\":[{\"nodes\":[0]}]}   ");
        File.WriteAllBytes(glb, "glTF"u8.ToArray().Concat(BitConverter.GetBytes(2)).Concat(BitConverter.GetBytes(20 + json.Length)).Concat(BitConverter.GetBytes(json.Length)).Concat("JSON"u8.ToArray()).Concat(json).ToArray());
        Exception got = null;
        try {
            GameMesh.ReadGlb(glb);
        } catch (Exception e) { got = e; }
        T("a .glb that can't be read keeps what went wrong", got is UserError { InnerException: not null }, got + "");
        using (new FileStream(glb, FileMode.Open, FileAccess.Read, FileShare.None))
            T("one that's open elsewhere isn't called damaged", Plain.Words(Record(() => GameMesh.ReadGlb(glb))).Contains("open in another program"));

        // Grab mesh, with a game that gives no shapes
        int asked = 0;
        Gui(async f => {
            using (var w = new MeshWindow(new() {
                Now = () => new() { new Mesh { Ib = 0x0a1b2c3d, Known = true, Indices = 300 } }, Picture = _ => null, Pictures = _ => { }, Label = i => i.ToString("x8"), Mod = _ => null,
                Read = _ => { asked++; throw new InvalidOperationException("no shapes"); }, Show = _ => { }, Hidden = _ => false, Around = () => Task.FromResult((new Dictionary<uint, float>(), new HashSet<uint>()))
            }, (new(), new()))) {
                Bot.OnForm = _ => { };
                w.Show();
                await Task.Delay(2600);
                var words = string.Join("|", Tree(w).OfType<Label>().Where(x => x.Visible).Select(x => x.Text));
                T("a shape that can't be read is said, not waited for", words.Contains("can't be read right now"), words);
                T("and not asked for over and over", asked == 1, asked + " times");
                w.Close();
            }
            Bot.OnForm = null;

            // a small picture that can't be kept, here because a folder has its name
            var s = Get<Settings>(f, "s");
            var from = Path.Combine(s.Win64r, "wwm_dx12", "previews");
            Directory.CreateDirectory(from);
            foreach (uint id in new uint[] { 0x0a0b0c0d, 0x0a0b0c0e }) {
                var t = new byte[48 + 16 * 8 * 4];
                "WWMTEX1"u8.CopyTo(t);
                BitConverter.GetBytes(16).CopyTo(t, 8);
                BitConverter.GetBytes(8).CopyTo(t, 12);
                File.WriteAllBytes(Path.Combine(from, id.ToString("x8") + ".wwmtex"), t);
            }
            Directory.CreateDirectory(Path.Combine(s.Previews, "0a0b0c0d.png"));
            var e = Err(() => f.Previews.Pictures(new()));
            T("one that can't be kept stops nothing", e == null && f.Previews.thumbs.ContainsKey(0x0a0b0c0d) && f.Previews.thumbs.ContainsKey(0x0a0b0c0e), e);
            T("and isn't read again and again", Directory.GetFiles(from).Length == 0);

            // the small windows write down what they show
            Bot.Boxes.Clear();
            Bot.OnForm = x => { };
            using (var ed = new IniEditor(s, Find(b, "Hat"), () => Task.FromResult(false))) {
                ed.Show();
                await Task.Delay(200);
                ed.Box.Text += "\r\n; more";
                using (new FileStream(Path.Combine(b.M("Hat"), "Hat.ini"), FileMode.Open, FileAccess.Read, FileShare.Read))
                    await ed.SaveNow();
                T("an .ini that can't be saved is said and logged", LastBox.Contains("Hat.ini") && Logged().Contains("! Told to the person: System."), LastBox);
                ed.Box.Text = Get<string>(ed, "loaded");
                ed.Close();
            }
            Bot.OnForm = null;
        });
    }

    // Live.Busy, and the parts of Grab that need no game
    static void Run_busy() {
        New("a");
        Gui(async f => {
            var live = f.Live;
            T("not busy at first", !live.Busy);
            var a = live.Working();
            var b = live.Working();
            a.Dispose();
            T("two at once: the first to end doesn't end it for the other", live.Busy);
            a.Dispose();
            T("ended twice counts once", live.Busy);
            b.Dispose();
            T("both done", !live.Busy);
            try {
                using (live.Working())
                    throw new IOException("on purpose");
            } catch (IOException) { }
            T("something that goes wrong ends it too", !live.Busy);

            // finding switched off while one waits for its turn
            bool on = true;
            using var one = new SemaphoreSlim(0);
            var g = new Grab(null, one, () => on);
            var ask = g.Ask(1, Path.Combine(Root, "nowhere"));
            on = false;
            one.Release();
            T("switched off while waiting: nothing is asked of the game", await ask == -1 && !Directory.Exists(Path.Combine(Root, "nowhere")));
            T("and the next one gets its turn", one.CurrentCount == 1);
            var set = Path.Combine(Root, "set");
            Directory.CreateDirectory(set);
            T("a set without anything in it is empty", Grab.Empty(set) && !Grab.Empty(set + " that isn't there"));
            T("reading it stops too", await g.ToSet(new() { 5 }, set, a => { a(); return Task.CompletedTask; }, _ => { }) == null);
            foreach (uint i in new uint[] { 1, 4 })
                File.WriteAllText(Path.Combine(set, i.ToString("x8") + "_t00.png"), "x");
            T("and with pictures it isn't", !Grab.Empty(set));
            // 1 was read; 2 looks the same but is off screen, 3 was added as its twin, 9 is known to look the same; 4 is something else
            var groups = Grab.Groups(set, new() { 1, 2, 3, 4 }, new() { 2 }, new HashSet<uint> { 3 }, new() { 9 }, (x, y) => x != 4 && y != 4);
            T("what looks the same goes along with the one that was read", groups.Count == 1 && groups[0].SequenceEqual(new uint[] { 1, 2, 3, 9 }), string.Join(" | ", groups.Select(x => string.Join(",", x))));
        });
    }

    // the list of mods with many of them: the window stays free, and what takes reading comes in behind it
    static void Run_manymods() {
        var b = New("a");
        for (int i = 0; i < 150; i++) {
            Mod(b, "Many " + i, "; version " + (i % 9 + 1) + "." + i + "\n[TextureOverride_x]\nhash = " + (0x10000000 + i).ToString("x8") + "\nps-t0 = Resource_x\n[Resource_x]\nfilename = a.dds\n");
            for (int k = 0; k < 12; k++)
                File.WriteAllBytes(b.M("Many " + i + "\\" + (char)('a' + k) + ".dds"), new byte[1000 + i]);
        }
        b.S.FirstPage = "My mods";
        b.S.Save();
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var g = Grid(f);
            DataGridViewRow Line(string n) => g.Rows.Cast<DataGridViewRow>().First(r => ((Mod)r.Tag).Name == n);
            await Wait(() => Line("Many 7").Cells[7].Value as string == "8.7", 8000);
            T("as the first page it has its sizes too", Line("Many 7").Cells[7].Value as string == "8.7" && !File.ReadAllText(Log.At).Contains("  ! "), Log.Tail(Log.At, 300));
            f.Go("Play");
            var t = System.Diagnostics.Stopwatch.StartNew();
            f.Go("My mods");
            var open = t.ElapsedMilliseconds;
            await Wait(() => Line("Many 7").Cells[7].Value as string == "8.7", 8000);
            T("sizes, versions and dates come in", Line("Many 7").Cells[7].Value as string == "8.7" && Line("Many 7").Cells[6].Value as string == "12 KB" && Line("Many 7").Cells[8].Value as string != "", Line("Many 7").Cells[6].Value + " | " + Line("Many 7").Cells[7].Value);
            Note("opening the page took the window " + open + " ms, all there after " + t.ElapsedMilliseconds);
            var find = Get<TextBox>(f, "modFind");
            File.WriteAllBytes(b.M("Many 14\\big.dds"), new byte[900_000]);   // typing would show this, if it looked at the drive
            File.WriteAllText(b.M("Many 14\\Many 14.ini"), "; version 77\n[TextureOverride_x]\nhash = 1000000e\n");
            t.Restart();
            foreach (var c in new[] { "M", "Ma", "Man", "Many", "Many 1", "Many 14" })
                find.Text = c;
            Note("6 letters in the search: " + t.ElapsedMilliseconds + " ms");
            await Task.Delay(300);
            T("typing in the search finds them", g.Rows.Count == 12, g.Rows.Count + " lines");
            T("without looking at the drive", Line("Many 14").Cells[7].Value as string == "6.14" && Line("Many 14").Cells[6].Value as string == "12 KB", Line("Many 14").Cells[6].Value + " | " + Line("Many 14").Cells[7].Value);
            f.Go("My mods");
            await Wait(() => Line("Many 14").Cells[7].Value as string == "77", 8000);
            T("opening the page does look", Line("Many 14").Cells[7].Value as string == "77" && Line("Many 14").Cells[6].Value as string == "891 KB", Line("Many 14").Cells[6].Value + "");
            find.Text = "";
            // turned off, its folder has another name; the line keeps what's known. While the sizes are being read, too
            for (int i = 0; i < 6; i++) {
                f.Go("My mods");   // reads them all again
                Pick(f, m => m.Name == "Many 7");
                var on = Find(b, "Many 7").On;
                await Press(f, "Turn on / off", 60);
                await Wait(() => Find(b, "Many 7")?.On == !on, 8000);
                if (Find(b, "Many 7")?.On == on || Bot.Boxes.Count > 0)
                    T("switching a mod while the sizes are read", false, LastBox);
            }
            T("switched six times while the sizes were read, without a word", Bot.Boxes.Count == 0 && Find(b, "Many 7").On, LastBox);
            T("its line kept its version", Line("Many 7").Cells[7].Value as string == "8.7");
            // sorted by size
            Call(f.ModList, "SortBy", 6);
            await Wait(() => ((Mod)g.Rows[0].Tag).Name == "Many 14", 5000);
            T("sorting by size", ((Mod)g.Rows[0].Tag).Name == "Many 14", ((Mod)g.Rows[0].Tag).Name);
            await Task.Delay(300);
        });
    }

    static Exception Record(Action a) {
        try {
            a();
            return new UserError("nothing went wrong");
        } catch (Exception e) { return e; }
    }
}
