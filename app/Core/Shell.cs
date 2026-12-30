using System.Diagnostics;
namespace WwmTool;

public static class Shell {
    // a folder, a file or an address, the way Windows opens it. A test looks at what would be opened instead
    public static Action<string> Open = p => Process.Start(new ProcessStartInfo(Exactly(p)) { UseShellExecute = true });

    // Windows runs Coat.bat when it's asked to open "Coat" and both are there. With a \ at the end only the folder is meant
    internal static string Exactly(string p) => Directory.Exists(p) && !Path.EndsInDirectorySeparator(p) ? p + "\\" : p;
}
