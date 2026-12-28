namespace WwmTool;

public static partial class Drive {
    static void Run_library() {
        var ini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(ini,
        System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(ini), @"(?m)^mods_dir = [^\r\n]*",
            _ => "mods_dir = " + Path.GetFullPath(TestFiles)
                + "\\mods"));
        var b = LiveBox();
        StartGame();
        try {
            Gui(async f => {
                var s = Get<Settings>(f, "s");
                var hunter = Get<Hunter>(f,
                "hunter");
                var wall = Get<Tiles>(f, "wall");
                string Info() =>
                Get<Label>(f, "libInfo").Text;
                bool Coll() =>
                Get<bool>(f, "collecting");
                f.Go("Library");
                await Task.Delay(300);
                T("an empty library says what to do", Info().StartsWith("Empty"), Info());
                Pic(f,
                    "empty");
                await Wait(() => hunter.Connected, 9000);
                await Task.Delay(1200);
                var t0 = clock.ElapsedMilliseconds;
                await Press(f, "Start collecting",
                    900);
                T("collecting starts", Coll() && B(f, "Stop collecting") != null, Info());
                await Wait(() => Info().Contains("All on screen saved"),
                    26000);
                int all = hunter.Meshes(true)
                    .Count(m => m.Known);
                T("everything on screen is collected", wall.Items.Count == all && all > 2,
                    wall.Items.Count + " of " + all + " in " + (clock.ElapsedMilliseconds - t0) + " ms");
                T("nothing blinked",
                    hunter.Rows().All(r => (r.Flag & 1) == 0));
                await Press(f, "Stop collecting", 900);
                T("collecting stops", !Coll(), Info());
                Pic(f, "full");
                var pngs = Directory.GetFiles(s.Library, "*.png", SearchOption.AllDirectories).Where(p => !p.EndsWith("thumb.png"))
                    .ToList();
                int inItems = pngs.Count(p => !p.Contains(".pictures")),
                    store = pngs.Count(p => p.Contains(".pictures"));
                int different = pngs.Where(p => !p.Contains(".pictures"))
                        .Select(p => p.EndsWith("_alpha.png") + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p)))).Distinct()
                        .Count();
                T("each different picture is stored once", store == different,
                        inItems + " pictures, " + different + " different, " + store + " stored");
                T("no half things",
                        Directory.GetDirectories(s.Library, "*.part").Length == 0);
                T("each has a shape and a picture of it",
                        wall.Items.All(a => File.Exists(a.Thumb) && Directory.Exists(a.Dir + "\\shape") && a.Triangles > 0));
                await Press(f, "Start collecting", 1500);
                T("a second go collects nothing twice", Get<int>(f, "gained") == 0 && Info().Contains("All on screen saved"),
                    Info());
                await Press(f, "Stop collecting", 900);
                wall.Pick(new[] { "b08e2121" });
                answers.Enqueue(new[] { "Test body" });
                await Press(f, "Name it");
                T("Name it",
                    s.Label(0xb08e2121) == "Test body");
                var find = Get<TextBox>(f, "libFind");
                find.Text = "test bo";
                await Task.Delay(60);
                T("search by name",
                    wall.Items.Count == 1);
                find.Text = "zzz";
                await Task.Delay(60);
                T("a search with no match",
                    wall.Items.Count == 0 && wall.Selected.Count == 0);
                find.Text = "";
                var on = Get<AntdUI.Checkbox>(f,
                    "libNow");
                on.Checked = true;
                await Task.Delay(900);
                T("On screen now", wall.Items.Count == all, wall.Items.Count + "");
                on.Checked = false;
                wall.Pick(new[] { "b08e2121" });
                await Press(f, "Blink it", 300);
                T("Blink it in the game", hunter.Rows().Any(r => r.Ib == 0xb08e2121 && (r.Flag & 1) != 0),
                    LastBox);
                await Task.Delay(5200);
                T("and it stops by itself", hunter.Rows().All(r => (r.Flag & 1) == 0));
                // using a thing copies it, so the library stays as the game had it
                var libPng = Library.Colour(Path.Combine(s.Library, "b08e2121"), "b08e2121");
                var was = File.ReadAllBytes(libPng);
                await Press(f, "Use it",
                    700);
                await Wait(() => Get<int>(f, "stepNow") == 2);
                var set = Get<string>(f, "setDir");
                T("Use it opens step 2 with its pictures and shape",
                    Get<FlowLayoutPanel>(f, "gal").Controls.Count > 0 && File.Exists(Shapes.Out(set)) && Path.GetFileName(set) == "b08e2121 Test body",
                    set + LastBox);
                T("nothing is ticked before I change it", ((List<string>)Call(f, "Ticked")).Count == 0);
                Png(Path.Combine(set, "b08e2121_t00.png"), 64,
                    64, Color.Lime);
                T("editing the copy leaves the library alone", File.ReadAllBytes(libPng).SequenceEqual(was));
                f.Go("Library");
                await Task.Delay(400);
                wall.Pick(new[] { "b08e2121" });
                await Press(f, "Edit in Blender", 900);
                T("Edit in Blender",
                    Bot.Started.LastOrDefault()?.Contains("open in blender.py") == true, Bot.Started.LastOrDefault() + LastBox);
                f.Go("Library");
                await Task.Delay(400);
                // one step: my picture on the thing, in the game
                var mine = Path.Combine(b.Dir, "mine.png");
                Png(mine, 300, 100,
                    Color.Red);
                wall.Pick(new[] { "b08e2121" });
                Bot.Boxes.Clear();
                Bot.Files.Enqueue(new[] { mine });
                await Press(f, "Swap its picture",
                    2200);
                var mod = Find(b, "Test body");
                T("Swap its picture makes a mod that's on",
                    mod is { On: true } && mod.Meshes.Single() == 0xb08e2121 && Mods.Check(s, mod).Count == 0,
                    LastBox + (mod == null ? "" : string.Join("; ", Mods.Check(s, mod))));
                var px = Dds.Read(mod.Dir + "\\t00.dds", out int w, out int h,
                    out _);
                var want = Library.Size(libPng);
                T("stretched to the original size, in my colour", (w, h) == want && px[0] > 200 && px[1] < 40,
                    w + "×" + h + " colour " + px[0] + "," + px[1]);
                T("the wall shows it's changed", wall.Mark(One(f)) == "Changed by Test body", wall.Mark(One(f)));
                Png(mine, 128, 128, Color.Blue);
                Bot.Files.Enqueue(new[] { mine });
                await Press(f, "Swap its picture", 2200);
                px = Dds.Read(mod.Dir + "\\t00.dds", out w,
                    out _, out _);
                T("swapping again updates the same mod", Mods.List(s).Count == 1 && px[2] > 200 && w == 128, LastBox);
                Png(mine, 64, 64,
                    Color.Lime);
                var tile = wall.Items.FindIndex(a => a.Id != "b08e2121");
                var other = wall.Items[tile];
                var box = (Rectangle)Call(wall, "Box",
                    tile);
                var at = wall.PointToScreen(new Point(box.X + 20, box.Y + 20));
                typeof(Control).GetMethod("OnDragDrop", All)
                    .Invoke(f,
                    new object[] {
                new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { mine }), 0, at.X, at.Y, DragDropEffects.Copy,
                    DragDropEffects.Copy) });
                await Task.Delay(2200);
                T("a picture dropped on a thing goes on that thing",
            Mods.List(s).Any(m => m.Meshes.Contains(other.Ib)), LastBox);
                File.WriteAllText(mine,
            "junk");
                Bot.Files.Enqueue(new[] { mine });
                wall.Pick(new[] { other.Id });
                int c0 = Mods.List(s).Count;
                await Press(f, "Swap its picture",
            500);
                T("a broken picture is explained and changes nothing", LastBox.Contains("can't be read") && Mods.List(s).Count == c0,
            LastBox);
                foreach (var m in Mods.List(s))
                    Mods.Remove(s, m);
                // reading for step 1 and collecting at the same time take turns; then the game dies in the middle
                Library.Delete(s, assets(f));
                f.Go("Library");
                await Task.Delay(300);
                T("deleting everything leaves no pictures behind",
                    Directory.GetFiles(s.Library, "*", SearchOption.AllDirectories).Length == 0,
                    Directory.GetFiles(s.Library, "*", SearchOption.AllDirectories).Length + " files left");
                await Press(f, "Start collecting",
                    500);
                Bot.Boxes.Clear();
                var ex = (Task)typeof(MainForm).GetMethod("Export", All)
                    .Invoke(f, new object[] { new List<uint> { 0xb08e2121 } });
                await Wait(() => ex.IsCompleted, 12000);
                T("Get it works while collecting",
                    ex.IsCompletedSuccessfully && Get<FlowLayoutPanel>(f, "gal").Controls.Count > 0,
                    LastBox + ex.Exception?.InnerException?.Message);
                f.Go("Library");
                await Task.Delay(100);
                StopGame();
                await Wait(() => !Coll(),
                    9000);
                await Task.Delay(300);
                T("the game closing stops collecting and says so", !Coll() && Info().Contains("Collected"),
                    Info());
                T("and what was collected is whole", Library.List(s).All(a => File.Exists(a.Thumb)) && !Buttons(f).Any(x => x.Text.StartsWith("Blink")));
                Bot.Boxes.Clear();
                Bot.OnBox = (_, _) => DialogResult.No;
                await Press(f, "Start collecting");
                T("with the game closed it offers to start it",
                    LastBox.Contains("Start the game"), LastBox);
                Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo
                    ? DialogResult.Yes
                    : DialogResult.OK;
                if (wall.Items.Count > 0) {
                    wall.Pick(new[] { wall.Items[0].Id });
                    int n0 = wall.Items.Count;
                    await Press(f, "Delete…",
                    500);
                    T("Delete…", wall.Items.Count == n0 - 1, LastBox);
                }
            });
        } finally { StopGame(); }
    }

    static Asset One(MainForm f) => Get<Tiles>(f, "wall").Selected.Single(); static List<Asset> assets(MainForm f) => Get<List<Asset>>(f, "assets");

    // two made-up things with one picture in common; the stand-in game has none that share
    static void Run_shared() {
        var s = New("a").S;
        string Store() => Path.Combine(s.Library, ".pictures");
        int Stored() => Directory.GetFiles(Store()).Length;
        Asset Add(uint ib,
            params (int slot, byte shade)[] l) {
            var part = Path.Combine(s.Library,
                ib.ToString("x8")
                    + ".part");
            Directory.CreateDirectory(part);
            foreach (var (slot, shade) in l) {
                var t = new byte[48 + 16 * 8 * 4];
                Array.Fill(t, shade, 48,
                    t.Length - 48);
                "WWMTEX1"u8.CopyTo(t);
                BitConverter.GetBytes(16)
                    .CopyTo(t, 8);
                BitConverter.GetBytes(8).CopyTo(t, 12);
                BitConverter.GetBytes(28).CopyTo(t, 16);
                BitConverter.GetBytes(slot)
                    .CopyTo(t, 20);
                File.WriteAllBytes(Path.Combine(part, "t" + slot.ToString("00") + ".wwmtex"), t);
            }
            return Library.Add(s,
                ib, part);
        }
        string[] Pngs(Asset a) =>
            Directory.GetFiles(a.Dir, a.Id + "_t*.png");
        var one = Add(1, (0, 10), (3, 20));
        var two = Add(2, (0, 10), (1, 30));
        int used = Pngs(one).Length
                + Pngs(two).Length;
        T("a picture two things share is stored once", used == 8 && Stored() == 6, used + " pictures, " + Stored() + " stored");
        var was = Pngs(two).Select(File.ReadAllBytes)
            .ToList();
        Library.Delete(s, new() { one });
        T("deleting one leaves the other's pictures whole",
            Stored() == 4 && Pngs(two).Select(File.ReadAllBytes).Zip(was).All(x => x.First.SequenceEqual(x.Second)) && Pngs(two).Length == was.Count,
            Stored() + " stored");
        Library.Delete(s, new() { two });
        T("deleting both leaves none", Stored() == 0, Stored() + " stored");
    }

    // 3,000 things: opening, searching and scrolling have to stay quick
    static void Run_biglib() {
        var b = New("a");
        var r = new Random(3);
        var lib = b.S.Library;
        for (int i = 0; i < 3000; i++) {
            var d = Path.Combine(lib,
        (0x10000000 + i * 7919).ToString("x8"));
            Directory.CreateDirectory(d);
            File.WriteAllText(d + "\\item.json",
        "{\"triangles\":" + r.Next(9999) + ",\"pictures\":1,\"added\":\"2026-12-27T10:00:00\"}");
            if (i < 60)
                Png(d + "\\thumb.png", 192, 192,
        Color.FromArgb(r.Next(255), r.Next(255), r.Next(255)));
        }
        Directory.CreateDirectory(lib
        + "\\junk");
        Directory.CreateDirectory(lib + "\\deadbeef");
        File.WriteAllText(lib + "\\deadbeef\\item.json",
        "{bad");
        Gui(async f => {
            var wall = Get<Tiles>(f,
            "wall");
            var t = clock.ElapsedMilliseconds;
            f.Go("Library");
            await Wait(() => wall.Items.Count > 0);
            T("3,000 things open quickly, damaged ones left out",
            wall.Items.Count == 3000 && clock.ElapsedMilliseconds - t < 3000,
            wall.Items.Count + " in " + (clock.ElapsedMilliseconds - t)
                + " ms");
            t = clock.ElapsedMilliseconds;
            for (int i = 0; i < 40; i++) {
                Call(wall, "Scroll", i * 900);
                wall.Refresh();
            }
            T("scrolling is smooth",
            clock.ElapsedMilliseconds - t < 1600, (clock.ElapsedMilliseconds - t) / 40 + " ms a page");
            t = clock.ElapsedMilliseconds;
            Get<TextBox>(f,
            "libFind").Text = "1000";
            T("search is quick", clock.ElapsedMilliseconds - t < 300,
            wall.Items.Count + " found, " + (clock.ElapsedMilliseconds - t) + " ms");
            Get<TextBox>(f,
            "libFind").Text = "";
            foreach (var k in new[] { Keys.End, Keys.Down, Keys.Right, Keys.Up, Keys.Left, Keys.Control | Keys.A })
                Call(wall, "OnKeyDown",
            new KeyEventArgs(k));
            T("Ctrl+A selects all", wall.Selected.Count == 3000);
            await Press(f, "Use these");
            T("too many at once is refused",
            LastBox.Contains("12"), LastBox);
            f.Size = f.MinimumSize;
            await Task.Delay(200);
            Pic(f, "small");
        });
    }
}
