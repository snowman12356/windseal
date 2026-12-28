using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace WwmTool;

// Things deleted on request go to the Recycle Bin. Test runs delete them for real, to keep the person's bin clean
public static class Bin {
    static readonly bool test = Environment.GetEnvironmentVariable("WWMTOOL_TEST_CLOSED") == "1";

    public static void Send(string p) {
        if (test) {
            if (Directory.Exists(p))
                Mods.Delete(p);
            else
                File.Delete(p);
            return;
        }
        if (Directory.Exists(p))
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        else if (File.Exists(p))
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }
}

// Takes Windseal off this PC. It goes by a list of what it brought and what it made, and never deletes a folder just
// because Windseal was in it: people unzip things into Downloads.
public static class Uninstall {
    public class Plan {
        public List<string> Program = new(), Mods = new(), Loader = new(), Mine = new(),
            Shortcuts = new();

        public IEnumerable<string> All => Shortcuts.Concat(Loader).Concat(Mods).Concat(Mine).Concat(Program);
    }

    static bool There(string p) => File.Exists(p) || Directory.Exists(p);
    static IEnumerable<string> Dirs(string d) => Directory.Exists(d) ? Directory.GetDirectories(d) : Array.Empty<string>();

    public static Plan Make(Settings s, bool mods, bool mine, IEnumerable<string> places = null) {
        var p = new Plan();
        var home = Settings.Home.TrimEnd('\\');
        // what came in the zip, and the settings and small pictures it made for itself
        foreach (var f in Legal.Text("shipped.txt").Split('\n').Select(x => x.Trim()).Where(x => x != ""))
            p.Program.Add(Path.Combine(home, f));
        foreach (var f in new[] { "settings.json", "settings.json.new", "settings (damaged).json", "windseal.log", "windseal.old.log", "Previews" })
            p.Program.Add(Path.Combine(home, f));
        p.Program = p.Program.Where(There).ToList();
        if (mods) {
            if (s.ModsDir != "" && File.Exists(Path.Combine(s.ModsDir, "d3dx.ini")))
                p.Mods = new[] { "Mods", "ShaderFixes", "ShaderFixes_DX12", "d3dx.ini", "d3dx_user.ini" }.Select(x => Path.Combine(s.ModsDir, x)).Where(There)
                    .ToList();
            if (s.Win64r != "" && File.Exists(Path.Combine(s.Win64r, "wwm.exe"))) {
                foreach (var f in new[] { "dxgi.dll", "dxgi.dll.off" }) {
                    var x = Path.Combine(s.Win64r, f);
                    if (File.Exists(x) && Game.IsLoader(x))
                        p.Loader.Add(x);
                }   // a dxgi.dll of something else, such as ReShade, stays
                // what an older loader left behind goes too, unless that one is still in use: the game wouldn't start without its files
                if (!Game.LoaderOn(s.Win64r) || Game.LoaderKnown(s.Win64r)) {
                    foreach (var f in new[] { "wwmfix.dll", "wwm_dx12.ini", "wwm_dx12" })
                        p.Loader.Add(Path.Combine(s.Win64r, f));
                    p.Loader.AddRange(Directory.GetFiles(s.Win64r, "wwm_dx12_*.log"));
                }
                p.Loader.Add(Path.Combine(s.Win64r, "windseal_loader.log"));
                p.Loader = p.Loader.Where(There).ToList();
            }
        }
        if (mine) {
            // only the sets, things, backups and copies the tool made; these folders can be set to anywhere
            p.Mine.AddRange(Dirs(s.Textures).Where(d => { try { return MainForm.HasSet(d); } catch (IOException) { return false; } }));
            p.Mine.AddRange(Library.List(s).Select(a => a.Dir));
            p.Mine.Add(Path.Combine(s.Library, ".pictures"));
            p.Mine.AddRange(Backups.List(s));
            p.Mine.Add(Path.Combine(s.Backup, "Original pictures"));
            p.Mine.AddRange(WwmTool.Mods.Gone(s));
            p.Mine.Add(Path.Combine(home, "Ini history"));
            p.Mine = p.Mine.Where(There).ToList();
        }
        p.Shortcuts = Links(places
            ?? new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.StartMenu,
            Environment.SpecialFolder.CommonStartMenu }.Select(Environment.GetFolderPath)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch")),
            Environment.ProcessPath);
        return p;
    }

    // where a shortcut leads. Windows' script tool can't do this for names outside the PC's own language
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, nint data, uint flags);
    }

    static string Target(string lnk) {
        var l = Activator.CreateInstance(Type.GetTypeFromCLSID(new("00021401-0000-0000-C000-000000000046")));
        try {
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)l).Load(lnk, 0);
            var b = new StringBuilder(1024);
            ((IShellLink)l).GetPath(b, b.Capacity, 0, 0);
            return b.ToString();
        } finally { Marshal.FinalReleaseComObject(l); }
    }

    public static List<string> Links(IEnumerable<string> places, string exe) {
        var r = new List<string>();
        foreach (var d in places.Where(x => !string.IsNullOrEmpty(x) && Directory.Exists(x)))
            foreach (var f in Directory.EnumerateFiles(d, "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                try {
                    if (string.Equals(Target(f), exe, StringComparison.OrdinalIgnoreCase))
                        r.Add(f);
                } catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException) { }   // a shortcut that can't be read isn't ours
        return r.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // returns what couldn't be removed. The program file itself goes last, once the window is closed
    public static List<string> Run(Plan p) {
        Game.NeedClosed();
        var left = new List<string>();
        var keep = new HashSet<string>(p.Program.Concat(p.Shortcuts), StringComparer.OrdinalIgnoreCase);
        var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in p.All) {
            if (!There(x) || Path.GetPathRoot(x) == x)
                continue;
            // the program's own files are simply deleted; mods and everything the person made go to the Recycle Bin
            try {
                if (!keep.Contains(x))
                    Bin.Send(x);
                else if (Directory.Exists(x))
                    Mods.Delete(x);
                else {
                    File.SetAttributes(x, FileAttributes.Normal);
                    File.Delete(x);
                }
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { }   // it's still there, so it's reported below
            if (There(x))
                left.Add(x);
            else if (!p.Shortcuts.Contains(x) && !p.Loader.Contains(x))
                parents.Add(Path.GetDirectoryName(x));
        }
        // folders that are empty now, from the inside out, but not the one the program is still in
        var home = Settings.Home.TrimEnd('\\');
        foreach (var d in parents.Concat(new[] { "Textures", "Library", "Backups", "Removed mods", "Source", "Add-on",
            "Licenses" }.Select(x => Path.Combine(home, x)))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length))
            if (!d.Equals(home, StringComparison.OrdinalIgnoreCase))
                Empty(d);
        return left;
    }

    static void Empty(string d) {
        try {
            if (Directory.Exists(d) && Path.GetPathRoot(d) != d && !Directory.EnumerateFileSystemEntries(d).Any())
                Directory.Delete(d);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // an empty folder that stays does no harm
    }

    // a program can't delete itself while it runs, so Windows does it a moment after it closes. The folder goes only if it's empty
    public static ProcessStartInfo Last(string exe, string home) {
        var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) {
            UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };
        i.Environment["WINDSEAL_EXE"] = exe;
        i.Environment["WINDSEAL_HOME"] = home.TrimEnd('\\');
        i.Arguments = "/d /q /v:off /c \"for /l %i in (1,1,40) do @(if exist \"%WINDSEAL_EXE%\" (del /f /q \"%WINDSEAL_EXE%\" >nul 2>&1 & ping -n 2 127.0.0.1 >nul) else (rd \"%WINDSEAL_HOME%\" >nul 2>&1 & exit))\"";
        return i;
    }
}

