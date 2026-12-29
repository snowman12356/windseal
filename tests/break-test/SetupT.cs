namespace WwmTool;

// Set up: the mod loader, its settings and a mods folder, in one go, and nothing changed when it fails
public static partial class Drive {
    // a game nothing was ever done to, and Windseal's folder with the loader in it
    static Box Bare(string name) {
        var b = New(name);
        File.Move(Path.Combine(b.W, "dxgi.dll"), Path.Combine(Directory.CreateDirectory(Path.Combine(b.Home, "Loader")).FullName, "dxgi.dll"));
        foreach (var f in new[] { Path.Combine(b.W, "wwm_dx12.ini"), Path.Combine(b.W, "windseal_loader.log"), Path.Combine(b.Home, "settings.json") })
            File.Delete(f);
        Directory.Delete(b.Mods, true);
        b.S = new Settings { Win64r = b.W };
        return b;
    }

    static void Run_setup() {
        var b = Bare("new");
        var s = b.S;
        string dll = Path.Combine(b.W, "dxgi.dll"), off = dll + ".off", ini = Path.Combine(b.W, "wwm_dx12.ini"), mods = Path.Combine(b.Dir, "My mods 帽子");
        T("it's needed", Setup.Needed(s) && !Setup.Ready(s));
        T("nothing chosen: a folder next to Windseal", Setup.SuggestMods(s) == Path.Combine(b.Home, "WWM Mods") || Setup.SuggestMods(s) == Path.Combine(b.Home + "\\", "WWM Mods"), Setup.SuggestMods(s));
        T("done in one go", Err(() => Setup.Run(s, b.W, mods + "\\")) is null && Setup.Ready(s) && !Setup.Needed(s));
        T("the loader is in the game", Game.LoaderVersion(b.W) == Setup.BundledVersion && Setup.BundledVersion != "");
        T("it knows the mods folder", LoaderIni.ModsDir(b.W) == mods && s.ModsDir == mods && Settings.Load().ModsDir == mods, File.ReadAllText(ini));
        T("a mod can be added right away", Err(() => Mods.Install(s, Zip(b, "Hat.zip", ("Hat/Hat.ini", "[TextureOverrideA]\nhash = 0a1b2c3d\nhandling = skip\n")))) is null && Mods.List(s).Count == 1);
        T("nothing is wrong on the Play page", Game.Health(s).All(x => x.ok), string.Join(" | ", Game.Health(s).Where(x => !x.ok)));
        var was = All_(b.W);
        T("doing it again changes nothing", Err(() => Setup.Run(s, b.W, mods)) is null && All_(b.W).SequenceEqual(was) && Mods.List(s).Count == 1);

        var other = Path.Combine(b.Dir, "other");
        T("another, empty folder starts as a copy", Err(() => Setup.Run(s, b.W, other)) is null && Mods.List(s).Count == 1 && s.ModsDir == other && Directory.Exists(mods));

        // folders that can't be used
        foreach (var (d, what) in new[] { (Path.Combine(b.W, "mods"), "inside the game"), (Path.GetPathRoot(b.W), "a whole drive"), ("mods", "half a path"), ("", "none"), (b.Home, "one with other things in it") }) {
            var e = Err(() => Setup.Run(s, b.W, d));
            T("a mods folder that can't be used is refused: " + what, Friendly(e) && s.ModsDir == other && !Directory.Exists(Path.Combine(b.W, "mods")), e);
        }

        // someone else's dxgi.dll
        b = Bare("other");
        s = b.S;
        dll = Path.Combine(b.W, "dxgi.dll");
        ini = Path.Combine(b.W, "wwm_dx12.ini");
        mods = Path.Combine(b.Dir, "m");
        File.WriteAllText(dll, "someone else's");
        T("someone else's dxgi.dll is noticed", Setup.Others(b.W).Count == 1);
        List<string> kept = null;
        T("and kept", Err(() => kept = Setup.Run(s, b.W, mods)) is null && kept.Count == 1 && File.ReadAllText(kept[0]) == "someone else's" && Game.IsLoader(dll));

        // a step that fails halfway
        b = Bare("fail");
        s = b.S;
        dll = Path.Combine(b.W, "dxgi.dll");
        ini = Path.Combine(b.W, "wwm_dx12.ini");
        mods = Path.Combine(b.Dir, "m");
        File.WriteAllText(dll, "someone else's");
        File.WriteAllText(ini, "[wwm-dx12]\r\ndebug = 0\r\n");
        was = All_(b.W);
        File.SetAttributes(ini, FileAttributes.ReadOnly);
        var err = Err(() => Setup.Run(s, b.W, mods));
        File.SetAttributes(ini, FileAttributes.Normal);
        T("a failure halfway is explained", Friendly(err), err);
        T("and everything is as it was", All_(b.W).SequenceEqual(was) && File.ReadAllText(dll) == "someone else's" && !Directory.Exists(mods) && s.ModsDir == "", string.Join(", ", All_(b.W)));
        Directory.CreateDirectory(mods);
        File.WriteAllText(ini, "[wwm-dx12]\r\nmods_on = 0\r\ndebug = 0");
        T("settings without a mods folder are filled in, and mods go on", Err(() => Setup.Run(s, b.W, mods)) is null && File.ReadAllText(ini) is var t && t.Contains("debug = 0\r\nmods_dir = " + mods) && t.Contains("mods_on = 1"), File.ReadAllText(ini));
        File.Delete(Path.Combine(b.Home, "Loader", "dxgi.dll"));
        err = Err(() => Setup.Run(s, b.W, mods));
        T("no loader next to Windseal is explained", Friendly(err) && err.Contains("Unzip"), err);
        err = Err(() => Setup.Run(s, b.Dir, mods));
        T("no game is explained", Friendly(err) && err.Contains("wwm.exe"), err);

        // the window, the first time
        b = Bare("window");
        s = b.S;
        File.WriteAllText(Path.Combine(b.W, "dxgi.dll"), "someone else's");
        bool asked = false, came = false;
        string first = null, last = null;
        new Settings { Win64r = b.W }.Save();
        Gui(async f => {
            Bot.OnForm = async w => {
                if (w is AskWindow) {
                    var words = string.Join(" ", w.Controls.OfType<Label>().Select(l => l.Text));
                    Pic(w, asked ? "kept" : "other");
                    asked |= words.Contains("from something else");
                    w.DialogResult = DialogResult.OK;
                    return;
                }
                came = true;
                first = string.Join(" | ", Tree(w).OfType<Label>().Select(x => x.Text));
                Pic(w, "before");
                Bot.Files.Enqueue(new[] { Path.Combine(b.Dir, "picked") });
                Buttons(w).Where(x => x.Text == "Change…").Last().PerformClick();
                B(w, "Set up").PerformClick();
                await Wait(() => Buttons(w).Any(x => x.Text == "Done"));
                last = string.Join(" | ", Tree(w).OfType<Label>().Select(x => x.Text));
                Pic(w, "after");
                B(w, "Done").PerformClick();
            };
            f.Go("Play");
            await Task.Delay(300);
            Pic(f, "play before");
            T("the Play page offers it", Buttons(f).Any(x => x.Text == "Set up…"));
            await Press(f, "Set up…", 900);
            await Wait(() => last != null, 5000);
            await Task.Delay(300);
            T("the game is filled in", came && first.Contains(b.W), first);
            T("it asks about the other dxgi.dll", asked);
            T("it says it's done", last != null && last.Contains("Ready to go"), last);
            T("with the folder that was picked", Get<Settings>(f, "s").ModsDir == Path.Combine(b.Dir, "picked") && Setup.Ready(Get<Settings>(f, "s")));
            T("the button is gone then", !Buttons(f).Any(x => x.Text == "Set up…"));
            Pic(f, "play after");
        });
    }

    // commands the loader leaves out are named; the ones it knows aren't
    static void Run_cando() {
        var b = New("a");
        Mod(b, "New", "[TextureOverrideA]\nhash = 11112222\npost ResourceX = null\nclear = ResourceX\npost $a = 1\nps-t0 = ResourceX\n[ResourceX]\nfilename = x.dds\n[ShaderRegexY]\na = 1\n");
        Dds4(b.M(@"New\x.dds"), 4, 4);
        var r = Mods.Check(b.S, Find(b, "New"));
        T("three things the loader can't do", r.Count == 3 && r.All(x => x.Contains("can't do")), string.Join(" | ", r));
        T("nothing about a normal mod", !Mods.Check(b.S, Find(b, "Body")).Any(x => x.Contains("can't do")));
    }
}
