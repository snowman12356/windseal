using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// One text file with all that's needed to find out what went wrong on someone else's PC: what stands out, versions, mods, crashes, and the
// logs. The person makes it, reads it and sends it; Windseal sends nothing
public static class Report {
    const int First = 60_000, Rest = 160_000;   // of each log: how it started, and how it ended

    public static string FileName => "Windseal report " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".txt";

    // the newest first
    public static List<string> LoaderLogs(string w) => w == "" ? new() : Enumerable.Range(0, 6)
        .Select(i => i == 0 ? Game.LoaderLog(w) : Path.Combine(w, "windseal_loader." + i + ".log")).Where(File.Exists).ToList();

    public static string Read(string f) {
        try {
            using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(s, Encoding.UTF8);
            string t;
            if (s.Length <= First + Rest)
                t = r.ReadToEnd();
            else {
                var b = new char[First];
                int n = r.ReadBlock(b, 0, First);
                t = new string(b, 0, n) + "\r\n\r\n… left out: the middle of this log …\r\n\r\n" + Log.Tail(f, Rest);
            }
            return Private.Mask(t);   // also what loaders before 0.13 wrote, which still had folders in it
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "(can't be read: " + Private.Mask(e.Message) + ")"; }
    }

    // windows: what Windows wrote down about that game. The real game's log often just stops: it seems to end itself in a way no DLL gets to
    // see. So a missing last line is no crash, only what something else shows is
    public static string HowItEnded(string log, List<string> windows) {
        if (windows.FirstOrDefault(x => x.Contains("wwm.exe")) is { } x)
            return "It crashed or hung. Windows says: " + x;
        var t = File.Exists(log) ? Read(log).TrimEnd() : "";
        if (t == "")
            return "There's no loader log.";
        if (t.EndsWith("the game closed normally"))
            return "It closed normally.";
        if (LogFolder.Broke(t))
            return "Something went wrong before it ended: see the lines with ! in the loader's log.";
        if (t.LastIndexOf("no new picture for 10 s") > t.LastIndexOf("pictures go on"))
            return "It showed no new pictures when it ended: it was minimised, loading or hanging.";
        if (Crashes.Unsure(windows))
            return "Whether it crashed isn't known: Windows' list of crashes couldn't be read. The loader's log shows nothing wrong.";
        return "No sign of a crash. It closed, or was ended from outside.";
    }

    static string Version(string log) => Regex.Match(Head(log), @"Windseal loader (\d+\.\d+)").Groups[1].Value;

