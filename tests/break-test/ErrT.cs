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

    static Exception Record(Action a) {
        try {
            a();
            return new UserError("nothing went wrong");
        } catch (Exception e) { return e; }
    }
}
