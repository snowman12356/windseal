using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace WwmTool;

// Where the game can be: Steam, Epic or its own launcher. Every folder here is the one with wwm.exe in it
public static class Versions {
    public record Place(string Folder, string Shop);   // Shop: Steam, Epic or "" for any other
    record EpicGame(string Folder, string Address, string Version);

    const string Bin = @"Engine\Binaries\Win64r";
    static readonly Regex Named = new(@"where\s*winds\s*meet|^wwm|燕云十六声|燕雲十六聲", RegexOptions.IgnoreCase);

    // tests point these somewhere else
    public static string EpicNotes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        @"Epic\EpicGamesLauncher\Data\Manifests");

    public static Func<IEnumerable<string>> Installed = FromWindows,
        Looked = LookAround;

    static bool Has(string w) {
        try {
            return File.Exists(Path.Combine(w, "wwm.exe"));
        } catch (ArgumentException) { return false; }
    }

    // the game may sit right in a folder or one or two deeper: the game's own launcher keeps it in "wwm_standard"
    static IEnumerable<string> Under(string d) {
        if (string.IsNullOrWhiteSpace(d) || !Directory.Exists(d))
            yield break;
        if (Has(d))
            yield return d;
        var at = new List<string> { d };
        for (int deep = 0; deep < 3; deep++) {
            foreach (var x in at)
                if (Has(Path.Combine(x, Bin)))
                    yield return Path.Combine(x, Bin);
            at = at.SelectMany(Inside).Take(400).ToList();
        }
    }

    static string[] Inside(string d) {
        try {
            return Directory.GetDirectories(d);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    public static List<Place> All() {
        var r = new List<Place>();
        void Add(IEnumerable<string> l) {
            foreach (var x in l) {
                var w = Path.GetFullPath(x).TrimEnd('\\');
                if (!r.Any(p => p.Folder.Equals(w, StringComparison.OrdinalIgnoreCase)))
                    r.Add(new(w, Shop(w)));
            }
        }
        if (Game.FindSteam() is { } st)
            Add(new[] { st });
        Add(Epics().SelectMany(e => Under(e.Folder)));
        Add(Installed().SelectMany(Under));
        if (Running() is { } on)
            Add(new[] { on });
        if (r.Count == 0)
            Add(Looked().SelectMany(Under));
        return r;
    }

    public static string Shop(string w) => InSteam(w) ? "Steam" : EpicOf(w) != null ? "Epic" : "";
    public static bool InSteam(string w) => w.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
    public static string Label(Place p) => (p.Shop == "" ? "Other" : p.Shop) + ":  " + p.Folder;

    // Epic keeps a small text file about each game it installed
    static List<EpicGame> Epics() {
        var l = new List<EpicGame>();
        string[] files;
        try {
            files = Directory.GetFiles(EpicNotes, "*.item");
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return l; }
        foreach (var f in files)
            try {
                using var j = JsonDocument.Parse(File.ReadAllText(f));
                string S(string k) => j.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
                var d = S("InstallLocation").Replace('/', '\\').TrimEnd('\\');
                if (d == "" || S("AppName") == "" || !Named.IsMatch(S("DisplayName")) && !Under(d).Any())
                    continue;
                var id = new[] { S("CatalogNamespace"), S("CatalogItemId"), S("AppName") };
                l.Add(new(d,
                    "com.epicgames.launcher://apps/" + (id.Contains("") ? Uri.EscapeDataString(id[2]) : string.Join("%3A", id.Select(Uri.EscapeDataString)))
                        + "?action=launch&silent=true",
                    S("AppVersionString")));
            } catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Once("Couldn't read Epic's " + f, e); }
        return l;
    }

    static EpicGame EpicOf(string w) => w == "" ? null : Epics().FirstOrDefault(e => (w + "\\").StartsWith(e.Folder + "\\", StringComparison.OrdinalIgnoreCase));

    // the list of installed programs in Windows' settings
    static IEnumerable<string> FromWindows() {
        var l = new List<string>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Default) })
            try {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var all = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (all == null)
                    continue;
                foreach (var n in all.GetSubKeyNames()) {
                    using var k = all.OpenSubKey(n);
                    if (k?.GetValue("DisplayName") is not string name || !Named.IsMatch(name))
                        continue;
                    if (k.GetValue("InstallLocation") is string d)
                        l.Add(d.Trim('"', ' '));
                    foreach (var v in new[] { "DisplayIcon", "UninstallString" })
                        if (k.GetValue(v) is string x && Regex.Match(x, @"^\s*""?([a-z]:\\[^""]+?\.(exe|ico))", RegexOptions.IgnoreCase) is { Success: true } m)
                            l.Add(Path.GetDirectoryName(m.Groups[1].Value));
                }
            } catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { Log.Once("Couldn't read the installed programs", e); }
        return l;
    }

    // folders with the game's name, on every drive and in the usual places
    static IEnumerable<string> LookAround() {
        foreach (var v in DriveInfo.GetDrives().Where(v => v.DriveType == DriveType.Fixed && v.IsReady))
            foreach (var d in Inside(v.Name)) {
                if (Named.IsMatch(Path.GetFileName(d)))
                    yield return d;
                if (Regex.IsMatch(Path.GetFileName(d), "game|^program files|^netease", RegexOptions.IgnoreCase))
                    foreach (var x in Inside(d)) {
                        if (Named.IsMatch(Path.GetFileName(x)))
                            yield return x;
                        if (Regex.IsMatch(Path.GetFileName(x), "game|^netease", RegexOptions.IgnoreCase))
                            foreach (var y in Inside(x))
                                if (Named.IsMatch(Path.GetFileName(y)))
                                    yield return y;
                    }
            }
    }

    // where the running game was started from. Windows tells this about any program; the game itself isn't touched
    [DllImport("kernel32", SetLastError = true)]
    static extern nint OpenProcess(int access, bool inherit,
        int id);

    [DllImport("kernel32")] static extern bool CloseHandle(nint h);

    [DllImport("kernel32",
            CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(nint h,
        int flags, StringBuilder name, ref int size);

    public static string Running() {
        if (!Game.Running)
            return null;
        foreach (var p in Process.GetProcessesByName("wwm")) {
            var h = OpenProcess(0x1000, false, p.Id);
            if (h == 0)
                continue;
            try {
                int n = 1024;
                var b = new StringBuilder(n);
                if (QueryFullProcessImageName(h, 0, b, ref n) && Path.GetDirectoryName(b.ToString()) is { } w && Has(w))
                    return w;
            } finally { CloseHandle(h); }
        }
        return null;
    }

    // how to start it. Steam and Epic start it themselves; any other is started in DirectX 12, with the same switch Steam uses
    public static (string file, string args) Start(string w) => InSteam(w) ? ("steam://rungameid/" + Game.App, "") : EpicOf(w) is { } e ? (e.Address, "")
        : (Path.Combine(w, "wwm.exe"), "--commandline-dx12-control=1");

    // something that changes when the game is updated
    public static string Number(string w) {
        if (EpicOf(w) is { Version: not "" } e)
            return e.Version;
        try {
            return Has(w) ? File.GetLastWriteTime(Path.Combine(w, "wwm.exe")).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) : "";
        } catch (IOException) { return ""; }
    }
}
