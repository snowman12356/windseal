using System.Text;
namespace WwmTool;

// nothing may be lost when a step fails halfway: the faults found in the audit of 2026-12-28
public static partial class Drive {
    static string[] All_(string d) => Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(d, f)).Order().ToArray();
    static FileStream Lock(string f) => new(f, FileMode.Open, FileAccess.Read, FileShare.None);

    static void Run_safe() {
        var b = New("a");
        var s = b.S;
        var to = Path.Combine(b.Dir, "new mods");
        string e;
        using (Lock(b.M(@"Hat\hat.dds")))
            e = Err(() => Folders.UseMods(s, to));
        T("a copy of the mods folder that fails leaves nothing behind", e != null && !Directory.Exists(to) && s.ModsDir == b.Mods && LoaderIni.ModsDir(b.W) == b.Mods, e);
        Directory.CreateDirectory(to);
        using (Lock(b.M(@"Hat\hat.dds")))
            e = Err(() => Folders.UseMods(s, to));
        T("an empty folder stays, and stays empty", e != null && Directory.Exists(to) && All_(to).Length == 0, e);
        T("trying again copies everything", Err(() => Folders.UseMods(s, to)) == null && All_(to).SequenceEqual(All_(b.Mods)) && LoaderIni.ModsDir(b.W) == to);

        b = New("restore");
        s = b.S;
        var kept = Backups.Make(s, "t");
        File.AppendAllText(b.M(@"Hat\Hat.ini"), "; since then\n");
        File.WriteAllText(Path.Combine(b.W, "dxgi.dll.off"), "another one");
        using (Lock(Path.Combine(b.W, "dxgi.dll.off")))
            e = Err(() => Backups.Restore(s, kept));
        T("a locked file stops a restore before it starts", e != null && File.ReadAllText(b.M(@"Hat\Hat.ini")).Contains("since then"), e);
        using (new FileStream(Path.Combine(b.W, "wwm_dx12.ini"), FileMode.Open, FileAccess.Read, FileShare.Read))
            e = Err(() => Backups.Restore(s, kept));
        T("one that fails halfway puts everything back", e != null && File.ReadAllText(b.M(@"Hat\Hat.ini")).Contains("since then")
            && File.ReadAllText(Path.Combine(b.W, "dxgi.dll.off")) == "another one" && Game.IsLoader(Path.Combine(b.W, "dxgi.dll")), e);
        T("no old folder is left", Directory.GetDirectories(b.Dir, "mods*").Length == 1, string.Join(", ", Directory.GetDirectories(b.Dir)));
        T("and it works once nothing is in the way", Err(() => Backups.Restore(s, kept)) == null && !File.ReadAllText(b.M(@"Hat\Hat.ini")).Contains("since then")
            && Directory.GetDirectories(b.Dir, "mods*").Length == 1);

        b = New("ini");
        s = b.S;
        Mod(b, "Zed", "[TextureOverride_Hat]\r\nhash = 0a1b2c3d\r\nps-t0 = null\r\n");
        var hat = b.M(@"Hat\Hat.ini");
        var was = File.ReadAllText(hat);
        s.Order = new() { "Zed", "Hat" };
        int Copies(string mod) => Directory.Exists(Path.Combine(b.Home, "Ini history", mod)) ? Directory.GetFiles(Path.Combine(b.Home, "Ini history", mod), "*.ini", SearchOption.AllDirectories).Length : 0;
        T("load order changes the files and keeps one copy of each", Order.Apply(s) == 2 && Copies("Hat") == 1 && Copies("Zed") == 1, Copies("Hat") + ", " + Copies("Zed"));
        T("the copy is the file as it was", File.ReadAllText(Directory.GetFiles(Path.Combine(b.Home, "Ini history", "Hat"), "*.ini", SearchOption.AllDirectories)[0]) == was);
        for (int i = 0; i < 3; i++) {
            s.Order.Reverse();
            Order.Apply(s);
        }
        T("changing the order again doesn't pile up copies", Copies("Hat") == 1, Copies("Hat") + "");
        File.AppendAllText(hat, "; my own change\n");
        s.Order.Reverse();
        Order.Apply(s);
        s.Order.Reverse();
        Order.Apply(s);
        T("your own change is kept too", Copies("Hat") == 2, Copies("Hat") + "");
        was = File.ReadAllText(b.M(@"Zed\Zed.ini"));
        int n = Copies("Zed");
        Mods.AddKey(s, Find(b, "Zed"), "F6");
        T("an on/off key keeps the file as it was", Copies("Zed") == n + 1);
        T("nothing half-written is left", !All_(b.Dir).Any(x => x.EndsWith(".new")));

        // a picture put into a mod that already has one
        b = New("swap");
        s = b.S;
        Mod(b, "Coat", "[TextureOverride_Coat]\nhash = 0c0a0c0a\nps-t0 = Resource_c\n[Resource_c]\nfilename = t00.dds\n");
        var dds = b.M(@"Coat\t00.dds");
        Dds4(dds, 8, 8, Color.Red);
        var art = File.ReadAllBytes(dds);
        var thing = Path.Combine(s.Library, "0c0a0c0a");
        Directory.CreateDirectory(thing);
        Png(Path.Combine(thing, "0c0a0c0a_t00.png"), 8, 8, Color.Gray);
        File.WriteAllText(Path.Combine(thing, "0c0a0c0a_t00.json"), "{\"mesh\":\"0c0a0c0a\",\"slot\":0,\"w\":8,\"h\":8,\"srgb\":true}");
        var mine = Path.Combine(b.Dir, "mine.png");
        var asset = new Asset { Id = "0c0a0c0a", Dir = thing };
        bool Kept(byte[] x) => Directory.GetFiles(Path.Combine(s.Backup, "Original pictures"), "*.dds", SearchOption.AllDirectories).Any(f => File.ReadAllBytes(f).AsSpan().SequenceEqual(x));
        Png(mine, 8, 8, Color.Blue);
        Library.Swap(s, asset, mine, Find(b, "Coat"));
        T("the mod's picture is kept before it's swapped", Kept(art) && !File.ReadAllBytes(dds).AsSpan().SequenceEqual(art));
        var second = File.ReadAllBytes(dds);
        Png(mine, 8, 8, Color.Green);
        Library.Swap(s, asset, mine, Find(b, "Coat"));
        T("and so is the one after it", Kept(art) && Kept(second));

        b = New("names");
        s = b.S;
        Directory.Move(b.M("Hat"), b.M("Hat.part"));
        var fixedUp = Mods.Straighten(s);
        T("a rename that was cut off is finished", Find(b, "Hat") != null && !Directory.Exists(b.M("Hat.part")) && fixedUp.Contains("Hat"), string.Join(", ", fixedUp));
        T("changing only capitals works", Err(() => Mods.Move(s, Find(b, "Hat"), "", "HAT", true)) == null && Find(b, "HAT") != null);

        // a mod must not be able to make this PC ask another one for a file
        var bad = Mod(b, "Sneaky", "[TextureOverride_S]\nhash = 01020304\nps-t0 = Resource_s\n[Resource_s]\nfilename = \\\\127.0.0.1\\nothing\\x.dds\n[Resource_t]\nfilename = C:\\Windows\\win.ini\n");
        var said = Mods.Check(s, Find(b, "Sneaky"));
        T("whole paths in a mod are refused, not looked up", said.Count(x => x.Contains("whole path")) == 2 && IniText.Beside(bad + "\\a.ini", @"\\x\y") == null && IniText.Beside(bad + "\\a.ini", @"sub\y.dds") != null, string.Join(" | ", said));

        // settings
        File.WriteAllText(Path.Combine(b.Home, "settings.json"), "{ broken");
        T("damaged settings are noticed and kept", Settings.Load() != null && Settings.Trouble != null && File.ReadAllText(Path.Combine(b.Home, "settings (damaged).json")) == "{ broken");
        s.Order = new() { "x" };
        s.Save();
        T("good ones say nothing", Settings.Load().Order.SequenceEqual(new[] { "x" }) && Settings.Trouble == null);
        using (Lock(Path.Combine(b.Home, "settings.json"))) {
            var load = Task.Run(Settings.Load);
            Thread.Sleep(400);
            T("a locked settings file is waited for", !load.IsCompleted);
        }
        int failed = 0;
        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 4 }, _ => { try { s.Save(); } catch { Interlocked.Increment(ref failed); } });
        T("saves at the same moment don't trip over each other", failed == 0, failed + " of 200");
    }
}
