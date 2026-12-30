using System.Diagnostics;
namespace WwmTool;

public static class Shell {
    // a folder, a file or an address, the way Windows opens it. A test looks at what would be opened instead
    public static Action<string> Open = p => Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
}
