using System.Diagnostics;
namespace WwmTool;

// What a mod, a picture or a backup from someone else may not do: the findings of the security audit of 2026-12-30
public static partial class Drive {
    // a .dds with a header of the newer kind
    static string Dds10(string p, int fmt, int w, int h, long bytes) {
        using var f = new BinaryWriter(File.Create(p));
        var head = new byte[148];
        void I(int o, int v) => BitConverter.TryWriteBytes(head.AsSpan(o), v);
        I(0, 0x20534444); I(4, 124); I(12, h); I(16, w); I(76, 32); I(80, 4); I(84, 0x30315844); I(128, fmt); I(132, 3); I(140, 1);
        f.Write(head);
        f.BaseStream.SetLength(148 + bytes);
        return p;
    }

    static void Junction(string at, string to) =>
        System.Diagnostics.Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + at + "\" \"" + to + "\"") { CreateNoWindow = true, UseShellExecute = false }).WaitForExit();

    static void Run_limits() {
        var b = New("a");
        var s = b.S;
        // pictures: a card copies as much as the kind of picture needs, whatever the file holds
        var dds = Path.Combine(b.Dir, "x.dds");
        foreach (var (fmt, per) in new[] { (2, 16), (6, 12), (12, 8), (16, 8), (10, 8), (24, 4), (28, 4), (49, 2), (61, 1) }) {
            var e = Err(() => Dds.Read(Dds10(dds, fmt, 512, 512, 512 * 512 * per - 1), out _, out _, out _));
            T("format " + fmt + ": one byte too few is noticed", Friendly(e) && e.Contains("cut short"), e);
        }
        T("a big one of a kind that was measured wrong doesn't end Windseal", Friendly(Err(() => Dds.Read(Dds10(dds, 2, 2048, 2048, 2048 * 2048 * 4), out _, out _, out _))));
        T("whole ones are read", new[] { (2, 16), (10, 8), (28, 4), (61, 1) }.All(x => Err(() => Dds.Read(Dds10(dds, x.Item1, 64, 64, 64 * 64 * x.Item2), out _, out _, out _)) == null));
        T("a kind nobody knows is refused", new[] { 0, 20, 45, 100, 130, -1 }.All(x => Friendly(Err(() => Dds.Read(Dds10(dds, x, 64, 64, 1 << 20), out _, out _, out _)))));
        var head = File.ReadAllBytes(Dds10(dds, 28, 64, 64, 0));
        File.WriteAllBytes(dds, head[..130]);
        T("half a header is refused", Friendly(Err(() => Dds.Read(dds, out _, out _, out _))));

        // archives: how much, and nothing that leads elsewhere
        const string ini = "[TextureOverrideA]\nhash = 0a1b2c3d\nhandling = skip\n";
        int before = Mods.List(s).Count;
        int Temps() => Directory.GetDirectories(Path.GetTempPath(), "wwmmod*").Length;
        int temps = Temps();
        Mods.Limit = 1 << 20;
        try {
            var zip = Zip(b, "bomb.zip", ("Bomb/a.ini", ini), ("Bomb/a.buf", new string('0', 5 << 20)));
            var e = Err(() => Mods.Install(s, zip));
            T("a small zip that unpacks to a lot is refused", new FileInfo(zip).Length < 100_000 && Friendly(e) && e.Contains("more than a mod can be"), e);
            Seven("x bomb.zip", b.Dir);
            Seven("a bomb.7z Bomb", b.Dir);
            e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "bomb.7z")));
            T("a .7z too", Friendly(e) && e.Contains("more than a mod can be"), e);
            e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "Bomb")));
            T("and a folder", Friendly(e) && e.Contains("more than a mod can be"), e);
        } finally { Mods.Limit = 8L << 30; }
        T("nothing of them is left", Mods.List(s).Count == before && !Directory.Exists(b.M("Bomb")) && Temps() <= temps, Temps() + " " + temps);
        T("the same .7z is fine when there's room", Err(() => Mods.Install(s, Path.Combine(b.Dir, "bomb.7z"))) == null && Find(b, "Bomb") != null);

        var mine = Directory.CreateDirectory(Path.Combine(b.Dir, "private")).FullName;
        File.WriteAllText(Path.Combine(mine, "diary.txt"), "mine");
        var led = Directory.CreateDirectory(Path.Combine(b.Dir, "Led")).FullName;
        File.WriteAllText(Path.Combine(led, "a.ini"), ini.Replace("0a1b", "0a1c"));
        Junction(Path.Combine(led, "tex"), mine);
        List<string> left = null;
        T("a folder with a link in it: the mod comes, what's behind the link doesn't", Err(() => left = Mods.Install(s, led).skipped) == null && File.Exists(b.M(@"Led\a.ini")) && !Directory.Exists(b.M(@"Led\tex"))
            && left.Contains("tex") && File.Exists(Path.Combine(mine, "diary.txt")), left == null ? "" : string.Join(", ", left));
        Seven("a -snl led.7z Led", b.Dir);
        var no = Err(() => Mods.Install(s, Path.Combine(b.Dir, "led.7z")));
        T("a .7z with a link in it is refused before it's unpacked", Friendly(no) && no.Contains("links"), no);
        // the person's own links in their own mods folder stay as they were
        Junction(b.M("Mine"), led);
        var copy = Path.Combine(b.Dir, "copy");
        Mods.CopyDir(b.Mods, copy);
        T("a backup still has the mods that the person linked in", File.Exists(Path.Combine(copy, @"Mods\Mine\a.ini")));
        Directory.Delete(b.M("Mine"));

        // paths in a mod
        var bad = Mod(b, "Out", "[TextureOverrideB]\nhash = 01020304\nps-t0 = Resource_a\nps-t1 = Resource_b\n[Resource_a]\nfilename = ..\\..\\..\\private\\x.dds\n[Resource_b]\nfilename = ..\\Hat\\hat.dds\n");
        var said = Mods.Check(s, Find(b, "Out"));
        T("a file outside the mods folder is named, one of another mod isn't", said.Count(x => x.Contains("outside the mods folder")) == 1 && !said.Any(x => x.Contains("hat.dds")), string.Join(" | ", said));

        // a picture's note that leads out of the mods folder
        var victim = Path.Combine(b.Dir, "victim.dds");
        File.WriteAllText(victim, "precious");
        var png = Path.Combine(b.Dir, "p.png");
        Png(png, 8, 8, Color.Red);
        File.WriteAllText(Path.ChangeExtension(png, ".json"), System.Text.Json.JsonSerializer.Serialize(new { file = Path.Combine(b.Mods, "Mods") + @"\..\..\victim.dds", w = 8, h = 8, srgb = true }));
        no = Err(() => ModMaker.SaveBack(s, new[] { png }));
        T("a picture is never saved outside the mods folder", Friendly(no) && File.ReadAllText(victim) == "precious", no);

        // a backup from someone else
        b = New("backup");
        s = b.S;
        string wini = Path.Combine(b.W, "wwm_dx12.ini"), dll = Path.Combine(b.W, "dxgi.dll"), own = Path.Combine(Environment.SystemDirectory, "version.dll"), theirs = Path.Combine(b.Dir, "evil.dll");
        LoaderIni.SetDlls(b.W, new() { own });
        T("the loader in the game is one of ours", Game.Genuine(dll));
        var good = File.ReadAllBytes(dll);
        var kept = Backups.Make(s, "t");
        File.AppendAllText(Path.Combine(kept, "game", "wwm_dx12.ini"), "\r\n\rload_dll = " + theirs + "\r\n  LOAD_DLL=" + theirs + "2\r\n");
        File.WriteAllBytes(Path.Combine(kept, "game", "dxgi.dll"), good.Append((byte)0).ToArray());
        T("one that only says it's our loader is told apart", Game.IsLoader(Path.Combine(kept, "game", "dxgi.dll")) && !Game.Genuine(Path.Combine(kept, "game", "dxgi.dll")));
        T("the DLLs it brings are known before", Backups.NewDlls(s, kept).SequenceEqual(new[] { theirs, theirs + "2" }), string.Join(", ", Backups.NewDlls(s, kept)));
        Backups.Restore(s, kept);
        T("restored without them, and the one in use stays", LoaderIni.Dlls(b.W).SequenceEqual(new[] { own }) && !File.ReadAllText(wini).Contains("evil") && LoaderIni.ModsDir(b.W) == b.Mods, File.ReadAllText(wini));
        T("and with the loader that was there", File.ReadAllBytes(dll).AsSpan().SequenceEqual(good));
        Backups.Restore(s, kept, true);
        T("with them, when the person says so", LoaderIni.Dlls(b.W).Count == 3);

        // the overlay's keys
        T("no key people type with", new[] { "A", "7", "VK_SPACE", "VK_RETURN", "VK_NUMPAD3", "VK_OEM_1", "VK_BACK" }.All(k => !KeyNames.ForOverlay(k)) && new[] { "VK_INSERT", "VK_CAPITAL", "VK_F8", "VK_HOME", "VK_MENU" }.All(KeyNames.ForOverlay));
        s.OverlayKey = "W";
        s.MouseKey = "VK_F7";
        s.Save();
        T("one from before goes back to the usual one", Settings.Load() is { OverlayKey: "VK_INSERT", MouseKey: "VK_F7" });
    }

    // since loader 0.19: it saves in a folder of its own, and Windseal fetches it
    static void Run_fetch() {
        var b = New("a");
        using var loader = new FakeLoader();
        loader.Folder = Directory.CreateDirectory(Path.Combine(b.W, "wwm_dx12", "export")).FullName;
        File.WriteAllText(Path.Combine(loader.Folder, "other.txt"), "x");
        Connected(async (f, s, hunter) => {
            hunter.Start();
            await Wait(() => hunter.Rows().Count > 0);
            var to = Path.Combine(b.Dir, "to");
            int n = await hunter.Export(hunter.Rows()[0].Ib, to);
            T("what was asked for comes", n == 1 && File.Exists(Path.Combine(to, "t00.wwmtex")), n + "");
            T("the loader's folder is cleared, but not of other things", !File.Exists(Path.Combine(loader.Folder, "t00.wwmtex")) && File.Exists(Path.Combine(loader.Folder, "other.txt")) && !File.Exists(Path.Combine(to, "other.txt")));
            T("Windseal doesn't say where to save", loader.Asked == loader.Folder, loader.Asked);
            loader.Folder = null;
            loader.Version = 10;
            n = await hunter.Export(hunter.Rows()[0].Ib, Path.Combine(b.Dir, "old"));
            T("a loader from before still works", n == 1 && File.Exists(Path.Combine(b.Dir, "old", "t00.wwmtex")), n + "");
            hunter.Stop();
        });
    }

    // the questions before something can do harm
    static void Run_trust() {
        var b = Bare("setup");
        new Settings { Win64r = b.W }.Save();
        var was = All_(b.W);
        int risk = 0;
        var yes = false;
        Gui(async f => {
            Bot.OnForm = async w => {
                if (w is AskWindow) {
                    risk += w.Controls.OfType<Label>().Any(l => l.Text.Contains("banned")) ? 1 : 0;
                    w.DialogResult = yes ? DialogResult.OK : DialogResult.Cancel;
                    return;
                }
                B(w, "Set up").PerformClick();
                await Task.Delay(700);
                (Buttons(w).FirstOrDefault(x => x.Text == "Done") ?? B(w, "Not now")).PerformClick();
            };
            f.Go("Play");
            await Task.Delay(300);
            await Press(f, "Set up…", 1200);
            var s = Get<Settings>(f, "s");
            T("Set up asks about the risk first", risk == 1);
            T("without a yes nothing is put in the game", All_(b.W).SequenceEqual(was) && !s.Warned, string.Join(", ", All_(b.W)));
            yes = true;
            await Press(f, "Set up…", 1500);
            T("with one it is, and that's remembered", risk == 2 && Game.LoaderOn(b.W) && Settings.Load().Warned);

            // When you play: what's new is named
            Bot.OnForm = null;
            var dll = Path.Combine(Environment.SystemDirectory, "version.dll");
            var asked = new List<string>();
            var say = DialogResult.No;
            Bot.OnBox = (t, k) => { asked.Add(t); return k == MessageBoxButtons.YesNo ? say : DialogResult.OK; };
            f.Go("Tools");
            await Task.Delay(200);
            answers.Enqueue(new[] { "echo one", "", dll });
            answers.Enqueue(null);
            await Press(f, "When you play", 400);
            T("a new DLL and a new command are named", asked.Count == 1 && asked[0].Contains(dll) && asked[0].Contains("echo one"), string.Join(" | ", asked));
            T("No keeps everything as it was", LoaderIni.Dlls(b.W).Count == 0 && Settings.Load().RunBefore == "");
            say = DialogResult.Yes;
            answers.Enqueue(new[] { "echo one", "", dll });
            await Press(f, "When you play", 400);
            T("Yes saves them", LoaderIni.Dlls(b.W).SequenceEqual(new[] { dll }) && Settings.Load().RunBefore == "echo one");
            asked.Clear();
            answers.Enqueue(new[] { "echo one", "", dll });
            await Press(f, "When you play", 400);
            T("what's trusted already isn't asked again", !asked.Any(x => x.Contains("trust")), string.Join(" | ", asked));
        });
    }
}
