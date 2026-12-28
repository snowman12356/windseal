using System.Reflection;
namespace WwmTool;

public static partial class Drive {
    // needs the stand-in game; uses its folder as the game folder
    static System.Diagnostics.Process game; static void StartGame() {
        var i = new System.Diagnostics.ProcessStartInfo(Path.Combine(TestFiles, "wwm.exe"),
        "--commandline-dx12-control=1") {
            WorkingDirectory = TestFiles, UseShellExecute = false,
            CreateNoWindow = true
        };
        game = System.Diagnostics.Process.Start(i);
    }
    static void StopGame() {
        try {
            if (!game.HasExited) {
                game.Kill();
                game.WaitForExit();
            }
        } catch { }
    }
    static Box LiveBox() {
        var b = New("live");
        b.W = Path.GetFullPath(TestFiles);
        b.Mods = Path.Combine(b.W,
        "mods");
        foreach (var d in Directory.GetDirectories(b.Mods + "\\Mods"))
            Directory.Delete(d,
        true);
        File.Delete(Path.Combine(b.W, "wear.txt"));
        File.Delete(Path.Combine(b.Mods, "d3dx_user.ini"));
        b.S = new Settings {
            Win64r = b.W, ModsDir = b.Mods
        };
        b.S.Save();
        return b;
    }

