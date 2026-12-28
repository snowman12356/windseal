using System.Diagnostics;
using System.Reflection.PortableExecutable;
namespace WwmTool;

// What else happens when you play: a command before the game, one once it's running, and DLLs the loader takes into the game
public static class Extras {
    static readonly string[] Taken = { "dxgi", "d3d11", "d3d12", "d3d12core" };

    static bool IsReShade(string f) {
        try {
            return File.Exists(f) && (FileVersionInfo.GetVersionInfo(f).FileDescription ?? "").Contains("ReShade");
        } catch (IOException) { return false; }
    }

    // one path per line, as typed or pasted. Says what's wrong with the first one that can't work
    public static List<string> Read(string text) {
        var l = new List<string>();
        foreach (var x in text.Split('\n')) {
            var f = x.Trim().Trim('"').Trim();
            if (f == "")
                continue;
            var n = Path.GetFileName(f);
            if (!Path.IsPathFullyQualified(f) || !File.Exists(f))
                throw new Exception("This file wasn't found:\n" + f);
            f = Path.GetFullPath(f);
            if (!f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                throw new Exception(n + " isn't a DLL.");
            if (Taken.Contains(Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase))
                throw new Exception(n + " is a mod loader or stands in for a part of Windows, so it can't be added here. For ReShade, pick ReShade64.dll.");
            if (!For64(f))
                throw new Exception(n + " isn't a 64-bit DLL, and the game needs one." + (IsReShade(f) ? " Pick ReShade64.dll." : ""));
            if (!l.Contains(f, StringComparer.OrdinalIgnoreCase))
                l.Add(f);
        }
        return l;
    }

    static bool For64(string f) {
        try {
            using var r = new PEReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return r.PEHeaders.CoffHeader.Machine == Machine.Amd64 && r.PEHeaders.IsDll;
        } catch (BadImageFormatException) { return false; }
    }

    // ReShade only starts in a game that has a ReShade.ini next to its .exe
    public static void Ready(string w) {
        var ini = Path.Combine(w, "ReShade.ini");
        if (File.Exists(ini) || LoaderIni.Dlls(w).FirstOrDefault(IsReShade) is not { } f)
            return;
        var own = Path.Combine(Path.GetDirectoryName(f), "reshade-shaders");
        if (!Directory.Exists(own))
            own = @".\reshade-shaders";
        IniText.Write(ini, $"[GENERAL]\r\nEffectSearchPaths={own}\\Shaders\\**\r\nTextureSearchPaths={own}\\Textures\\**\r\nPresetPath=.\\ReShadePreset.ini\r\n");
    }

    // a program, a .bat file, or anything the Windows command line takes
    public static System.Diagnostics.Process Run(string cmd, string w) {
        var bare = cmd.Trim('"');
        bool file = File.Exists(bare);
        if (file)
            cmd = "\"" + bare + "\"";
        return Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /c \"" + cmd + "\"") {
            UseShellExecute = false,
            CreateNoWindow = true, WorkingDirectory = file ? Path.GetDirectoryName(Path.GetFullPath(bare)) : w
        });
    }
}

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
            } catch (Exception e) when (Fault == null) { Bad(e); }   // back to the window, with everything still filled in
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