    static string Head(string f) {
        try {
            using var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var b = new char[2000];
            return new string(b, 0, r.ReadBlock(b, 0, b.Length));
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    // lines about something wrong, each once, without their time
    static List<string> Wrong(string text, int most) => text.Split('\n').Select(x => x.Trim()).Select(x => Regex.Match(x, @"^(?:\[[\d:.]+\]|\d{4}-\d\d-\d\d [\d:.]+)\s+(! .*)$"))
        .Where(m => m.Success).GroupBy(m => m.Groups[1].Value).Select(g => g.Key + (g.Count() > 1 ? "  (" + g.Count() + " times)" : "")).Take(most).ToList();

    // takes a few seconds: not on the window's thread
    public static string Make(Settings s) {
        var b = new StringBuilder();
        void Part(string name, IEnumerable<string> lines) {
            b.Append("\r\n======== " + name + "\r\n");
            int n = 0;
            foreach (var x in lines) {
                b.Append(x.TrimEnd() + "\r\n");
                n++;
            }
            if (n == 0)
                b.Append("(nothing)\r\n");
        }
        // one broken part may not cost the whole report
        IEnumerable<string> Try(Func<IEnumerable<string>> f) {
            try {
                return f().ToList();
            } catch (Exception e) {
                Log.Error("A part of the report failed", e);
                return new[] { "(this part failed: " + e.GetType().Name + ": " + e.Message + ")" };
            }
        }
        var w = s.Win64r;
        var logs = LoaderLogs(w);
        bool runs = Game.Running;
        var crashes = Try(() => Crashes.Since(DateTime.Now.AddDays(-14))).ToList();
        var texts = logs.Select(Read).ToList();
        var own = Read(Log.At);

        b.Append("WINDSEAL PROBLEM REPORT, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\r\n\r\n"
            + "In here: versions, the names of your mods, what went wrong, and the logs of Windseal and its mod loader.\r\n"
            + "Left out: your name, your PC's name, account names and where your folders are. <user>, <mods> and the like stand in for them.\r\n"
            + "Nothing is sent by itself. Look it over, then send it to whoever helps you.\r\n");

        Part("WHAT STANDS OUT", Try(() => {
            var l = new List<string>();
            foreach (var (_, t) in Game.Health(s).Where(x => !x.ok))
                l.Add("- " + t);
            foreach (var x in crashes.Take(5))
                l.Add("- Windows: " + x);
            if (logs.Count > 0 && !runs)
                l.Add("- The last game: " + HowItEnded(logs[0], Crashes.Of(logs[0])));
            if (logs.Count > 0 && Game.RunningDirectX(w) == 11)
                l.Add("- The last game ran in DirectX 11, where mods don't work");
            l.AddRange(Wrong(texts.FirstOrDefault() ?? "", 40).Select(x => "- Loader, last start: " + x));
            l.AddRange(Wrong(own, 25).Select(x => "- Windseal: " + x.Split(" at WwmTool")[0]));
            return l;
        }));
        Part("VERSIONS", Try(() => new[] {
            "Windseal " + About.Version + ", .NET " + Environment.Version + ", Windows " + Environment.OSVersion.Version,
            "Loader in the game: " + (Game.LoaderVersion(w) is { Length: > 0 } v ? v + (Game.LoaderOn(w) ? ", on" : ", off") : Game.LoaderOn(w) ? "another program's dxgi.dll" : "none")
                + "; Windseal brought " + (Setup.BundledVersion is { Length: > 0 } own2 ? own2 : "none"),
            "Game " + (Game.Build(w) is { Length: > 0 } g ? g : "unknown") + " from " + (Versions.Shop(w) is { Length: > 0 } p ? p : "another shop") + ", last worked with " + (s.LastBuild == "" ? "unknown" : s.LastBuild)
                + (runs ? "; it's running now" : ""),
            "Steam's DirectX choice: " + (Game.SavedDirectX() switch { 0 => "11", 1 => "12", _ => "asks" }) + "; the last game ran in " + (Game.RunningDirectX(w) is > 0 and var x ? "DirectX " + x : "an unknown one"),
            "Memory: " + (GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20) + " MB; processor threads: " + Environment.ProcessorCount,
            "DLLs to load: " + (LoaderIni.Dlls(w) is { Count: > 0 } d ? string.Join(", ", d.Select(Path.GetFileName)) : "none")
                + "; command before the game: " + (s.RunBefore == "" ? "no" : "yes") + ", after: " + (s.RunAfter == "" ? "no" : "yes")   // what they are is the person's own
        }));
        Part("CHECKS", Try(() => Game.Health(s).Select(x => (x.ok ? "ok  " : "!   ") + x.text)));
        Part("MODS", Try(() => Mods.List(s).SelectMany(m => new[] { (m.On ? "on   " : "off  ") + (m.Group == "" ? "" : m.Group + " / ") + m.Name }
            .Concat(m.On ? Mods.Check(s, m).Take(6).Select(x => "       ! " + x) : Array.Empty<string>()))));
        Part("CRASHES WINDOWS WROTE DOWN, 14 DAYS", crashes);
        for (int i = 0; i < logs.Count; i++)
            Part("MOD LOADER " + Version(logs[i]) + ", " + (i == 0 ? "THE LAST START" : i + " BEFORE THAT") + ", " + File.GetLastWriteTime(logs[i]).ToString("yyyy-MM-dd HH:mm"), new[] { texts[i] });
        Part("WINDSEAL", new[] { own });
        if (File.Exists(Log.Before))
            Part("WINDSEAL, EARLIER", new[] { Private.Mask(Log.Tail(Log.Before, 60_000)) });
        return Private.Mask(b.ToString());
    }
}
