namespace WwmTool;

// the version is set in one place, <Version> in the project file
public static class About {
    public const string Author = "snowman12356";

    public static string Version => typeof(About).Assembly.GetName().Version is { } v
        ? v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "") : "";
}

static class Program {
    [STAThread]
    static int Main() {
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
