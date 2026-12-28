using System.Diagnostics;
namespace WwmTool;

public static class Shell {
    // a folder, a file or an address, the way Windows opens it
    public static void Open(string p) => Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
}
