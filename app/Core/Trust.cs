using System.Security.Cryptography;
using System.Text;
namespace WwmTool;

// What the person said yes to: a command, a program that opens pictures or shapes, or a mod loader they built themselves. Also the dxgi.dll that Set up moved out of the way.
// Kept with their own Windows account and not beside Windseal, where a mod pack that's unzipped over it could bring a list of its own
public static class Trust {
    public static string At = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Windseal", "confirmed.txt");

    static string Line(string kind, byte[] what) => kind + " " + Convert.ToHexString(SHA256.HashData(what));

    static List<string> All() {
        try {
            return File.ReadAllLines(At).ToList();
        } catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
            return new();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {   // then it's asked again
            Log.Once("Couldn't read what was confirmed", e);
            return new();
        }
    }

    static bool Has(string line) => All().Contains(line);

    static void Add(string line) {
        var l = All();
        if (l.Contains(line))
            return;
        SafeFile.Quietly("remember what was confirmed", () => {
            Directory.CreateDirectory(Path.GetDirectoryName(At));
            SafeFile.Write(At, string.Join("\n", l.Append(line).TakeLast(200)) + "\n");
        });
    }

    public static bool Command(string c) => c == "" || Has(Line("command", Encoding.UTF8.GetBytes(c)));
    public static void AddCommand(string c) {
        if (c != "")
            Add(Line("command", Encoding.UTF8.GetBytes(c)));
    }

    // by where it is and not by what's in it, since programs are updated
    static string Where(string exe) => Line("program", Encoding.UTF8.GetBytes(Path.GetFullPath(exe).ToLowerInvariant()));
    public static bool Program(string exe) => Has(Where(exe));
    public static void AddProgram(string exe) => Add(Where(exe));

    // kind: "loader" or "kept"
    public static bool Holds(string kind, string file) {
        try {
            return File.Exists(file) && Has(Line(kind, File.ReadAllBytes(file)));
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static void AddFile(string kind, string file) => Add(Line(kind, File.ReadAllBytes(file)));
}
