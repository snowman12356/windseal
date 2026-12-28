namespace WwmTool;

// windseal.log next to the program: what went wrong, for the person to read or send along
public static class Log {
    const int Most = 512 * 1024;
    static readonly object one = new();
    public static string At => Path.Combine(Settings.Home, "windseal.log");

    public static void Error(string what, Exception e) => Write(what + ": " + e);

    public static void Write(string text) {
        lock (one)
            try {
                if (File.Exists(At) && new FileInfo(At).Length > Most)
                    File.Move(At, Path.ChangeExtension(At, ".old.log"), true);
                File.AppendAllText(At, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n");
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // nowhere left to say it
    }
}
