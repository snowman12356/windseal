using System.Numerics;
namespace WwmTool;

// Step 2: a click on a picture shows in the game what it's on. And reading that doesn't give up too early
public static partial class Drive {
    static void Run_lit() {
        var b = New("a");
        using var loader = new FakeLoader();
        Connected(async (f, s, hunter) => {
            const uint near = 0x10000001, far = 0x10000002, fresh = 0x10000003, wrong = 0x10000004, mate = 0x10000005;
            loader.Version = 9;
            string Lit() => string.Join(",", hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => (r.Ib & 15) + ":" + (r.Flag >> 3)).Order());
            var made = Path.Combine(b.Dir, "made");
            Synthetic(made, true);
            loader.Shape = Path.Combine(b.Dir, "shapes");
            Directory.CreateDirectory(loader.Shape);
            foreach (var (id, from) in new[] { (near, "0a1b2c3d"), (far, "0badcafe"), (fresh, "0badcafe") })
                File.Copy(Shapes.Raw(made, from), Path.Combine(loader.Shape, id.ToString("x8") + ".wwmmesh"));
            // the same picture, but its points are all in one half of the thing: another piece of the outfit
            var part = File.ReadAllBytes(Shapes.Raw(made, "0a1b2c3d"));
            int v0 = 40 + 9 * 52 + 3 * 16 + 2 * 12 + 148 * 4;
            for (int v = 0; v < 25 * 33; v++)
                BitConverter.GetBytes(BitConverter.ToSingle(part, v0 + 36 * v + 4) / 4).CopyTo(part, v0 + 36 * v + 4);
            File.WriteAllBytes(Path.Combine(loader.Shape, wrong.ToString("x8") + ".wwmmesh"), part);
            Directory.CreateDirectory(s.Previews);
            foreach (var id in new[] { near, far, fresh, wrong }) {
                using var p = new Bitmap(128, 128);
                using (var g = Graphics.FromImage(p))
                    g.FillRectangle(Brushes.Wheat, 20, 20, 70, 50);
                p.Save(Path.Combine(s.Previews, id.ToString("x8") + ".png"));
            }
            loader.Meshes = 2;
            f.Go("Make a mod");
            await Clicks(Get<AntdUI.Button>(f, "main1"), 1);
            await Task.Delay(300);
            Get<AntdUI.Checkbox>(f, "full").Checked = true;
            await Task.Delay(1200);
            Call(f, "Mark", new List<uint> { near });
            await Clicks(Get<AntdUI.Button>(f, "same"), 1);
            await Clicks(Get<AntdUI.Button>(f, "ex"), 1);
            await Wait(() => !Get<bool>(f, "Busy") && f.Change.setDir != null, 9000);
            var set = f.Change.setDir;
            await Task.Delay(500);
            string Info() => Get<Label>(f, "texInfo").Text;
            Control Card(uint id) => Gallery(f).Controls.Cast<Control>().First(c => Get<string>(c.Tag, "Png").Contains(id.ToString("x8")));
            PictureBox View(uint id) => Get<PictureBox>(Card(id).Tag, "View");
            void Click(uint id) => Call(View(id), "OnClick", EventArgs.Empty);
            T("it says a click shows it", Info().StartsWith("Click a picture to see it in the game"), Info());

            Bot.Started.Clear();
            Click(near);
            T("clicked: yellow in the game, also as it looks from afar", Lit() == "1:0,2:0" && loader.Look == 1, Lit() + ", look " + loader.Look);
            T("and it says so, without opening anything", Info().StartsWith("It's yellow") && Bot.Started.Count == 0, Info());
            Pic(f, "lit");
            await Task.Delay(900);
            T("it stays", Lit() == "1:0,2:0" && f.Change.Lit != null, Lit());
            Click(near);
            T("clicked again: it stops", Lit() == "" && f.Change.Lit == null && Info().StartsWith("Click a picture"), Lit());
            // a real double click: one click, then the second as a double one
            await Clicks(View(near), 2);
            T("double-click: opens it for editing", Bot.Started.Count == 1 && Bot.Started[0].Contains("_t00.png"), string.Join(" | ", Bot.Started));
            T("and it stays yellow", Lit() == "1:0,2:0", Lit());
            // a mod that changes it too: still yellow here, pink elsewhere
            ModMaker.MakeMod(s, "Mine", "", near, new[] { Sets.Find(set, near.ToString("x8") + "_t00.png") }, set);
            f.mods = Mods.List(s);
            await Task.Delay(700);
            T("yellow, also when a mod of yours changes it", Lit() == "1:0,2:0", Lit());
            Directory.Delete(Mods.List(s).First(m => m.Name == "Mine").Dir, true);
            f.mods = Mods.List(s);
            f.Make.Step(3);
            T("on to step 3: it stops", Lit() == "", Lit());
            f.Make.Step(2);
            Click(near);
            f.Make.Step(1);
            T("back in step 1, what's picked there shows again", f.Change.Lit == null && Lit() == string.Join(",", ((List<uint>)Call(f, "Chosen")).Select(x => (x & 15) + ":0").Order()), Lit());
            f.Make.Step(2);

            // off screen
            loader.Meshes = 0;
            await Task.Delay(100);
            for (int i = 0; i < 40; i++)
                await Task.Delay(50);
            Click(near);
            T("not on screen: it says so", Info().StartsWith("That isn't on screen"), Info());
            Click(near);

            // a far-away version nobody knew, and another piece with the same picture
            loader.Shown = new[] { fresh, wrong, mate };
            loader.Meshes = 6;
            await Wait(() => Sets.Same(set).Any(g => g.Contains(fresh)) && Get<HashSet<(string, uint)>>(f.Change, "other").Count > 0 && !Get<bool>(f.Change, "reading"), 15000);
            T("a new far-away version is found by itself", Sets.Same(set).Single() is var one && one[0] == near && one.Contains(fresh) && File.Exists(Shapes.Raw(set, fresh.ToString("x8"))), string.Join(",", Sets.Same(set).SelectMany(g => g).Select(x => x & 15)));
            T("another piece with the same picture isn't", !Sets.Same(set).Any(g => g.Contains(wrong)) && !File.Exists(Shapes.Raw(set, wrong.ToString("x8"))));
            T("its picture is there too", Gallery(f).Controls.Cast<Control>().Any(c => Get<string>(c.Tag, "Png").Contains(fresh.ToString("x8"))));

            // out of view while it was its turn, back a moment later
            loader.Shown = null;
            loader.Away = mate;
            await Task.Delay(1900);   // longer than something counts as on screen
            var tmp = Path.Combine(b.Dir, "read");
            Directory.CreateDirectory(tmp);
            var back = Task.Delay(1500).ContinueWith(_ => loader.Away = 0);
            var miss = await f.Live.Grab.ToSet(new() { near, mate }, tmp, a => { a(); return Task.CompletedTask; }, _ => { });
            T("out of view for a moment: read when it's back", miss is { Count: 0 } && File.Exists(Path.Combine(tmp, mate.ToString("x8") + "_t00.png")), miss?.Count + "");
            await back;
            loader.Away = mate;
            await Task.Delay(1800);
            var time = System.Diagnostics.Stopwatch.StartNew();
            miss = await f.Live.Grab.ToSet(new() { mate }, tmp, a => { a(); return Task.CompletedTask; }, _ => { });
            T("gone for good: it's told, and nobody waits long", miss is { Count: 1 } && time.ElapsedMilliseconds < 7000, time.ElapsedMilliseconds + " ms");
            Quiet("Make a mod");
        });
    }

    // two looks at the same people
    static void Run_twolooks() {
        Matrix4x4 At(float x, float turn = 0) => Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, 0, 0);
        People.Person P(params (uint ib, Matrix4x4 at)[] l) => new() { Wears = l.Select(x => new People.Worn(x.ib, 100, 1, x.at)).ToList() };
        var r = People.Both(new() { P((1, At(0)), (2, At(0))) }, new() { P((1, At(5, 1)), (2, At(5, 1)), (3, At(5, 1)), (4, Matrix4x4.CreateTranslation(0, 1, 0) * At(5, 1))) });
        T("a piece only the second look saw is added", r.Count == 1 && r[0].Wears.Select(x => x.Ib).SequenceEqual(new uint[] { 1, 2, 3, 4 }));
        T("where it would have stood in the first", r[0].Wears[2].At == At(0) && Vector3.Distance(r[0].Wears[3].Where, new(0, 1, 0)) < .001f, r[0].Wears[3].Where + "");
        r = People.Both(new() { P((1, At(0)), (2, At(0))), P((7, At(9)), (8, At(9))) }, new() { P((7, At(9)), (8, At(9)), (1, At(9))), P((1, At(0)), (2, At(0))) });
        T("what someone else has on stays theirs", r[0].Wears.Count == 2 && r[1].Wears.Count == 2);
        r = People.Both(new() { P((1, At(0)), (2, At(0))) }, new() { P((7, At(0)), (8, At(0))) });
        T("someone else in the same spot isn't mixed in", r[0].Wears.Count == 2);
        T("nobody in the first look: the second counts", People.Both(new(), new() { P((1, At(0))) }).Count == 1);
    }
}
