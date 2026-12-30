using System.Text;
namespace WwmTool;

// windseal.log in the Logs folder: what was done and what went wrong, for the person to read or send along. Lines about something wrong
// start with "! ". Nothing personal goes in, see Private
public static class Log {
    const int Most = 1024 * 1024;
    static readonly object one = new();
    public static string At => Path.Combine(LogFolder.At, "windseal.log");
    public static string Before => Path.ChangeExtension(At, ".old.log");
    const string Head = "==== Windseal ", End = "closed normally";

    static readonly HashSet<string> said = new();
    public static bool Off;   // while uninstalling, or it would come back

    // what the person did last, for when the window hangs or something breaks
    public static string Last { get; private set; } = "starting";

    public static void Error(string what, Exception e) => Problem(what + ": " + e);

    // what a window is about to show: a message of our own, or a fault
    public static void Told(Exception e) {
        if (e is UserError)
            Write("told: " + e.Message.Replace("\n", " / ") + (e.InnerException is { } i ? "  because of " + i : ""));
        else
            Error("Told to the person", e);
    }

    // for things that are looked at again and again
    public static void Once(string what, Exception e) {
        lock (one)
            if (said.Count > 500 || !said.Add(what + e.GetType() + e.Message))
                return;
        Error(what, e);
    }

    public static void Problem(string text) => Write("! " + text);

    // code: the piece of source the button runs, which says more than its name
    public static string Did(string code) {
        var t = string.Join(" ", (code ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).Replace("async ", "").Replace("() => ", "");
        Last = t.Length > 90 ? t[..90] + "…" : t;
        Write("> " + Last);
        return Last;
    }

    public static void Write(string text) {
        if (Off)
            return;
        text = Private.Mask(text);
        if (text.Length > 20000)
            text = text[..20000] + "…";
        lock (one)
            do
                try {
                    Directory.CreateDirectory(LogFolder.At);
                    if (File.Exists(At) && new FileInfo(At).Length > Most)
                        File.Move(At, Before, true);
                    File.AppendAllText(At, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + text + "\r\n");
                    return;
                } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            while (!Directory.Exists(LogFolder.At) && LogFolder.FallBack());   // else there's nowhere left to say it
    }

    // nothing is written while this runs
    public static void Hold(Action a) {
        lock (one)
            a();
    }

    // ---- start and end, so that a start without an end shows
    public static DateTime? CutAt { get; private set; }   // when it stopped the last time, if that wasn't a normal end
    public static bool CutByFault { get; private set; }

    public static void Start() {
        // up to 1.11.0 they were beside the program
        foreach (var n in new[] { "windseal.log", "windseal.old.log" }) {
            string from = Path.Combine(Settings.Home, n), to = Path.Combine(LogFolder.At, n);
            if (File.Exists(from) && !File.Exists(to))
                SafeFile.Quietly("move " + n, () => {
                    Directory.CreateDirectory(LogFolder.At);
                    File.Move(from, to);
                });
        }
        var was = Tail(At, 6000);
        bool cut = was.Contains(Head) && !was.TrimEnd().EndsWith(End);
        CutAt = cut ? File.GetLastWriteTime(At) : null;
        CutByFault = cut && was[was.LastIndexOf(Head)..].Contains("! Windseal crashed");
        Write(Head + About.Version + ", Windows " + Environment.OSVersion.Version + ", .NET " + Environment.Version + ", process " + Environment.ProcessId
            + (Environment.IsPrivilegedProcess ? ", as administrator" : ""));
        if (cut)
            Problem("Windseal didn't close normally the last time: it crashed, or was ended from outside");
    }

    public static void Stop() => Write(End);

    // the end of a file that another program may be writing. Never fails
    public static string Tail(string f, int most) {
        try {
            using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            s.Seek(-Math.Min(s.Length, most), SeekOrigin.End);
            using var r = new StreamReader(s, Encoding.UTF8);
            return r.ReadToEnd();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }
}
