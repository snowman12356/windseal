namespace WwmTool;

// What goes into the logs and the problem report, and above all what doesn't
public static partial class Drive {
    static void Run_logs() {
        var b = New("a");
        b.S.RunBefore = @"D:\Tools\log in as jane.bat";
        b.S.Save();
        Settings.Load();
        var user = Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var pc = Environment.MachineName;
        void M(string what, string text, string want) {
            var got = Private.Mask(text);
            T("masked: " + what, got == want, got + (got == want ? "" : "   wanted   " + want));
        }
        M("the mods", b.Mods + @"\Mods\Coat\a.dds", @"<mods>\Mods\Coat\a.dds");
        M("the game, in capitals", b.W.ToUpperInvariant() + @"\dxgi.dll is there", @"<game>\dxgi.dll is there");
        M("a picture of their own", @"Could not find file 'D:\Family\Jane\our wedding.jpg'.", @"Could not find file '<elsewhere>\*.jpg'.");
        M("a DLL keeps its name", @"couldn't load E:\Jane Doe\ReShade64.dll (Windows error 126)", @"couldn't load <elsewhere>\ReShade64.dll (Windows error 126)");
        M("two in one line", @"moved C:\a b\x.ini to F:\Jane\y.ini, done", @"moved <elsewhere>\x.ini to <elsewhere>\y.ini, done");
        M("with slashes", "opened C:/Users/jane/Desktop/z.exe", @"opened <elsewhere>\z.exe");
        M("a network folder", @"in \\JANES-NAS\home\jane\m.ini", @"in <elsewhere>\m.ini");
        M("a long path", @"\\?\C:\Users\jane\q.dll", @"<elsewhere>\q.dll");
        M("dots in a name", @"in D:\Jane\my.trip.to.rome.jpg.", @"in <elsewhere>\*.jpg.");
        M("a line of source", @"at X() in D:\Jane\app\Log.cs:line 5", @"at X() in <elsewhere>\Log.cs:line 5");
        M("a folder", @"The path 'C:\Users\jane\Documents' is denied", @"The path '<elsewhere>\*' is denied");
        M("an address", "from jane.doe+x@mail.example.com now", "from <email> now");
        M("a Steam account", "user 76561198012345678 played", "user <account> played");
        M("what's no path stays", "ratio 3:4, 10:30:12, ps-t0 = ResourceX, a/b http://x", "ratio 3:4, 10:30:12, ps-t0 = ResourceX, a/b http://x");
        if (user.Length > 2 && !user.Equals("user", StringComparison.OrdinalIgnoreCase))
            T("masked: this PC's user", !Private.Mask("hello " + user + ", or " + user.ToUpperInvariant()).Contains(user, StringComparison.OrdinalIgnoreCase));
        T("masked: this PC's name", !Private.Mask("on " + pc + ".").Contains(pc, StringComparison.OrdinalIgnoreCase));
        T("twice changes nothing more", Private.Mask(Private.Mask(@"at C:\x y\k.dll and " + b.W)) == Private.Mask(@"at C:\x y\k.dll and " + b.W));
        var slow = System.Diagnostics.Stopwatch.StartNew();
        Private.Mask(string.Concat(Enumerable.Repeat(@"C:\aaaa bbbb\cccc dddd\eeee ", 8000)));
        T("a lot of text is quick", slow.ElapsedMilliseconds < 3000, slow.ElapsedMilliseconds + " ms");

        // a start that didn't end
        if (Directory.Exists(LogFolder.At))
            Directory.Delete(LogFolder.At, true);
        Log.Start();
        Log.Stop();
        Log.Start();
        T("a normal end is no news", !File.ReadAllText(Log.At).Contains("didn't close normally"));
        Log.Start();
        T("a start without an end is", File.ReadAllText(Log.At).Contains("! Windseal didn't close normally"));

        // from before 1.11.1, beside the program
        File.Move(Log.At, Path.Combine(b.Home, "windseal.log"));
        Log.Start();
        T("an older log moves into the folder", !File.Exists(Path.Combine(b.Home, "windseal.log")) && File.ReadAllLines(Log.At).Count(x => x.Contains("====")) == 4);
        KeptLogs(b);

        // what someone sends: an older loader's log with folders in it, then one that ended in a crash
        var log = Game.LoaderLog(b.W);
        File.WriteAllText(log.Replace(".log", ".1.log"), "[10:00:00.000] session: DirectX 12\r\n[10:00:00.000] Windseal loader 0.12, mods in " + b.Mods + "\r\n[10:00:01.000] loaded C:\\Users\\jane\\ReShade64.dll\r\n");
        File.WriteAllText(log, "[11:00:00.000] session: DirectX 12\r\n[11:00:00.000] Windseal loader 0.13, build 12345678\r\n"
            + string.Concat(Enumerable.Repeat("[11:00:01.000] ! [ResourceX] not loaded: it's empty\r\n", 3))
            + "[11:20:00.000] ! the loader made a mistake (c0000005 at 00007ff000001234): mods are off until the game restarts\r\n[11:20:00.000] ! where: dxgi.dll+0x1234, thread 1, reading from address 0\r\n");
        var t = Report.Make(Settings.Load());
        File.WriteAllText(Path.Combine(b.Dir, "report.txt"), t);
        var top = t[t.IndexOf("WHAT STANDS OUT")..t.IndexOf("======== VERSIONS")];
        T("the report starts with what stands out", top.Contains("! where: dxgi.dll+0x1234") && top.Contains("The last game: Something went wrong"), top);
        T("the same trouble is there once", top.Contains("[ResourceX] not loaded: it's empty  (3 times)"));
        T("both starts are in it", t.Contains("MOD LOADER 0.13, THE LAST START") && t.Contains("MOD LOADER 0.12, 1 BEFORE THAT"));
        T("versions and mods", t.Contains("Windseal " + About.Version) && t.Contains("Game 27614371") && t.Contains("on   HideUI"));
        T("the command is only a yes", t.Contains("command before the game: yes") && !t.Contains("log in as"));
        foreach (var (what, secret) in new[] { ("user", user), ("PC", pc), ("folder", b.Dir), ("other user", "jane") })
            T("no " + what + " in the report", what == "user" && user.Equals("user", StringComparison.OrdinalIgnoreCase) || !t.Contains(secret, StringComparison.OrdinalIgnoreCase));
        T("no whole path at all", !System.Text.RegularExpressions.Regex.IsMatch(t, @"(?<![A-Za-z0-9])[A-Za-z]:\\"));
        T("no part of it failed", !t.Contains("this part failed"));
        T("a missing DLL is still recognised by its name", (bool)Call(null!, typeof(Game), "FailedToLoad", b.W, @"C:\Users\x\ReShade64.dll") == false);
        File.AppendAllText(log, "[11:20:01.000] ! couldn't load <elsewhere>\\ReShade64.dll (Windows error 126)\r\n");
        T("and when it failed too", (bool)Call(null!, typeof(Game), "FailedToLoad", b.W, @"C:\Users\x\ReShade64.dll"));
        // how it ended: only what shows a crash is one
        var ends = Path.Combine(b.Dir, "ends.log");
        string End(string text, params string[] windows) {
            File.WriteAllText(ends, "[11:00:00.000] session: DirectX 12\r\n" + text + "\r\n");
            return Report.HowItEnded(ends, windows.ToList());
        }
        const string pic = "[11:20:00.000] no new picture for 10 s. The loader isn't in the way there: the game is minimised, loading or hanging", on = "[11:20:20.000] pictures go on, after 20 s";
        T("the log just stops, as the real game's did on 2026-12-29", End("[23:54:30.699] key [KeyHideUIAlt] pressed").StartsWith("No sign of a crash"));
        T("it closed normally", End("[11:20:00.000] the game closed normally") == "It closed normally.");
        T("Windows saw a crash", End("[11:20:00.000] running", "2026-12-26 16:15:56  wwm.exe 1.0 crashed in wwm.exe 1.0, code c0000005") is var saw && saw.StartsWith("It crashed") && saw.Contains("c0000005"), saw);
        T("Windows saw one while it closed", End("[11:20:00.000] the game closed normally", "2026-12-26 16:15:56  wwm.exe stopped answering and was closed").StartsWith("It crashed or hung"));
        T("a crash of Windseal isn't the game's", End("[11:20:00.000] running", "2026-12-26 16:15:56  Windseal.exe crashed").StartsWith("No sign"));
        T("Windows' list couldn't be read: that isn't called no crash", End("[11:20:00.000] running", "(Windows' list of crashes couldn't be read)").StartsWith("Whether it crashed isn't known"));
        T("a lost graphics card", End("[11:20:00.000] ! the graphics card was lost: 887a0005, device removed\r\n[11:20:01.000] running").StartsWith("Something went wrong"));
        T("it hung when it ended", End(pic).StartsWith("It showed no new pictures"));
        T("it hung, but went on", End(pic + "\r\n" + on).StartsWith("No sign"));
        File.Delete(ends);
        T("no log at all", Report.HowItEnded(ends, new()) == "There's no loader log.");
        T("crashes long ago aren't looked up", Crashes.Of(ends).Count == 0);
        // a very big log
        File.WriteAllText(log, "[11:00:00.000] first line\r\n" + string.Concat(Enumerable.Repeat("[11:00:01.000] running\r\n", 300_000)) + "[12:00:00.000] last line\r\n");
        var big = Report.Read(log);
        T("a huge log is cut in the middle", big.Length < 300_000 && big.Contains("first line") && big.TrimEnd().EndsWith("last line"), big.Length + "");
        using (File.Open(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            T("a log that's locked is no problem", Report.Make(b.S).Contains("can't be read"));

        Gui(async f => {
            f.Go("Tools");
            await Task.Delay(200);
            LogWindow w = null;
            Bot.OnForm = x => w = x as LogWindow;
            var to = Path.Combine(b.Dir, "to send");
            Directory.CreateDirectory(to);
            var done = false;
            f.BeginInvoke(async () => { await Press(f, "Logs and report"); done = true; });
            await Wait(() => w != null && w.Words.StartsWith("WINDSEAL PROBLEM REPORT"), 15000);
            T("the window shows the report", w != null && w.Words.Contains("WHAT STANDS OUT"), w?.Words);
            Pic(f, "tools");
            Pic(w, "report");
            var had = w.Pick.Items.Cast<string>().ToList();
            T("and each log", had.Count(x => x.StartsWith("Mod loader")) >= 2 && had.Last() == "Windseal", string.Join(" | ", had));
            w.Keep.SelectedItem = 5;
            T("how many are kept is saved", Settings.Load().KeepLogs == 5);
            B(w, "Open the Logs folder").PerformClick();
            T("the folder opens", Bot.Started.Last().StartsWith(LogFolder.At), Bot.Started.LastOrDefault());
            w.Pick.SelectedIndex = had.FindIndex(x => x.StartsWith("Mod loader, earlier"));
            await Wait(() => w.Words.Contains("loader 0.12"), 3000);
            T("an earlier one", w.Words.Contains("loader 0.12") && !w.Words.Contains("jane"), w.Words);
            Bot.Files.Enqueue(null);
            B(w, "Save to a folder").PerformClick();
            await Task.Delay(200);
            T("saving can be cancelled", Directory.GetFiles(to).Length == 0);
            Bot.Files.Enqueue(new[] { to });
            B(w, "Save to a folder").PerformClick();
            await Wait(() => Bot.Started.Any(x => x.StartsWith(to)), 15000);
            var file = Directory.GetFiles(to).SingleOrDefault();
            T("one file in the folder of their choice", file != null && File.ReadAllText(file).StartsWith("WINDSEAL PROBLEM REPORT"), string.Join(", ", Directory.GetFiles(to)));
            T("and that folder opens", Bot.Started.Last().StartsWith(to), Bot.Started.LastOrDefault());
            Bot.Files.Enqueue(new[] { Path.Combine(b.Dir, "gone") });
            B(w, "Save to a folder").PerformClick();
            await Wait(() => Bot.Boxes.Last().Contains("isn't there"), 15000);
            T("a folder that's gone is explained", Bot.Boxes.Last().Contains("isn't there any more"), LastBox);
            w.Close();
            await Wait(() => done, 3000);

            // what the person did is in the log, in order
            await Press(f, "Check all mods", 300);
            var own = File.ReadAllText(Log.At);
            T("the log says what was done", own.Contains("> page Tools") && own.Contains("> Tools: Check all mods") && own.Contains("told: ") | own.Contains("said: "), Log.Tail(Log.At, 900));

            // a window that hangs, noticed from outside it
            Thread.Sleep(7000);
            await Task.Delay(2200);
            own = File.ReadAllText(Log.At);
            T("a window that hangs is noticed", own.Contains("! the window hasn't answered for 5 s. Last thing done: "), Log.Tail(Log.At, 600));
            T("and that it goes on", own.Contains("the window goes on, after"), Log.Tail(Log.At, 600));

            // a game that comes and goes
            Watcher.Game_(Get<Settings>(f, "s"), true, null);
            Watcher.Game_(Get<Settings>(f, "s"), false, null);
            await Wait(() => File.ReadAllText(Log.At).Contains("the game ended"), 15000);
            T("how a game ended is written down, and a log that just stops is no crash", File.ReadAllText(Log.At).Contains("minutes. No sign of a crash."), Log.Tail(Log.At, 600));
        });
    }

    static void KeptLogs(Box b) {
        var s = Settings.Load();
        string log = Game.LoaderLog(b.W), d = LogFolder.At;
        int Games() => Directory.GetFiles(d, "loader *.log").Length;
        int Crashed() => Directory.GetFiles(d, "crash *.txt").Length;
        void Play(int day, string text) {
            File.WriteAllText(log, "[10:00:00.000] session: DirectX 12\r\n[10:00:00.000] mods in " + b.Mods + "\r\n" + text + "\r\n");
            File.SetLastWriteTime(log, new DateTime(2026, 1, 1, 12, 0, 0).AddDays(day));
        }
        File.WriteAllText(Path.Combine(d, "loader notes.log"), "mine");
        File.WriteAllText(Path.Combine(d, "crash course.txt"), "mine");
        s.KeepLogs = 3;
        Play(1, "[10:01:00.000] the game closed normally");
        LogFolder.GameOver(s, new());
        LogFolder.GameOver(s, new());
        T("a game's log is kept, once", Games() == 2 && Crashed() == 1, Games() + " " + Crashed());
        T("without folders in it", LogFolder.Games.Count == 1 && File.ReadAllText(LogFolder.Games[0]).Contains("mods in <mods>"));
        Play(2, "[10:01:00.000] running");
        LogFolder.GameOver(s, new());
        T("no last line alone is no crash", Crashed() == 1);
        Play(3, "[10:01:00.000] ! the loader made a mistake (c0000005 at 0): mods are off until the game restarts");
        LogFolder.GameOver(s, new());
        T("a fault in the loader is", LogFolder.Crashed.Count == 1 && File.ReadAllText(LogFolder.Crashed[0]).StartsWith("WINDSEAL PROBLEM REPORT"));
        Thread.Sleep(1100);
        LogFolder.GameOver(s, new() { "2026-01-04 12:00:00  wwm.exe 1.0 crashed in wwm.exe" });
        T("and what Windows saw, also without the loader", LogFolder.Crashed.Count == 2);
        Play(4, "[10:01:00.000] ! the graphics card was lost: 887a0005, device removed");
        Thread.Sleep(1100);
        LogFolder.Opened(s);
        T("a crash while Windseal was closed too", LogFolder.Crashed.Count == 3 && LogFolder.Games.Count == 3);
        LogFolder.Opened(s);
        T("but only once", LogFolder.Crashed.Count == 3);
        for (int i = 5; i < 9; i++) {
            Play(i, "[10:01:00.000] the game closed normally");
            LogFolder.GameOver(s, new());
        }
        T("the oldest are cleared out", LogFolder.Games.Count == 3 && Path.GetFileName(LogFolder.Games[0]).StartsWith("loader 2026-01-09") && Path.GetFileName(LogFolder.Games[2]).StartsWith("loader 2026-01-07"),
            string.Join(", ", LogFolder.Games.Select(Path.GetFileName)));
        for (int i = 1; i < 5; i++)
            File.WriteAllText(Path.Combine(d, "crash 2020-01-0" + i + " 00.00.00.txt"), "x");
        LogFolder.Trim(s);
        T("crashes too", LogFolder.Crashed.Count == 3 && !LogFolder.Crashed.Any(x => x.Contains("2020")));
        s.KeepLogs = 1;
        LogFolder.Trim(s);
        T("fewer: cleared out at once", LogFolder.Games.Count == 1 && LogFolder.Crashed.Count == 1);
        T("my own files with such names stay", File.Exists(Path.Combine(d, "loader notes.log")) && File.Exists(Path.Combine(d, "crash course.txt")));
        // somewhere else, and back
        var to = Path.Combine(b.Dir, "elsewhere");
        Directory.CreateDirectory(to);
        File.WriteAllText(Path.Combine(to, "x.txt"), "mine");
        LogFolder.Use(s, to);
        s.Save();
        T("another folder: ours move along, mine don't", LogFolder.At == to && Directory.GetFiles(to).Length == 4 && Directory.GetFiles(d).Length == 2 && File.ReadAllText(Log.At).Contains("another folder"),
            string.Join(", ", Directory.GetFiles(to).Concat(Directory.GetFiles(d)).Select(Path.GetFileName)));
        LogFolder.FallBack();
        LogFolder.Find();
        T("known before the settings are read", LogFolder.At == to);
        T("a folder that can't be made is refused", Err(() => LogFolder.Use(s, Path.Combine(to, "x.txt", "no"))) != null && LogFolder.At == to);
        s.LogsDir = @"Q:\not there\logs";
        LogFolder.Set(s);
        Log.Write("still here");
        T("a drive that's gone: the usual folder does", LogFolder.At == d && File.ReadAllText(Path.Combine(d, "windseal.log")).Contains("still here"));
        File.Delete(Path.Combine(d, "windseal.log"));
        s.LogsDir = to;
        LogFolder.Set(s);
        LogFolder.Use(s, "");
        s.KeepLogs = LogFolder.Usual;
        s.Save();
        T("Reset brings them back", LogFolder.At == d && Directory.GetFiles(to).Length == 1);
        foreach (var f in LogFolder.Games.Concat(LogFolder.Crashed))
            File.Delete(f);
        File.Delete(log);
    }

    static object Call(object none, Type t, string n, params object[] a) => t.GetMethod(n, All).Invoke(none, a);
}
