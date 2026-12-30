namespace WwmTool;

public static partial class Drive {
    // hiding, against the stand-in game: a whole thing from step 1, and pieces of it in step 2. The mods it makes are kept in "made" so that
    // hideproof.py can compare their pictures: part 1 and part 2 together have to be exactly the whole
    static void Run_hidelive() {   // hiding for now with the real loader: it stays, also without Windseal, until it's shown again or the game restarts
        var b = LiveBox();
        string Body() {
            lock (said) {
                var m = System.Text.RegularExpressions.Regex.Matches(said.ToString(), @"EV \d+ tri \d body (\d)");
                return m.Count == 0 ? "?" : m[^1].Groups[1].Value;
            }
        }
        async Task<bool> Stays(string want) {
            for (int i = 0; i < 25; i++, await Task.Delay(100))   // a blink changes every 300 ms
                if (Body() != want)
                    return false;
            return true;
        }
        StartHeard();
        try {
            Gui(async f => {
                var hunter = Get<Hunter>(f, "hunter");
                await Wait(() => hunter.Connected && Body() == "1", 9000);
                await Task.Delay(1000);
                T("the loader can hide for now", hunter.CanHide && Body() == "1", Body());
                f.Go("Make a mod");
                await Press(f, "Start", 1300);
                Get<AntdUI.Checkbox>(f, "full").Checked = true;
                await Task.Delay(500);
                Call(f, "Mark", new List<uint> { 0xb08e2121 });
                await Press(f, "Hide for now", 800);
                T("it's gone and doesn't blink", await Stays("0"), Body());
                T("the list still has it", hunter.Meshes(true).Any(x => x.Ib == 0xb08e2121));
                await Press(f, "Cancel", 500);
                T("it stays hidden after Cancel", await Stays("0"), Body());
                await Press(f, "Show all hidden", 800);
                T("Show all hidden brings it back", await Stays("1"), Body());
                hunter.Hide(new[] { 0xb08e2121u }, true);
                await Task.Delay(500);
                StopGame();
                await Task.Delay(500);
                StartHeard();
                await Wait(() => hunter.Connected && Body() != "?", 9000);
                await Task.Delay(800);
                T("a new start of the game shows it, with Windseal open all along", hunter.Hidden.Count == 0 && await Stays("1"), Body());
                hunter.Hide(new[] { 0xb08e2121u }, true);
                await Task.Delay(500);
            });
            T("it stays hidden when Windseal closes", Task.Run(() => Stays("0")).Result, Body());
        } finally { StopGame(); }
    }

