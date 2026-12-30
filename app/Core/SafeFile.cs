using System.Text;
namespace WwmTool;

// Every file Windseal changes is written next to itself first and then swapped in whole, so a crash or a full drive never leaves half a file
public static class SafeFile {
    static readonly Encoding Plain = new UTF8Encoding(false);

    public static void Write(string file, string text) => Write(file, Plain.GetBytes(text));
    public static void Write(string file, byte[] bytes) => Make(file, s => s.Write(bytes));

    public static void Make(string file, Action<Stream> write) {
        var part = file + ".new";
        try {
            using (var s = File.Create(part)) {
                write(s);
                if (s.CanWrite)   // a BinaryWriter closes it
                    s.Flush(true);   // onto the drive itself, or a power cut after the swap could leave an empty file
            }
            try {
                for (int i = 0; ; i++)
                    try {
                        File.Move(part, file, true);
                        break;
                    } catch (Exception e) when (i < 5 && e is IOException or UnauthorizedAccessException && File.Exists(part)) { Thread.Sleep(30); }   // a virus scanner looks at every new file
            } catch (UnauthorizedAccessException e) {   // Windows doesn't say which file
                throw new UnauthorizedAccessException("Access to the path '" + file + "' is denied.", e);
            }
        } catch {
            Quietly("clean up " + part, () => File.Delete(part));
            throw;
        }
    }

    // for clearing up afterwards: worth a line in the log, but not worth stopping for
    public static bool Quietly(string what, Action a) {
        try {
            a();
            return true;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            Log.Error("Couldn't " + what, e);
            return false;
        }
    }

    public static void Remove(string dir) => Quietly("remove " + dir, () => {
        if (Directory.Exists(dir))
            Mods.Delete(dir);
    });

    // the first change of a day keeps a copy of a settings file as it was
    public static void KeepToday(string file, string name) {
        var copy = Path.Combine(Settings.Home, "Ini history", name + " " + DateTime.Now.ToString("yyyy-MM-dd") + ".ini");
        if (!File.Exists(file) || File.Exists(copy))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(copy));
        File.Copy(file, copy);
    }
}