public class UninstallWindow : Form {
    readonly AntdUI.Radio keep = Dot("Keep my mods"),
        drop = Dot("Remove my mods and the mod loader");

    readonly AntdUI.Checkbox mine = new() {
        Text = "Also remove my pictures, library and backups",
        AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI Semibold", 10.5f), Margin = new(0, 0, 0, 2)
    };

    public bool RemoveMods => drop.Checked;
    public bool RemoveMine => mine.Checked;

    static AntdUI.Radio Dot(string t) =>
        new() {
            Text = t, AutoCheck = true, AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI Semibold", 10.5f),
            Margin = new(0, 0, 0, 2)
        };

    public UninstallWindow() {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Uninstall Windseal";
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MaximizeBox = MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
        int U(int x) => LogicalToDeviceUnits(x);
        int wide = U(520);
        var p = new FlowLayoutPanel {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new(U(22), U(18), U(22), U(14))
        };
        Label Say(string t, bool dim, int left, int below) {
            var l = Ui.Txt(t, dim, 10f);
            l.MaximumSize = new(wide - U(left), 0);
            l.Margin = new(U(left), 0, 0, U(below));
            p.Controls.Add(l);
            return l;
        }
        var h = Say("Uninstall Windseal", false, 0, 6);
        h.Font = new Font(Ui.Serif, 18f);
        h.ForeColor = Ui.Hot;
        h.Margin = new(0, 0, 0, U(16));
        p.Controls.Add(keep);
        keep.Margin = new(0, 0, 0, U(8));
        p.Controls.Add(drop);
        drop.Margin = new(0, 0, 0, U(16));
        keep.Checked = true;
        p.Controls.Add(mine);
        mine.Margin = new(0, 0, 0, U(20));
        var go = Ui.Btn("Uninstall", (_, _) => DialogResult = DialogResult.OK, true);
        var no = Ui.Btn("Cancel", (_, _) => DialogResult = DialogResult.Cancel);
        go.DefaultBack = go.DefaultBorderColor = Ui.Cinnabar;
        go.Type = AntdUI.TTypeMini.Default;
        go.ForeColor = Ui.Fg;
        var bar = Ui.Bar(no, go);
        bar.Dock = DockStyle.None;
        p.Controls.Add(bar);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(p);
    }