    static void Run_live() {
        var b = LiveBox();
        StartGame();
        try {
            Gui(async f => {
                var s = Get<Settings>(f, "s");
                var hunter = Get<Hunter>(f,
        "hunter");
                await Wait(() => hunter.Connected && hunter.Rows().Count >= 0, 9000);
                T("connects", hunter.Connected);
                await Task.Delay(1500);
                var hg = Get<DataGridView>(f, "hg");
                var full = Get<AntdUI.Checkbox>(f, "full");
                var more = Get<AntdUI.Checkbox>(f, "more");
                string Ask() =>
                    Get<Label>(f, "ask").Text;
                List<uint> Chosen() => (List<uint>)Call(f, "Chosen");
                int Blinking() =>
                    hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).Distinct().Count();
                bool Live() => Get<bool>(f, "live");
                void Mark(params uint[] k) =>
                    Call(f, "Mark", k.ToList());
                uint Id(int i) => (uint)hg.Rows[i].Tag;
                f.Go("Make a mod");
                await Press(f, "Start", 1500);
                T("Start", Live() && Ask() == "Look at it in the game", Ask());
                await Press(f, "Something else",
                    300);
                T("Something else", Ask() == "Is it blinking?" && Blinking() > 0, Ask());
                await Press(f, "Yes");
                await Press(f,
                    "No");
                int g = 0;
                while (Buttons(f).Any(x => x.Text.StartsWith("Yes")) && g++ < 20)
                    await Press(f, "No",
                    60);
                T("answering No to everything ends somewhere", Ask() is "Found it" or "Lost it", Ask());
                await Press(f, "Cancel",
                    200);
                T("Cancel stops the blinking", !Live() && Blinking() == 0, Blinking() + " blinking");
                await Press(f, "Start", 1200);
                full.Checked = true;
                await Task.Delay(500);
                more.Checked = true;
                await Task.Delay(300);
                T("Show the full list",
                    hg.Visible && hg.Rows.Count > 0, hg.Rows.Count + " lines");
                uint first = Id(0);
                Mark(first);
                await Task.Delay(300);
                T("selecting one blinks one",
                    Blinking() == 1);
                var flash = Get<AntdUI.Checkbox>(f, "flash");
                flash.Checked = false;
                await Task.Delay(200);
                T("Blink what I select, off",
                    Blinking() == 0);
                flash.Checked = true;
                await Task.Delay(200);
                T("and on", Blinking() == 1);
                await Press(f, "Copy ID");
                T("Copy ID",
                    Bot.Clip == first.ToString("x8"), Bot.Clip);
                T("and it is offered for Fix its mesh ID",
                    Get<List<uint>>(f, "found")[0] == first);
                answers.Enqueue(new[] { "My: thing/one" });
                await Press(f, "Name it");
                T("Name it",
                    s.Names.ContainsValue("My: thing/one"));
                Pic(f, "list");
                await Press(f, "Sort again");
                T("Sort again keeps the selection", Chosen().SequenceEqual(new[] { first }));
                await Press(f, "Show only new",
                    300);
                T("Show only new things empties the list", hg.Rows.Count == 0, hg.Rows.Count + " lines");
                await Press(f, "Show everything",
                    1000);
                T("Show everything brings it back", hg.Rows.Count > 0, hg.Rows.Count + " lines");
                var now = Get<AntdUI.Checkbox>(f,
                    "now");
                now.Checked = false;
                await Task.Delay(300);
                T("Only what's on screen now, off",
                    hg.Rows.Count > 0);
                now.Checked = true;
                await Task.Delay(800);
                Mark(Id(0), Id(1));
                await Press(f, "Deselect all");
                T("Deselect all",
                    Chosen().Count == 0 && Blinking() == 0);
                Mark(Id(0), Id(1));
                await Task.Delay(100);
                object[] esc = {
            new Message(), Keys.Escape };
                typeof(MainForm).GetMethod("ProcessCmdKey", All)
            .Invoke(f, esc);
                T("Esc deselects", Chosen().Count == 0);
                // cancel in the middle of reading pictures
                Mark(Id(0), Id(1), Id(2));
                await Task.Delay(100);
                B(f, "Get all 3").PerformClick();
                await Task.Delay(500);
                bool could = Buttons(f)
                    .Any(x => x.Text == "Cancel");
                if (could)
                    await Press(f, "Cancel", 200);
                await Wait(() => !Get<bool>(f, "busy"),
                    14000);
                await Task.Delay(500);
                T("Cancel while pictures are being read stays on step 1", Get<int>(f, "stepNow") == 1,
                    "step " + Get<int>(f, "stepNow") + ", live " + Live() + ", box: " + LastBox);
                T("and leaves no half-read set",
                    !Directory.Exists(s.Textures) || Directory.GetDirectories(s.Textures).Length == 0, Directory.Exists(s.Textures)
                    ? string.Join(",", Directory.GetDirectories(s.Textures).Select(Path.GetFileName)) : "");
                Call(f, "Step", 1);
                await Task.Delay(200);
                if (!Live())
                    await Press(f, "Start", 1300);
                full.Checked = true;
                await Task.Delay(600);
                Mark(0xb08e2121);
                await Task.Delay(100);
                await Press(f, "Get it",
                    300);
                await Wait(() => Get<int>(f, "stepNow") == 2, 12000);
                await Task.Delay(900);
                T("Get it", Get<FlowLayoutPanel>(f, "gal").Controls.Count > 0,
                    Get<FlowLayoutPanel>(f, "gal").Controls.Count + " pictures " + LastBox);
                T("what I got is offered first for Fix its mesh ID",
                    Get<List<uint>>(f, "found")[0] == 0xb08e2121);
                Pic(f, "got");
                T("Edit its shape in Blender starts Blender",
                    Err(() => B(f, "Edit its shape").PerformClick()) == null && Bot.Started.Last().Contains("open in blender.py"), Bot.Started.LastOrDefault());
                await Press(f, "Start over", 300);
                T("Start over", Get<int>(f, "stepNow") == 1 && !Live() && Blinking() == 0);
                // reload, then the game dies under every kind of work
                f.Go("My mods");
                await Task.Delay(800);
                await Press(f, "Reload in game", 1500);
                T("Reload in game", LastBox == "" || !LastBox.Contains("didn't answer"),
                    LastBox);
                Mod(b, "Hat", "[TextureOverride_Hat]\nhash = 0a1b2c3d\nhandling = skip\n");
                f.Go("My mods");
                await Task.Delay(100);
                Pick(f,
                    m => m.Name == "Hat");
                await Press(f, "Turn on / off", 500);
                T("a mod can be switched while the game runs", Find(b, "Hat") is { On: false },
                    LastBox);
                Bot.Boxes.Clear();
                f.Go("Make a mod");
                Call(f, "Step", 1);
                await Press(f, "Start",
                    1200);
                full.Checked = true;
                await Task.Delay(500);
                Mark(0xb08e2121);
                await Task.Delay(60);
                B(f, "Get it")
                    .PerformClick();
                await Task.Delay(120);
                StopGame();
                await Wait(() => !Get<bool>(f, "busy"),
                    9000);
                await Task.Delay(1200);
                T("the game closing while pictures are read is explained", !Get<bool>(f, "busy") && LastBox != "",
                    LastBox);
                await Wait(() => !Live(), 6000);
                T("and hunting stops",
                    !Live());
                f.Go("My mods");
                await Task.Delay(100);
                Bot.Boxes.Clear();
                T("the reload button goes away", await Gone(f));
                Pick(f,
                    m => m.Name == "Hat");
                await Press(f, "Turn on / off", 300);
                T("mods can still be switched", Find(b, "Hat") is { On: true }, LastBox);
            });
        } finally { StopGame(); }
    }

    static async Task<bool> Gone(MainForm f) {
        await Wait(() => !Buttons(f).Any(x => x.Text.StartsWith("Reload")), 5000);
        return !Buttons(f)
        .Any(x => x.Text.StartsWith("Reload"));
    }

    // random pressing: any page, any button, any tick box, any answer. "live" as the second word plays against the stand-in game
    static void Run_monkey(string[] a) {
        int seed = int.Parse(a[0]);
        bool live = a.Length > 1;
        Name = "monkey_"
        + string.Join("_", a);
        var r = new Random(seed);
        var b = live
        ? LiveBox()
        : New("m" + seed);
        if (live)
            StartGame();
        Set(b, "0a1b2c99");
        Set(b, "0a1b2c98 Cape");
        Mod(b, @"G1\Twin", "[TextureOverride_1]\nhash = 77770001\n");
        Mod(b,
        @"G2\Twin", "[TextureOverride_2]\nhash = 77770002\n");
        var zip = Zip(b, "Good.zip",
        ("Good/g.ini", "[TextureOverride_G]\nhash = 0000beef\n"));
        Png(Path.Combine(b.Dir, "p.png"), 8, 8, Color.Red);
        Dds4(Path.Combine(b.Dir, "d.dds"), 8,
        8);
        Directory.CreateDirectory(Path.Combine(b.Dir, "empty"));
        string[] words = {
        "", "Hat", "x", "帽子", "G1", "0a1b2c3d", "F6", "a\\b\\c", "..", "DISABLED_q", "deadbeef", "Good", "con" };
        string W() =>
        words[r.Next(words.Length)];
        var pool = new[] { zip, Path.Combine(b.Dir, "p.png"), Path.Combine(b.Dir, "d.dds"), Path.Combine(b.W, "wwm.exe"),
            Path.Combine(b.Dir, "empty"), b.Dir, Path.Combine(b.Dir, "none.zip") };
        Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? r.Next(3) > 0 ? DialogResult.Yes : DialogResult.No
            : DialogResult.OK;
        Bot.OnFile = w => {
            if (r.Next(4) == 0)
                return null;
            if (w.StartsWith("save"))
                return new[] {
            Path.Combine(b.Dir, "out" + r.Next(3) + ".zip") };
            if (w.StartsWith("folder"))
                return new[] {
            new[] { Path.Combine(b.Dir, "empty"), b.Dir, Path.Combine(b.Dir, "place" + r.Next(3)) }[r.Next(3)] };
            if (w.Contains("wwm.exe"))
                return new[] {
            Path.Combine(b.W, "wwm.exe") };
            if (w.Contains("archives"))
                return new[] { r.Next(2) == 0 ? zip : pool[6] };
            if (w.Contains("DDS"))
                return new[] {
            pool[2] };
            if (w.Contains("Pictures"))
                return new[] { pool[1] };
            return new[] { pool[3] };
        };
        Bot.OnForm = f => {
            var t = f;
            _ = Go();
            async Task Go() {
                for (int k = 0; k < r.Next(1, 5)
            && t.Visible; k++) {
                    foreach (var c in Tree(t)
            .Where(c => c is TextBox { Multiline: false } or ComboBox { DropDownStyle: ComboBoxStyle.DropDown }))
                        c.Text = W();
                    if (t is IniEditor e
            && r.Next(2) == 0)
                        e.Box.AppendText("; " + W() + "\r\n");
                    var l = Buttons(t);
                    if (l.Count > 0
            && r.Next(4) > 0)
                        l[r.Next(l.Count)].PerformClick();
                    await Task.Delay(30);
                }
                int tries = 0;
                while (t.Visible
            && tries++ < 40) {
                    if (t.Modal)
                        t.DialogResult = DialogResult.Cancel;
                    t.Close();
                    await Task.Delay(20);
                }
            }
        };
        int steps = 0;
        var trail = new Queue<string>();
        try {
            Gui(async f => {
                var stop = clock.ElapsedMilliseconds
            + 32000;
                var err0 = 0;
                while (clock.ElapsedMilliseconds < stop) {
                    steps++;
                    string did;
                    var pages = new[] { "Play", "My mods", "Make a mod", "Tools",
            "Library" };
                    int k = r.Next(100);
                    try {
                        if (k < 12) {
                            did = "page "
                + pages[r.Next(5)];
                            f.Go(did[5..]);
                        } else if (k < 18) {
                            f.GetType().GetField("started", All).SetValue(f, default(DateTime));
                            var p = Tree(f)
                .OfType<PlayButton>().Where(x => x.Visible && x.Enabled)
                .ToList();
                            did = "play";
                            if (p.Count > 0)
                                Call(p[r.Next(p.Count)], "OnClick", EventArgs.Empty);
                        } else if (k < 26) {
                            var l = Tree(f)
                .OfType<ToolCard>().Where(x => x.Visible)
                .ToList();
                            did = "card";
                            if (l.Count > 0) {
                                var x = l[r.Next(l.Count)];
                                did += " "
                + x.Text;
                                Call(x, "OnClick", EventArgs.Empty);
                            }
                        } else if (k < 55) {
                            var l = Buttons(f)
                .Where(x => !x.Text.StartsWith("Uninstall") || Bot.Started.Any(q => q.Contains("cmd.exe")))
                .ToList();
                            did = "none";
                            if (l.Count > 0) {
                                var x = l[r.Next(l.Count)];
                                did = "button "
                + x.Text;
                                x.PerformClick();
                            }
                        } else if (k < 65) {
                            var l = Tree(f)
                .OfType<AntdUI.Checkbox>().Where(x => x.Visible)
                .ToList();
                            did = "tick";
                            if (l.Count > 0) {
                                var x = l[r.Next(l.Count)];
                                did += " "
                + x.Text;
                                x.Checked = !x.Checked;
                            }
                        } else if (k < 78) {
                            var g = Tree(f)
                .OfType<DataGridView>()
                .FirstOrDefault(x => x.Visible
                && x.Rows.Count > 0);
                            did = "row";
                            if (g != null) {
                                g.CurrentCell = g.Rows[r.Next(g.Rows.Count)].Cells[1];
                            }
                        } else if (k < 88) {
                            var it = AllItems(f);
                            var x = it[r.Next(it.Count)];
                            did = "menu "
                + x.Text;
                            x.PerformClick();
                        } else if (k < 91) {
                            did = "step";
                            Call(f, "Step",
                r.Next(1, 4));
                        } else if (k < 94) {
                            did = "size";
                            f.Size = new(r.Next(200, 1900),
                r.Next(200, 1100));
                        } else if (k < 96) {
                            did = "drop";
                            typeof(Control).GetMethod("OnDragDrop", All)
                .Invoke(f,
                new object[] {
                    new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { pool[r.Next(2)], zip }), 0, 0, 0, DragDropEffects.Copy,
                        DragDropEffects.Copy) });
                        } else {
                            did = "type";
                            Get<AntdUI.Input>(f,
                "nm").Text = W();
                        }
                    } catch (Exception e) {
                        var x = e;
                        while (x is TargetInvocationException
                && x.InnerException != null)
                            x = x.InnerException;
                        did = "CRASH";
                        unhandled.Add(x.GetType().Name + ": " + x.Message + " @ "
                + (x.StackTrace ?? "").Split('\n')
                .FirstOrDefault(q => q.Contains("WwmTool"))?.Trim());
                    }
                    trail.Enqueue(did);
                    if (trail.Count > 8)
                        trail.Dequeue();
                    await Task.Delay(r.Next(5,
                60));
                    if (unhandled.Count > err0) {
                        Note("after: " + string.Join(" > ", trail) + "  => "
                    + unhandled[^1]);
                        err0 = unhandled.Count;
                        if (err0 > 12)
                            break;
                    }
                    if (live && steps % 260 == 0) {
                        StopGame();
                        await Task.Delay(300);
                        StartGame();
                    }
                }
                await Wait(() => !f.UseWaitCursor && !Get<bool>(f, "busy"),
                        12000);
                T("not stuck at the end", !Get<bool>(f, "busy") && !f.UseWaitCursor);
                T("the mods list still opens",
                        Err(() => f.Go("My mods")) == null);
                T("no half-moved mods",
                        !Directory.Exists(Get<Settings>(f, "s").ModsDir + "\\Mods")
                            || Directory.GetDirectories(Get<Settings>(f, "s").ModsDir + "\\Mods", "*.part",
                            SearchOption.AllDirectories).Length == 0);
            });
        } finally { if (live) StopGame(); }
        T(steps + " random actions, " + Bot.Boxes.Count + " messages answered, " + forms.Count + " windows",
            steps > 200);
        var raw = Bot.Boxes.Where(x => x.Contains("Object reference") || x.Contains("Parameter") || x.Contains("Index")
                || x.Contains("Could not find") || x.Contains("system cannot") || x.Contains("being used by another") || x.Contains("invalid")
                || x.Contains("denied") || x.Contains("Nullable") || x.Contains("Collection was") || x.Contains("Sequence") || x.Contains("Cross-thread")
                || x.Contains("disposed") || x.Contains("syntax is incorrect"))
            .GroupBy(x => x.Length > 170 ? x[..170] : x)
            .ToList();
        T("no raw system errors shown", raw.Count == 0, string.Join(" | ", raw.Select(g => g.Count() + "× " + g.Key)));
    }
}
