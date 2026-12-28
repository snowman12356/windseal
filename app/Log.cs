namespace WwmTool;

// windseal.log next to the program: what went wrong, for the person to read or send along
public static class Log {
    const int Most = 512 * 1024;
    static readonly object one = new();
    public static string At => Path.Combine(Settings.Home, "windseal.log");

    static readonly HashSet<string> said = new();
    public static bool Off;   // while uninstalling, or it would come back

    public static void Error(string what, Exception e) => Write(what + ": " + e);

    // for things that are looked at again and again
    public static void Once(string what, Exception e) {
        lock (one)
            if (said.Count > 500 || !said.Add(what + e.GetType() + e.Message))
                return;
        Error(what, e);
    }

    public static void Write(string text) {
        if (Off)
            return;
        lock (one)
            try {
                if (File.Exists(At) && new FileInfo(At).Length > Most)
                    File.Move(At, Path.ChangeExtension(At, ".old.log"), true);
                File.AppendAllText(At, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n");
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // nowhere left to say it
    }
}
