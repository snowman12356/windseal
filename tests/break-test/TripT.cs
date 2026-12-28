namespace WwmTool;

// Make a mod from start to end against the stand-in game: find something, get its pictures or its shape, change it, make the mod
public static partial class Drive {
    const uint Body = 0xb08e2121;   // the biggest mesh the stand-in draws

    static void Trip(Func<MainForm, Settings, Hunter, Task> go) {
        var b = LiveBox();
        var ini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(ini, "mods_dir = " + b.Mods + "\r\nmods_on = 1\r\n");
        StartGame();
        try {
            Gui(async f => {
                Bot.OnBox = (_, k) => k == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
                var hunter = Get<Hunter>(f, "hunter");
                await Wait(() => hunter.Connected, 15000);
                Call(f, "Go", "Make a mod");
                Call(f, "Step", 1);
                await Press(f, "Start", 1500);
                T("live", Get<bool>(f, "Active"));
                await go(f, Get<Settings>(f, "s"), hunter);
            });
        } finally { StopGame(); }
    }

    static int Blinking(Hunter h) => h.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).Distinct().Count();
    static List<uint> Chosen(MainForm f) => (List<uint>)Call(f, "Chosen");
    static Task Export(MainForm f, List<uint> l) => (Task)Call(f, "Export", l);
    static IEnumerable<uint> Lines(MainForm f) => Get<DataGridView>(f, "hg").Rows.Cast<DataGridViewRow>().Select(r => (uint)r.Tag);
    static Control Gallery(MainForm f) => Get<FlowLayoutPanel>(f, "gal");

    static string LoaderSays(Settings s) {   // the game still has its log open
        using var r = new StreamReader(new FileStream(Game.LoaderLog(s.Win64r), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return r.ReadToEnd();
    }

    static async Task Off(MainForm f, string mod) {
        var g = Grid(f);
        g.CurrentCell = g.Rows.Cast<DataGridViewRow>().First(r => ((Mod)r.Tag).Name == mod).Cells[1];
        await (Task)Call(f, "Flip");
    }

    static void Run_hunttest() => Trip(async (f, s, hunter) => {
        var full = Get<AntdUI.Checkbox>(f, "full");
        full.Checked = true;
        await Wait(() => Lines(f).Count() >= 3);
        T("nothing is picked at first", Chosen(f).Count == 0 && Blinking(hunter) == 0);
        Call(f, "Mark", new List<uint> { Body });
        await Wait(() => Blinking(hunter) == 1);
        T("what's picked blinks", Blinking(hunter) == 1);
        var before = Lines(f).ToList();
        Call(f, "Mark", before.Take(3).ToList());
        await Wait(() => Blinking(hunter) == 3);
        T("so do several, and the list keeps its order", Blinking(hunter) == 3 && Lines(f).Take(before.Count).SequenceEqual(before));
        var three = Chosen(f);
        await Export(f, three);
        var dir = Get<string>(f, "setDir");
        await Wait(() => Gallery(f).Controls.Count >= 3);
        T("three things make one set", Directory.GetFiles(dir, "*_t00.json").Length == 3, Gallery(f).Controls.Count + " pictures");
        foreach (var j in Directory.GetFiles(dir, "*t00.json"))
            File.SetLastWriteTime(Path.ChangeExtension(j, ".png"), DateTime.Now.AddMinutes(1));
        Call(f, "LoadGallery", dir);
        ModMaker.MakeMod(s, "Outfit", "Tests", 0, (List<string>)Call(f, "Ticked"));
        var made = Mods.List(s).First(m => m.Name == "Outfit");
        T("and one mod without mistakes", made.Meshes.Count == 3 && Mods.Check(s, made).Count == 0, string.Join("; ", Mods.Check(s, made)));
        Mods.Set(s, made, false);

        Call(f, "Step", 1);
        Call(f, "Mark", new List<uint>());
        T("nothing blinks after that", Blinking(hunter) == 0);
        full.Checked = false;
        await Press(f, "Grab my outfit", 300);
        await (Task)Call(f, "Main1");
        File.WriteAllText(Path.Combine(TestFiles, "wear.txt"), "x");
        await Task.Delay(900);
        await (Task)Call(f, "Main1");
        await Task.Delay(500);
        T("finds the outfit that was put on", Chosen(f).Count == 3 && Blinking(hunter) == 3, Chosen(f).Count + "");
        Call(f, "Mark", new List<uint>());
        full.Checked = false;

        await Press(f, "Something else", 200);
        int asked = 0;
        while (Get<Finder>(f, "finder") is { Done: false } q && asked++ < 40)
            await Press(f, q.Half.Contains(Body) ? "Yes, it's blinking" : "No", 60);
        T("yes and no lead to it", Get<Finder>(f, "finder").Left.SequenceEqual(new[] { Body }), asked + " questions");
        await Press(f, "Get it");
        await Wait(() => Get<int>(f, "stepNow") == 2, 15000);
        dir = Get<string>(f, "setDir");
        var png = Path.Combine(dir, Body.ToString("x8") + "_t00.png");
        await Wait(() => File.Exists(png));
        Png(png, 1024, 1024, Color.FromArgb(200, 40, 90));
        File.SetLastWriteTime(png, DateTime.Now.AddMinutes(1));
        await Wait(() => ((List<string>)Call(f, "Ticked")).Count == 1);
        T("a changed picture is ticked by itself", ((List<string>)Call(f, "Ticked")).Count == 1);
        Call(f, "Step", 3);
        Get<AntdUI.Input>(f, "nm").Text = "Live test";
        Get<AntdUI.Select>(f, "gp").Text = "Tests";
        await (Task)Call(f, "Build");
        T("the mod is made in its group", Mods.List(s).Any(m => m is { Name: "Live test", Group: "Tests", On: true }));
        await Off(f, "Live test");
        T("and turned off while the game runs", Mods.List(s).Any(m => m is { Name: "Live test", On: false }));
    });

    // with a real Blender, which runs without a window and without its own settings
    static void Run_shapetest() {
        if (Shapes.FindBlender(new Settings()) is not { } blender) {
            Note("skipped: Blender isn't installed");
            return;
        }
        Trip(async (f, s, hunter) => {
            await Export(f, new() { Body });
            var dir = Get<string>(f, "setDir");
            var m = Shapes.Load(dir).Single();
            T("reads the shape", m.Count == 7612 && m.Ranges.Count == 2 && m.Skinned && File.Exists(Shapes.Out(dir)), m.Count + " points, " + m.Ranges.Count + " parts");
            var script = Path.Combine(dir, "open in blender.py");
            IniText.Write(script, Shapes.Script(dir) + "\n" + "o = next(a for a in bpy.context.scene.objects if a.name.startswith('Part '))\n"
                + "for v in o.data.vertices: v.co.x *= 1.02\n"
                + "bpy.ops.wwm.send()\n");
            var i = new System.Diagnostics.ProcessStartInfo(blender) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "-b", "--factory-startup", "--python", script })
                i.ArgumentList.Add(a);
            using (var q = System.Diagnostics.Process.Start(i))
                await q.WaitForExitAsync();
            T("Blender sends it back", File.Exists(Shapes.Back(dir)));
            await Wait(() => Get<bool>(f, "shapeOk"), 15000);
            T("Windseal notices", Get<bool>(f, "shapeOk"), Get<Label>(f, "shapeInfo").Text);
            Call(f, "Step", 3);
            Get<AntdUI.Input>(f, "nm").Text = "Moved body";
            await (Task)Call(f, "Build");
            var made = Mods.List(s).FirstOrDefault(x => x.Name == "Moved body");
            T("the mod has no mistakes", made != null && Mods.Check(s, made).Count == 0);
            await Task.Delay(1500);
            T("the game draws it", LoaderSays(s).Contains("[TextureOverride_Moved_body] is ready"));
            await Off(f, "Moved body");
            T("and it can be turned off", Mods.List(s).Any(x => x is { Name: "Moved body", On: false }));
        });
    }
}
