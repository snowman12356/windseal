using System.Runtime.InteropServices;
// Windows' own DLLs come from Windows' folder only. Otherwise one of the same name beside Windseal.exe goes first, and people unzip into Downloads
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace WwmTool;

// the version is set in one place, <Version> in the project file
public static class About {
    public const string Author = "snowman12356";

    // as in the project file, "1.23.4-beta", but said as "1.23.4 beta"
    public static string Version => (System.Reflection.CustomAttributeExtensions
        .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(About).Assembly)?.InformationalVersion ?? "").Replace('-', ' ');
}

static class Program {
    // the same for the window controls, which are someone else's
    static nint FromWindows(string name, System.Reflection.Assembly by, DllImportSearchPath? where) =>
        Path.Combine(Environment.SystemDirectory, Path.GetFileNameWithoutExtension(name) + ".dll") is var f && File.Exists(f) ? NativeLibrary.Load(f) : 0;

    [STAThread]
    static int Main() {
        // looking through a mod's text never takes longer than this. Has to come before the first Regex
        AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(10));
        NativeLibrary.SetDllImportResolver(typeof(AntdUI.Button).Assembly, FromWindows);
        ApplicationConfiguration.Initialize();
        Ui.Look();
        using var one = new Mutex(true, "WwmModTool", out bool first);
        if (!first) {
            MessageBox.Show("Windseal is already open.", "Windseal");
            return 0;
        }
        LogFolder.Find();
        Log.Start();
        Application.ThreadException += (_, e) => {
            Log.Error("Not expected, after " + Log.Last, e.Exception);
            MessageBox.Show(Plain.Words(e.Exception), "Windseal");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Problem("Windseal crashed, after " + Log.Last + ": " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("In the background", e.Exception);
        try {
            Application.Run(new MainForm());
        } catch (Exception e) {
            Log.Error("Couldn't start", e);
            MessageBox.Show("Windseal couldn't start: " + Plain.Words(e) + "\n\nwindseal.log, in the Logs folder, says more.", "Windseal");
            return 1;
        }
        Log.Stop();
        return 0;
    }
}
