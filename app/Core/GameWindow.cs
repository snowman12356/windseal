using System.Diagnostics;
using System.Runtime.InteropServices;
namespace WwmTool;

// The game's window, through what Windows offers every program
public static class GameWindow {
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32")] static extern bool GetClientRect(nint h, out Edges r);
    [DllImport("user32")] static extern bool ClientToScreen(nint h, ref Point p);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    [DllImport("user32")] static extern bool IsWindow(nint h);
    [DllImport("user32")] static extern bool ClipCursor(nint none);
    [DllImport("user32")] static extern nint GetLastActivePopup(nint h);
    struct Edges { public int L, T, R, B; }

    public static Func<nint> Front = GetForegroundWindow;   // tests have no real one
    public static Func<nint, bool> Is = IsGame;

    static int pid;
    static bool game;

    static bool IsGame(nint h) {
        GetWindowThreadProcessId(h, out int p);
        if (p != pid) {
            pid = p;
            try {
                using var q = Process.GetProcessById(p);
                game = q.ProcessName.Equals("wwm", StringComparison.OrdinalIgnoreCase);
            } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { game = false; }
        }
        return game;
    }

    public static bool Ours(nint h) {
        GetWindowThreadProcessId(h, out int p);
        return p == Environment.ProcessId;
    }

    // its picture on the screen, without a frame; empty when it's gone or minimised
    public static Rectangle Place(nint h) {
        var p = new Point();
        return !IsWindow(h) || IsIconic(h) || !GetClientRect(h, out var r) || !ClientToScreen(h, ref p) ? default : new(p.X, p.Y, r.R - r.L, r.B - r.T);
    }

    public static bool IsThere(nint h) => IsWindow(h);

    public static void ToFront(nint h) => SetForegroundWindow(h);

    // the newest question or window on top of ours, or ours itself
    public static nint Top(nint h) => GetLastActivePopup(h);

    public static void FreeMouse() => ClipCursor(0);
}