    static void Run_hide() {
        var b = LiveBox();
        var ini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(ini,
        System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(ini), @"(?m)^mods_dir = [^\r\n]*", _ => "mods_dir = " + b.Mods));
        string Body() {
            lock (said) {
                var m = System.Text.RegularExpressions.Regex.Matches(said.ToString(), @"EV \d+ tri \d body (\d)");
                return m.Count == 0 ? "?" : m[^1].Groups[1].Value;
            }
        }
        StartHeard();
        try {
            Gui(async f => {
                var s = Get<Settings>(f, "s");
                var hunter = Get<Hunter>(f, "hunter");
                await Wait(() => hunter.Connected, 9000);
                await Task.Delay(1200);
                const uint body = 0xb08e2121;
                var full = Get<AntdUI.Checkbox>(f, "full");
                void Mark(params uint[] k) => Call(f, "Mark", k.ToList());
                bool real = Body() == "1";
                var made = Path.Combine(Root, "made");
                if (Directory.Exists(made))
                    Directory.Delete(made, true);
                f.Go("Make a mod");
                await Press(f, "Start", 1300);
                full.Checked = true;
                await Task.Delay(500);
                T("nothing picked, no Hide it", !Buttons(f).Any(x => x.Text.StartsWith("Hide")));
                Mark(body);
                await Task.Delay(200);
                Pic(f, "picked");
                answers.Enqueue(null);
                await Press(f, "Hide it", 400);
                T("cancelled: no mod", Mods.List(s).Count == 0);
                answers.Enqueue(new[] { "No body" });
                await Press(f, "Hide it", 1500);
                var m = Find(b, "No body");
                T("Hide it makes a mod that's on",
                    m is { On: true } && m.Meshes.Single() == body && File.ReadAllText(m.Inis[0]).Contains("handling = skip") && Mods.Check(s, m).Count == 0,
                    LastBox);
                if (real)
                    await Wait(() => Body() == "0");
                if (real)
                    T("it's gone from the game", Body() == "0", Body());
                T("nothing keeps blinking", hunter.Rows().All(r => (r.Flag & 1) == 0));
                Mods.CopyDir(m.Dir, Path.Combine(made, "whole", "Mods", "x"));
                Mark(body);
                await Task.Delay(100);
                Bot.Boxes.Clear();
                await Press(f, "Hide it", 300);
                T("hiding it twice is explained", LastBox.Contains("already changes"), LastBox);
                Mods.Remove(s, m);
                await (Task)Call(f, "Reload");
                if (real)
                    await Wait(() => Body() == "1");
                if (real)
                    T("without the mod it's back", Body() == "1", Body());
                Call(f, "Step", 1);
                full.Checked = true;
                await Task.Delay(300);
                var two = hunter.Meshes(true).Where(x => x.Ib != body && x.Known).Select(x => x.Ib).Take(2).ToArray();
                Mark(two);
                await Task.Delay(200);
                answers.Enqueue(new[] { "Two gone" });
                await Press(f, "Hide all 2", 900);
                m = Find(b, "Two gone");
                T("several at once in one mod", m?.Meshes.Count == 2 && Mods.Check(s, m).Count == 0, LastBox);
                if (m != null)
                    Mods.Remove(s, m);
                await (Task)Call(f, "Reload");
                await Task.Delay(400);
                // pieces
                Mark(body);
                await Task.Delay(100);
                await Press(f, "Get it", 300);
                await Wait(() => Get<int>(f, "stepNow") == 2, 12000);
                await Task.Delay(700);
                var set = Get<string>(f, "setDir");
                PartView v = null;
                Exception bad = null;
                void Do(Action<HideWindow> go, DialogResult end) =>
                    Bot.OnForm = w => { if (w is not HideWindow h) { w.Close(); return; } v = h.View; try { go(h); } catch (Exception e) { bad = e; } h.DialogResult = end; };
                int One(PartView q, int part) {
                    var all = Get<List<(string id, int piece, int part)>>(q, "all");
                    return all.FindIndex(x => x.part == part);
                }
                Do(h => { Pic(h, "window"); h.View.Toggle(One(h.View, 0)); Pic(h, "red"); h.View.Without = true; Pic(h, "without"); }, DialogResult.Cancel);
                await Press(f, "Hide parts", 500);
                T("the window opens with the body's two parts", bad == null && v?.Parts == 2,
                    bad?.ToString() ?? v?.Parts + " parts, " + v?.Pieces + " pieces");
                T("closing it keeps nothing", Hiding.Load(set).Count == 0);
                Do(h => {
                    var q = h.View;
                    int hits = 0;
                    for (int y = 0; y < q.Height; y += 7)
                        for (int x = 0; x < q.Width; x += 7)
                            if (q.At(new Point(x, y)) >= 0)
                                hits++;
                    T("the thing is drawn big enough to click", hits > 300, hits + "");
                    int at = -1;
                    Point p = default;
                    for (int y = 0; y < q.Height && at < 0; y += 3)
                        for (int x = 0; x < q.Width && at < 0; x += 3)
                            if (q.At(p = new Point(x, y)) >= 0)
                                at = q.At(p);
                    void Mouse(string n, Point w) =>
                    typeof(PartView).GetMethod(n, All).Invoke(q, new object[] { new MouseEventArgs(MouseButtons.Left, 1, w.X, w.Y, 0) });
                    Mouse("OnMouseDown", p);
                    Mouse("OnMouseUp", p);
                    T("a click hides what's under it", q.Gone.Contains(at));
                    Mouse("OnMouseDown", p);
                    Mouse("OnMouseUp", p);
                    T("a second click keeps it", q.Gone.Count == 0);
                    Mouse("OnMouseDown", p);
                    Mouse("OnMouseMove", new Point(p.X + 60, p.Y + 10));
                    Mouse("OnMouseUp", new Point(p.X + 60, p.Y + 10));
                    T("dragging turns it and hides nothing", q.Gone.Count == 0);
                    q.Small = true;
                    q.Toggle(0);
                    T("smaller pieces go one by one", q.Gone.Count == 1);
                    q.Clear();
                    q.Small = false;
                    q.Toggle(One(q, 0));
                },
                    DialogResult.OK);
                await Press(f, "Hide parts", 500);
                T("no error in the window", bad == null, bad?.ToString());
                T("Done keeps it with the set",
                    Hiding.Load(set).Keys.SequenceEqual(new[] { "b08e2121" }) && Get<AntdUI.Button>(f, "hideParts").Text.Contains("(on)"));
                Do(h => T("it's still red the next time", h.View.Hidden == 1), DialogResult.Cancel);
                await Press(f, "Hide parts", 400);
                Bot.OnForm = null;
                await Press(f, "Next", 300);
                T("step 3 says so", Get<Label>(f, "fin").Text == "Hidden parts ready", Get<Label>(f, "fin").Text);
                Pic(f, "finish");
                Get<AntdUI.Input>(f, "nm").Text = "Part one";
                await Press(f, "Make the mod", 1500);
                m = Find(b, "Part one");
                T("Make the mod",
                    m is { On: true } && Mods.Check(s, m).Count == 0 && File.ReadAllText(m.Inis[0]).Contains("draw = from_caller"),
                    LastBox + (m == null ? "" : string.Join("; ", Mods.Check(s, m))));
                if (m == null)
                    return;
                if (real)
                    T("the rest is still drawn", Body() == "1", Body());
                Mods.CopyDir(m.Dir, Path.Combine(made, "one", "Mods", "x"));
                Mods.Remove(s, m);
                // the other part, everything, and together with a picture
                var t = Hiding.Split(Shapes.Load(set).Single());
                HashSet<int> Of(int part) => Enumerable.Range(0, t.Pieces).Where(k => part < 0 || t.Part[k] == part).ToHashSet();
                void Make(string n, HashSet<int> gone, params string[] png) {
                    Hiding.Save(set, new() {
                        ["b08e2121"] = gone
                    });
                    ModMaker.MakeMod(s, n, "", body, png, set);
                    var x = Find(b, n);
                    T(n + ": no mistakes in it", Mods.Check(s, x).Count == 0, string.Join("; ", Mods.Check(s, x)));
                    Mods.CopyDir(x.Dir, Path.Combine(made, n, "Mods", "x"));
                    Mods.Remove(s, x);
                }
                Make("two", Of(1));
                Make("all", Of(-1));
                T("everything hidden needs no files", Directory.GetFiles(Path.Combine(made, "all"), "*.ib", SearchOption.AllDirectories).Length == 0);
                var png = Directory.GetFiles(set, "b08e2121_t00.png");
                if (png.Length == 1) {
                    Make("one with a picture", Of(0), png);
                    T("one mod can change a picture and hide a part",
                        File.ReadAllText(Directory.GetFiles(Path.Combine(made, "one with a picture"), "*.ini", SearchOption.AllDirectories)[0])
                            .Contains("ps-t0 = "));
                }
                Make("few", Enumerable.Range(0, t.Pieces).Where(k => k % 2 == 0).ToHashSet());
                Make("rest", Enumerable.Range(0, t.Pieces).Where(k => k % 2 == 1).ToHashSet());
                File.Copy(Shapes.Out(set), Shapes.Back(set), true);
                File.WriteAllText(Path.Combine(set, "hidden.json"), "{bad");
                T("a damaged note hides nothing and breaks nothing", Hiding.Load(set).Count == 0);
                Hiding.Save(set, new());
                T("hiding nothing leaves no file", !File.Exists(Path.Combine(set, "hidden.json")));
            });
        } finally { StopGame(); }
    }

    // pictures of the window for a real set: its folder goes in HIDE_SET
    static void Run_hideview() {
        var b = New("a");
        Gui(async f => {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using var w = new HideWindow(Environment.GetEnvironmentVariable("HIDE_SET")) {
                StartPosition = FormStartPosition.Manual,
                Location = new(0, 0)
            };
            w.Show();
            await Task.Delay(100);
            T("opens", w.View.Pieces > 0, sw.ElapsedMilliseconds + " ms, " + w.View.Parts + " parts, " + w.View.Pieces + " pieces");
            Pic(w, "open");
            sw.Restart();
            for (int i = 0; i < 10; i++)
                Call(w.View, "Redraw");
            T("turning is smooth", sw.ElapsedMilliseconds < 1500, sw.ElapsedMilliseconds / 10 + " ms a picture");
            w.View.Toggle(w.View.At(new Point(w.View.Width / 2, w.View.Height / 2)) is >= 0 and var x ? x : 0);
            Pic(w, "red");
            w.View.Without = true;
            Pic(w, "without");
        });
    }

    // the same set in the window of Get my character
    static void Run_charview() {
        var b = New("a");
        Gui(async f => {
            var d = Environment.GetEnvironmentVariable("HIDE_SET");
            var l = Shapes.Load(d).Select(m => (Hiding.Split(m), Path.Combine(d, m.Id + "_t00.png") is var p && File.Exists(p) ? p : null)).ToList();
            using var w = new CharacterWindow(l, l.Select(_ => System.Numerics.Matrix4x4.Identity).ToList(), true, _ => null) {
                StartPosition = FormStartPosition.Manual,
                Location = new(0, 0)
            };
            w.Show();
            await Task.Delay(100);
            T("opens", w.View.Parts == l.Count, w.View.Parts + "");
            Pic(w, "open");
            w.View.Toggle(0);
            Pic(w, "picked");
        });
    }

    // Steam, Epic and the game's own launcher, with made-up installs
    static void Run_versions() {
        var b = New("a");
        string Put(string p) {
            var d = Path.Combine(b.Dir, p);
            Directory.CreateDirectory(d);
            File.Copy(Path.Combine(TestFiles, "wwm.exe"), Path.Combine(d, "wwm.exe"));
            return d;
        }
        var epic = Put(@"Epic Games\WWMeet\Engine\Binaries\Win64r");
        var own = Put(@"Where Winds Meet\wwm_standard\Engine\Binaries\Win64r");
        Put(@"Where Winds Meet\wwm_standard\Engine\Binaries\Win64rh");
        var notes = Path.Combine(b.Dir, "Manifests");
        Directory.CreateDirectory(notes);
        Versions.EpicNotes = notes;
        Versions.Installed = () => new[] { Path.Combine(b.Dir, "Where Winds Meet"), @"Q:\gone", "" };
        Versions.Looked = () => Array.Empty<string>();
        void Item(string n, string name, string dir, string more) =>
            File.WriteAllText(Path.Combine(notes, n),
                "{\"DisplayName\":\"" + name + "\",\"InstallLocation\":\"" + dir.Replace("\\", "/") + "\"," + more + "}");
        Item("1.item", "Where Winds Meet",
                Path.Combine(b.Dir, @"Epic Games\WWMeet"),
                "\"CatalogNamespace\":\"ns1\",\"CatalogItemId\":\"it2\",\"AppName\":\"App3\",\"AppVersionString\":\"1.2.3\"");
        Item("2.item", "Another game", b.Home, "\"AppName\":\"Zed\"");
        File.WriteAllText(Path.Combine(notes, "3.item"), "{\"DisplayName\": 5");
        File.WriteAllText(Path.Combine(notes, "4.item"), "[]");
        var l = Versions.All();
        T("finds the Epic one", l.Any(p => p.Folder == epic && p.Shop == "Epic"), string.Join(" | ", l.Select(Versions.Label)));
        T("finds the one from its own launcher", l.Any(p => p.Folder == own && p.Shop == ""));
        T("each once, and nothing else", l.Count(p => p.Folder.StartsWith(b.Dir)) == 2 && l.All(p => File.Exists(Path.Combine(p.Folder, "wwm.exe"))));
        T("Epic starts it", Versions.Start(epic) == ("com.epicgames.launcher://apps/ns1%3Ait2%3AApp3?action=launch&silent=true", ""),
            Versions.Start(epic).ToString());
        T("any other starts in DirectX 12", Versions.Start(own) == (Path.Combine(own, "wwm.exe"), "--commandline-dx12-control=1"));
        T("Steam starts its own", Versions.Start(b.W) == ("steam://rungameid/3564740", ""));
        T("version numbers", Game.Build(epic) == "1.2.3" && Game.Build(own).StartsWith("20") && Game.Build(b.W) == "27614371", Game.Build(own));
        Item("1.item", "Where Winds Meet", Path.Combine(b.Dir, @"Epic Games\WWMeet"), "\"AppName\":\"App3\"");
        T("Epic without its other numbers",
            Versions.Start(epic).file == "com.epicgames.launcher://apps/App3?action=launch&silent=true",
            Versions.Start(epic).file);
        Versions.EpicNotes = Path.Combine(b.Dir, "none");
        T("no Epic on this PC is fine", Err(() => Versions.All()) == null);
        Versions.EpicNotes = notes;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var n in new[] { "LookAround", "FromWindows" }) {
            sw.Restart();
            var found = ((IEnumerable<string>)typeof(Versions).GetMethod(n, All).Invoke(null, null)).ToList();
            T(n + " on this PC is quick", sw.ElapsedMilliseconds < 4000, sw.ElapsedMilliseconds + " ms, " + string.Join(" | ", found));
        }
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            f.Go("Play");
            await Task.Delay(200);
            T("Steam: DirectX can be changed", Buttons(f).Any(x => x.Text.StartsWith("Change DirectX")));
            f.Go("Tools");
            await Task.Delay(150);
            var game = Tree(f).OfType<ToolCard>().First(x => x.Text == "Game");
            async Task Click() {
                Call(game, "OnClick", EventArgs.Empty);
                await Task.Delay(300);
            }
            Bot.OnForm = w => {
                Pic(w, "which");
                T("the list has them all and picking by hand",
                w.Controls.OfType<Control>().SelectMany(Tree).OfType<ComboBox>().Single().Items.Count >= 4);
                w.DialogResult = DialogResult.Cancel;
            };
            await Click();
            T("cancelled: same game", s.Win64r == b.W);
            Bot.OnForm = null;
            answers.Enqueue(new[] { "Epic:  " + epic });
            await Click();
            T("picking the Epic one", s.Win64r == epic && Settings.Load().Win64r == epic, s.Win64r + LastBox);
            f.Go("Play");
            await Task.Delay(200);
            T("no Steam button for it",
                !Buttons(f).Any(x => x.Text.StartsWith("Change DirectX")) && Get<Label>(f, "dx").Text.Contains("DirectX 12"), Get<Label>(f, "dx").Text);
            Pic(f, "epic");
            f.Go("Tools");
            answers.Enqueue(new[] { "rubbish" });
            Bot.Boxes.Clear();
            await Click();
            T("a made-up answer is refused", LastBox.Contains("Pick one") && s.Win64r == epic, LastBox);
            answers.Enqueue(new[] { "Pick it myself…" });
            Bot.Files.Enqueue(new[] { Path.Combine(own, "wwm.exe") });
            await Click();
            T("by hand", s.Win64r == own, s.Win64r);
            s.Win64r = Path.Combine(b.Dir, "gone");
            f.Go("Play");
            await Task.Delay(150);
            T("the help for a missing game", Game.Health(s)[0].text.Contains("Start it once"));
            T("starting a missing game", Game.Health(s).Count == 1);
        });
    }
}
