using System.Text.Json;
using System.Text.RegularExpressions;
namespace WwmTool;

// The Logs folder: Windseal's own log, a copy of the loader's log of each game, and a report for each crash. Only so many are kept, the person
// says how many. The folder may be anywhere and hold other things, so only files with names of ours are ever moved or deleted
public static class LogFolder {
    public const int Usual = 10;
    public static readonly int[] Choices = { 5, 10, 20, 50 };
    const string Stamp = "yyyy-MM-dd HH.mm.ss";
    static readonly Regex game = new(@"^loader \d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d\.log$"), crash = new(@"^crash \d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d\.txt$");
    static readonly object one = new();
    static string chosen;   // null: beside the program

    public static string At => chosen ?? Path.Combine(Settings.Home, "Logs");

    public static void Set(Settings s) => chosen = s.LogsDir == "" ? null : s.LogsDir;

    // before the settings are loaded, so that what goes wrong there is in the right log too
    public static void Find() {
        try {
            using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(Settings.Home, "settings.json")));
            chosen = j.RootElement.TryGetProperty("LogsDir", out var d) && d.GetString() is { Length: > 0 } x ? x : null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { chosen = null; }   // Settings says so
    }

    // the chosen folder can't be written to, such as one on a drive that isn't there now. Until the next start the usual one does
    public static bool FallBack() {
        if (chosen == null)
            return false;
        chosen = null;
        return true;
    }

    static List<string> In(string d, Func<string, bool> name) {
        try {
            return Directory.Exists(d) ? Directory.GetFiles(d).Where(f => name(Path.GetFileName(f))).OrderByDescending(Path.GetFileName).ToList() : new();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    public static List<string> Ours(string d) => In(d, n => game.IsMatch(n) || crash.IsMatch(n) || n is "windseal.log" or "windseal.old.log");
    public static List<string> Games => In(At, n => game.IsMatch(n));   // the newest first
    public static List<string> Crashed => In(At, n => crash.IsMatch(n));

    // another folder, or "" for the usual one. What's there already moves along
    public static void Use(Settings s, string dir) {
        string old = At, to = dir == "" ? Path.Combine(Settings.Home, "Logs") : dir;
        if (old.TrimEnd('\\').Equals(to.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) {
            s.LogsDir = dir;
            Set(s);
            return;
        }
        Directory.CreateDirectory(to);
        using (File.Create(Path.Combine(to, "windseal.part"), 1, FileOptions.DeleteOnClose)) { }   // says so now if it can't be written to
        lock (one)
            Log.Hold(() => {
                foreach (var f in Ours(old))
                    if (!File.Exists(Path.Combine(to, Path.GetFileName(f))))
                        try {
                            File.Move(f, Path.Combine(to, Path.GetFileName(f)));
                        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // it stays where it was
                s.LogsDir = dir;
                Set(s);
            });
        Log.Write("the logs have another folder now");
    }

    public static string NameOf(string log) => "loader " + File.GetLastWriteTime(log).ToString(Stamp) + ".log";

    static int Most(Settings s) => Math.Clamp(s.KeepLogs, 1, 500);

    public static void Trim(Settings s) {
        lock (one)
            foreach (var f in Games.Skip(Most(s)).Concat(Crashed.Skip(Most(s))))
                SafeFile.Quietly("clear out an old log", () => File.Delete(f));
    }

    // copies the loader's logs of games that are over; returns the text of the last one if that's new here
    static (string text, DateTime end)? Collect(Settings s) {
        (string, DateTime)? fresh = null;
        lock (one) {
            var l = Report.LoaderLogs(s.Win64r);
            if (Game.Running && l.FirstOrDefault() == Game.LoaderLog(s.Win64r))
                l.RemoveAt(0);
            foreach (var f in l.Take(Most(s))) {
                var end = File.GetLastWriteTime(f);
                var to = Path.Combine(At, NameOf(f));
                if (File.Exists(to))
                    continue;
                var t = Report.Read(f);
                if (t.StartsWith("(can't be read"))
                    continue;
                SafeFile.Quietly("keep the loader's log", () => {
                    Directory.CreateDirectory(At);
                    SafeFile.Write(to, t);
                    File.SetLastWriteTime(to, end);
                });
                if (f == Game.LoaderLog(s.Win64r))
                    fresh = (t, end);
            }
        }
        Trim(s);
        return fresh;
    }

    public static bool Broke(string log) => log.Contains("! the loader made a mistake") || log.Contains("! the graphics card was lost") || log.Contains("! the loader could not start");

    static void SaveCrash(Settings s) {
        if (Log.Off)
            return;
        var to = Path.Combine(At, "crash " + DateTime.Now.ToString(Stamp) + ".txt");
        var t = Report.Make(s);
        if (SafeFile.Quietly("save a crash report", () => {
            Directory.CreateDirectory(At);
            SafeFile.Write(to, t);
        }))
            Log.Write("saved " + Path.GetFileName(to));
        Trim(s);
    }

    // a game just ended. A missing last line in its log alone is no crash: some games end themselves the hard way
    public static void GameOver(Settings s, List<string> windows) {
        if (Log.Off)
            return;
        var last = Collect(s);
        if (windows.Any(x => x.Contains("wwm.exe")) || last is { } l && Broke(l.text))
            SaveCrash(s);
    }

    // Windseal just started: what happened while it was closed, and whether it broke itself the last time
    public static void Opened(Settings s) {
        if (Log.Off)
            return;
        bool own = Log.CutAt is { } cut && (Log.CutByFault || Crashes.Since(cut.AddMinutes(-1)).Any(x => x.Contains("Windseal.exe")));
        // the loader writes a line every minute, so a crash is close to its last one
        bool theirs = Collect(s) is { } l && (Broke(l.text) || Crashes.Since(l.end.AddMinutes(-2), l.end.AddMinutes(5)).Any(x => x.Contains("wwm.exe")));
        if (own || theirs)
            SaveCrash(s);
    }
}
