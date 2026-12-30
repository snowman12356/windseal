namespace WwmTool;

public static partial class Drive {
    static SortedSet<string> Files(string d) =>
        new(Directory.Exists(d) ? Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(d, f))
            : Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

    // a used copy: everything from the zip, things it made, and things that only happen to be there
    static Box Used(string n) {
        var b = New(n);
        var s = b.S;
        foreach (var f in Legal.Text("shipped.txt").Split('\n').Select(x => x.Trim()).Where(x => x != "")) {
            var p = Path.Combine(b.Home, f);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, "x");
        }
        void W(string p, string t = "x") {
            p = Path.Combine(b.Home, p);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, t);
        }
        W("my holiday.jpg");
        W(@"Source\my own project\main.cs");
        W(@"Source\notes.txt");
        W(@"Backups\Before new look\old.txt");
        W(@"Backgrounds\1.jpg");
        W(@"Logs\windseal.log");
        W(@"Logs\crash 2026-01-02 03.04.05.txt");
        W(@"Logs\loader 2026-01-02 03.04.05.log");
        W(@"Logs\my diary.txt");
        W(@"Previews\0a1b2c3d.png");
        W(@"Ini history\Hat\Hat.ini\1.ini");
        W("settings (damaged).json");
        File.WriteAllText(Path.Combine(b.W, "wwm_dx12_fix.log"), "x");
        Directory.CreateDirectory(Path.Combine(b.W, @"wwm_dx12\migoto"));
        File.WriteAllText(Path.Combine(b.W, @"wwm_dx12\migoto\d3d11.dll"), "x");
        File.WriteAllText(Path.Combine(b.W, "steam_api64.dll"), "game");
        File.WriteAllText(Path.Combine(b.Mods, "README.md"), "mine");
        Directory.CreateDirectory(Path.Combine(b.Mods, "ShaderFixes"));
        File.WriteAllText(Path.Combine(b.Mods, @"ShaderFixes\a.txt"), "x");
        File.WriteAllText(Path.Combine(b.Mods, "d3dx_user.ini"), "x");
        File.SetAttributes(b.M(@"Hat\hat.dds"), FileAttributes.ReadOnly);
        // pictures were set to a folder that also holds other things
        s.TexturesDir = Path.Combine(b.Dir, "all my pictures");
        Set(b, "0a1b2c98 Cape");
        Directory.CreateDirectory(Path.Combine(s.TexturesDir, "Family"));
        File.WriteAllText(Path.Combine(s.TexturesDir, @"Family\mum.jpg"), "x");
        File.WriteAllText(Path.Combine(s.TexturesDir, "loose.png"), "x");
        var it = Path.Combine(s.Library, "10000001");
        Directory.CreateDirectory(it);
        File.WriteAllText(it + "\\item.json", "{\"triangles\":1,\"pictures\":1,\"added\":\"2026-12-21T10:00:00\"}");
        Directory.CreateDirectory(Path.Combine(s.Library, ".pictures"));
        Backups.Make(s, "test");
        s.Save();
        return b;
    }

    static void Run_uninst() {
        var none = Array.Empty<string>();
        // keep everything of mine
        var b = Used("keep");
        var mods = Files(b.Mods);
        var left = Uninstall.Run(Uninstall.Make(b.S, false, false, none));
        var home = Files(b.Home);
        T("keeping mods: they're exactly as they were", Files(b.Mods).SetEquals(mods) && left.Count == 0);
        T("but the mod loader is out of the game", Files(b.W).SetEquals(new[] { "wwm.exe", "steam_api64.dll" }), string.Join(", ", Files(b.W)));
        T("the program's own files and settings are gone",
            !home.Any(f => f is "README.txt" or "LICENSE.txt" or "settings.json" or "settings (damaged).json" || f.StartsWith("Previews")
                || f.StartsWith("Licenses") || f.StartsWith("Add-on") || f.StartsWith("Loader") || f == @"Source\Core.cs" || f.StartsWith(@"Source\legal")),
            string.Join(", ", home));
        T("other people's things beside it stay",
            new[] { "my holiday.jpg", @"Source\my own project\main.cs", @"Source\notes.txt", @"Backups\Before new look\old.txt",
                @"Backgrounds\1.jpg", @"Logs\my diary.txt" }.All(home.Contains) && home.Count(x => x.StartsWith("Logs")) == 1);
        T("and what I made stays",
            home.Any(f => f.StartsWith(@"Library\10000001")) && home.Any(f => f.StartsWith("Ini history")) && Backups.List(b.S).Count == 1
                && Directory.Exists(Path.Combine(b.S.Textures, "0a1b2c98 Cape")));
        T("emptied folders are gone", !Directory.Exists(b.Home + "\\Licenses") && !Directory.Exists(b.Home + "\\Add-on")
            && !Directory.Exists(b.Home + "\\Loader"));
        // remove everything
        b = Used("all");
        left = Uninstall.Run(Uninstall.Make(b.S, true, true, none));
        var w = Files(b.W);
        T("removing mods: the game is back to normal and keeps its own files",
            w.SetEquals(new[] { "wwm.exe", "steam_api64.dll" }), string.Join(", ", w));
        T("the mods are gone, a file of mine in that folder isn't",
            Files(b.Mods).SetEquals(new[] { "README.md" }) && !Directory.Exists(b.Mods + "\\Mods"),
            string.Join(", ", Files(b.Mods)));
        var pics = Files(b.S.Textures);
        T("only the tool's own sets go from a shared pictures folder",
            pics.SetEquals(new[] { @"Family\mum.jpg", "loose.png" }),
            string.Join(", ", pics));
        home = Files(b.Home);
        T("only the stranger's things are left beside it",
            home.SetEquals(new[] { "my holiday.jpg", @"Source\my own project\main.cs", @"Source\notes.txt", @"Backups\Before new look\old.txt",
                @"Backgrounds\1.jpg", @"Logs\my diary.txt" }),
            string.Join(", ", home));
        T("nothing failed", left.Count == 0, string.Join(", ", left));
        b = Used("mods");
        Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("removing mods but keeping my work",
            !Directory.Exists(b.Mods + "\\Mods") && Backups.List(b.S).Count == 1 && Directory.Exists(Path.Combine(b.S.Library, "10000001")));
        // awkward situations
        b = Used("reshade");
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), Path.Combine(b.W, "dxgi.dll"), true);
        Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("a dxgi.dll that isn't the mod loader stays", File.Exists(Path.Combine(b.W, "dxgi.dll")));
        // the dxgi.dll that Set up moved out of the way
        b = Used("back");
        string dll = Path.Combine(b.W, "dxgi.dll"), was = Path.Combine(b.W, Setup.KeptName);
        File.WriteAllText(was, "ReShade");
        Trust.AddFile("kept", was);
        Uninstall.Run(Uninstall.Make(b.S, false, false, none));
        T("keeping mods puts it back", !File.Exists(was) && File.ReadAllText(dll) == "ReShade" && Directory.Exists(b.M("Hat")));
        b = Used("back");
        File.WriteAllText(was, "ReShade");
        Trust.AddFile("kept", was);
        left = Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("so does removing them", left.Count == 0 && !File.Exists(was) && File.ReadAllText(dll) == "ReShade");
        b = Used("back");
        File.Move(dll, dll + ".off");
        File.WriteAllText(was, "ReShade");
        Trust.AddFile("kept", was);
        Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("also when the loader was switched off", File.ReadAllText(dll) == "ReShade" && !File.Exists(dll + ".off"));
        foreach (var e in new[] { System.Text.Encoding.ASCII, System.Text.Encoding.Unicode }) {
            b = Used("back");
            File.WriteAllBytes(was, e.GetBytes("MZ. wwm_dx12.ini ."));
            var plan = Uninstall.Make(b.S, true, false, none);
            Uninstall.Run(plan);
            T("an older mod loader isn't switched on again (" + e.WebName + ")", plan.Back == "" && File.Exists(was) && !File.Exists(dll));
        }
        b = Used("back");
        File.WriteAllText(was, "older");
        Trust.AddFile("kept", was);
        File.SetCreationTimeUtc(was, DateTime.UtcNow.AddDays(-3));
        File.WriteAllText(was + " (2)", "newer");
        Trust.AddFile("kept", was + " (2)");
        Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("of two, the newest is put back and the other stays", File.ReadAllText(dll) == "newer" && File.ReadAllText(was) == "older");
        b = Used("back");
        File.WriteAllText(was, "ReShade");
        Trust.AddFile("kept", was);
        using (new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.Read))
            left = Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("while the loader can't be removed, nothing is written over it", left.Contains(dll) && Game.IsLoader(dll) && File.ReadAllText(was) == "ReShade");
        b = Used("back");
        File.WriteAllText(was, "from a mod pack");
        var other = Uninstall.Make(b.S, true, false, none);
        Uninstall.Run(other);
        T("one that Set up didn't put there stays, and is named", other.Back == "" && other.Other == was && File.Exists(was) && !File.Exists(dll));
        b = Used("wrong");
        File.Delete(Path.Combine(b.Mods, "d3dx.ini"));
        T("a mods folder that doesn't look like one is left alone", Uninstall.Make(b.S, true, false, none).Mods.Count == 0);
        b.S.ModsDir = b.S.Win64r = "";
        T("with nothing set up there's nothing of the game's to remove", Uninstall.Make(b.S, true, true, none) is { Mods.Count: 0, Loader.Count: 0 });
        b = Used("locked");
        using (new FileStream(b.M(@"Body\body.dds"), FileMode.Open, FileAccess.Read, FileShare.None))
            left = Uninstall.Run(Uninstall.Make(b.S, true, false, none));
        T("something held open is reported", left.Count == 1 && left[0].EndsWith("Mods"), string.Join(", ", left));
        // shortcuts
        var places = Path.Combine(b.Dir, "links");
        Directory.CreateDirectory(places + "\\Sub");
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var (n, t) in new[] {
                ("Windseal.lnk", Environment.ProcessPath), (@"Sub\Renamed by me.lnk", Environment.ProcessPath),
                ("Other.lnk", Path.Combine(b.W, "wwm.exe")) }) {
            var l = sh.CreateShortcut(Path.Combine(places, n));
            l.TargetPath = t;
            l.Save();
        }
        T("finds its own shortcuts, whatever they're called, and no others",
            Uninstall.Links(new[] { places, null, "Q:\\no" }, Environment.ProcessPath).Select(Path.GetFileName).Order()
                .SequenceEqual(new[] { "Renamed by me.lnk", "Windseal.lnk" }));
        // every file of the zip is on the list
        if (Mine("TEST_RELEASE") is { } zip) {
            var list = Legal.Text("shipped.txt").Split('\n').Select(x => x.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            T("every file in the zip is known", Files(zip).Where(f => f != "Windseal.exe").All(list.Contains));
        }
        // the program deletes itself: a real one, still running for a while, in a folder with every awkward letter
        foreach (var (n, extra) in new[] { ("Wind & seal (100%) ^ 帽子's", false), ("has something else", true) }) {
            var d = Path.Combine(b.Dir, n);
            Directory.CreateDirectory(d);
            var exe = Path.Combine(d, "Windseal.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
            if (extra)
                File.WriteAllText(Path.Combine(d, "mine.txt"), "x");
            var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 4 127.0.0.1") {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            using var c = System.Diagnostics.Process.Start(Uninstall.Last(exe, d));
            Thread.Sleep(700);
            bool still = File.Exists(exe);
            c.WaitForExit(15000);
            T("it deletes itself after it closes" + (extra ? ", and keeps a folder with other things in it" : " and takes its empty folder along"),
            still && !File.Exists(exe) && Directory.Exists(d) == extra && (!extra || File.Exists(Path.Combine(d, "mine.txt"))),
            (still ? "" : "went while running ") + (File.Exists(exe) ? "still there" : ""));
            run.WaitForExit();
        }
    }

    static void Run_uninstui() {
        var b = Used("ui");
        Gui(async f => {
            f.Go("Tools");
            await Task.Delay(250);
            Action<UninstallWindow> act = null;
            int shown = 0;
            Bot.OnForm = w => { if (w is UninstallWindow u) { shown++; act(u); } else w.Close(); };
            act = u => {
                var dots = Tree(u).OfType<AntdUI.Radio>().ToList();
                bool first = dots[0].Checked && !dots[1].Checked && !u.RemoveMods && !u.RemoveMine;
                Pic(u, "window");
                Call(dots[1], "OnClick", EventArgs.Empty);
                Application.DoEvents();
                T("keeping is the choice at first, and it's one or the other", first && u.RemoveMods && !dots[0].Checked,
        first + " " + u.RemoveMods + " " + dots[0].Checked);
                B(u, "Cancel").PerformClick();
            };
            await Press(f, "Uninstall");
            T("Cancel does nothing", shown == 1 && File.Exists(b.Home + "\\README.txt") && f.Visible);
            Bot.OnBox = (_, _) => DialogResult.No;
            act = u => { u.Choose(true, true); B(u, "Uninstall").PerformClick(); };
            await Press(f, "Uninstall", 400);
            T("removing mods names them and asks again; No stops it",
        LastBox.Contains("3 mods: ") && LastBox.Contains("Hat") && LastBox.Contains("mod loader") && File.Exists(b.Home + "\\README.txt")
            && Directory.Exists(b.M("Hat")),
        LastBox);
            Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            act = u => B(u, "Uninstall").PerformClick();
            Bot.Boxes.Clear();
            await Press(f, "Uninstall", 3000);
            T("the window closes by itself", false);
        });
        T("keeping mods asks nothing more, and says where they are", Bot.Boxes.Count == 1 && LastBox.Contains("Your mods: ") && LastBox.Contains("my holiday.jpg"),
            LastBox);
        T("then Windows is asked to delete the program", Bot.Started.LastOrDefault()?.Contains("cmd.exe") == true, Bot.Started.LastOrDefault());
        T("the settings don't come back when it closes", !File.Exists(b.Home + "\\settings.json") && !File.Exists(b.Home + "\\README.txt"));
        T("the mods are still there, the mod loader isn't", Directory.Exists(b.M("Hat")) && !File.Exists(Path.Combine(b.W, "dxgi.dll")));
    }
}
