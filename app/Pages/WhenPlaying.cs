namespace WwmTool;

public partial class MainForm {
    (DateTime from, bool mods)? after;

    Task WhenPlaying() {
        var a = new[] { s.RunBefore, s.RunAfter, string.Join("\r\n", LoaderIni.Dlls(s.Win64r)) };
        while (true) {
            a = AskFor(this, "When you play", "Save", ("Run before the game starts", a[0], AskWindow.Program),
                ("Run once the game is running", a[1], AskWindow.Program),
                ("DLLs to load with your mods, such as ReShade. Only add ones you trust", a[2], AskWindow.Dlls));
            if (a == null)
                return Task.CompletedTask;
            try {
                var l = Extras.Read(a[2]);
                if (!l.SequenceEqual(LoaderIni.Dlls(s.Win64r)))
                    LoaderIni.SetDlls(s.Win64r, l);
                Extras.Ready(s.Win64r);
                s.RunBefore = a[0];
                s.RunAfter = a[1];
                s.Save();
                LoadHealth();
                Say(Game.Running ? "Saved. It counts from the next start" : "Saved");
                return Task.CompletedTask;
            } catch (Exception e) { Bad(e); }   // back to the window, with everything still filled in
        }
    }

    // gives a quick command, such as copying files, time to finish; a program that stays open doesn't hold the game up for long
    async Task RunBefore() {
        if (s.RunBefore == "")
            return;
        using var p = Extras.Run(s.RunBefore, s.Win64r);
        if (p == null)
            return;
        try {
            await p.WaitForExitAsync(new CancellationTokenSource(3000).Token);
        } catch (OperationCanceledException) { return; }
        if (p.ExitCode != 0)
            Say("The command before the game reported a problem (" + p.ExitCode + ")");
    }

    // with mods: once the loader has written its log, so it's in the game by then
    void RunAfter(bool running) {
        if (after is not { } t)
            return;
        if (!running) {
            if (DateTime.Now - t.from > TimeSpan.FromMinutes(10))
                after = null;
            return;
        }
        if (t.mods && File.GetLastWriteTime(Game.LoaderLog(s.Win64r)) < t.from)
            return;
        after = null;
        if (s.RunAfter != "")
            Try(() => Extras.Run(s.RunAfter, s.Win64r)?.Dispose());
    }
}
