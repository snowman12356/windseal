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