    public void Choose(bool mods, bool own) {
        drop.Checked = mods;
        keep.Checked = !mods;
        mine.Checked = own;
    }   // for the tests
}

public partial class MainForm {
    async Task RemoveWindseal() {
        Game.NeedClosed();
        if (collecting || busy)
            throw new Exception("Windseal is still reading from the game. Wait a moment, then try again.");
        bool mods, own;
        using (var w = new UninstallWindow()) {
            if (w.ShowDialog(this) != DialogResult.OK)
                return;
            mods = w.RemoveMods;
            own = w.RemoveMine;
        }
        Uninstall.Plan plan = null;
        await Work(() => plan = Uninstall.Make(s, mods, own));
        // the things that hurt to lose are named before anything happens
        if (mods || own) {
            var l = new List<string>();
            if (mods) {
                var n = Mods.List(s).Select(m => m.Name).ToList();
                l.Add(n.Count == 0 ? "• mod settings"
                    : "• " + n.Count + (n.Count == 1 ? " mod: " : " mods: ") + string.Join(", ", n.Take(8))
                    + (n.Count > 8 ? " and " + (n.Count - 8) + " more" : ""));
                if (plan.Loader.Count > 0)
                    l.Add("• the mod loader");
            }
            if (own)
                l.Add("• " + plan.Mine.Count + " pictures, library things and backups");
            if (!Ask("Move these to the Recycle Bin?\n\n" + string.Join("\n", l) + "\n\nAnything too big for it is deleted for good."))
                return;
        }
        tick.Stop();
        try {
            hunter?.Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        Log.Off = true;
        List<string> left = null;
        await Work(() => left = Uninstall.Run(plan));
        var home = Settings.Home.TrimEnd('\\');
        var exe = Environment.ProcessPath;
        var rest = Directory.EnumerateFileSystemEntries(home).Where(x => !x.Equals(exe, StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToList();
        MessageBox.Show(this,
            "Windseal is uninstalled." + (mods ? "" : "\n\nYour mods: " + s.ModsDir)
                + (rest.Count > 0 ? "\n\nStill in its folder: " + string.Join(", ", rest.Take(10)) + (rest.Count > 10 ? " and more" : "") : "")
                + (left.Count > 0 ? "\n\nIn use, so not removed:\n" + string.Join("\n", left.Take(6)) : ""),
            Text);
        Process.Start(Uninstall.Last(exe, home));
        Close();
    }
}
