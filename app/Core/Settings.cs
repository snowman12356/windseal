using System.Text.Json;
namespace WwmTool;

public class Settings {
    public string Win64r { get; set; } = "";
    public string ModsDir { get; set; } = "";
    public string LastBuild { get; set; } = "";

    public Dictionary<string, string> Names { get; set; } = new();

    public string TexturesDir { get; set; } = "";
    public string BackupsDir { get; set; } = "";
    public string RemovedDir { get; set; } = "";
    public string LibraryDir { get; set; } = "";
    public string LogsDir { get; set; } = "";
    public int KeepLogs { get; set; } = LogFolder.Usual;   // this many games, and this many crashes
    public string Paint { get; set; } = "";
    public string Blender { get; set; } = "";
    public string RunBefore { get; set; } = "";
    public string RunAfter { get; set; } = "";
    public List<string> Removals { get; set; } = new();
    public List<string> Order { get; set; } = new();
    public bool Warned { get; set; }
    public List<int> Columns { get; set; } = new();   // My mods: the columns from left to right, once the person has moved one

    public enum Backgrounds { Everywhere, OnlyPlay, Off }
    public string DateForm { get; set; } = "";   // one of When.Dates
    public bool TwelveHours { get; set; }
    public string FirstPage { get; set; } = "";
    public Backgrounds Pictures { get; set; }
    public bool Blinking { get; set; }   // what's picked blinks instead of getting a colour
    // the overlay: one key opens it, the other is held to use the mouse on it. "" for none
    public string OverlayKey { get; set; } = "VK_INSERT";
    public string MouseKey { get; set; } = "VK_CAPITAL";
    public int OverlayWide { get; set; }   // the size it was dragged to, as on a screen at 100%; 0 = the usual
    public int OverlayHigh { get; set; }
    public bool Minimise { get; set; }   // once the game that Windseal started is running

    string Or(string v, string d) => v == "" ? Path.Combine(Home, d) : v;
    public string Textures => Or(TexturesDir, "Textures");

    public string Backup => Or(BackupsDir, "Backups");

    public string Removed => Or(RemovedDir, "Removed mods");

    public string Logs => Or(LogsDir, "Logs");

    public string Library => Or(LibraryDir, "Library");

    public string Previews => Path.Combine(Home, "Previews");
    public static string Home = AppContext.BaseDirectory;
    static string File_ => Path.Combine(Home, "settings.json");
    public string Label(uint m) => Names.TryGetValue(m.ToString("x8"), out var n) ? n : m.ToString("x8");

    // something to tell the person about the settings that were just loaded
    public static string Trouble;
    public static bool Fresh;   // there were no settings yet: Windseal was never open here

    // another program, such as a virus scanner, may hold the file for a moment. Starting without it would lose what's in it
    static string Text() {
        for (int i = 0; ; i++)
            try {
                return File.ReadAllText(File_);
            } catch (IOException) when (i < 20) { Thread.Sleep(100); }
    }

    public static Settings Load() {
        Settings s = null;
        Trouble = null;
        Fresh = !File.Exists(File_);
        if (File.Exists(File_))
            try {
                s = JsonSerializer.Deserialize<Settings>(Text());
            } catch (JsonException e) {
                Log.Error("settings.json is damaged", e);
                SafeFile.Quietly("keep the damaged settings", () => File.Copy(File_, Path.Combine(Home, "settings (damaged).json"), true));
                Trouble = "Your settings were damaged, so Windseal starts with new ones. Names and load order are gone.\nThe old file: settings (damaged).json";
            }
        s ??= new();
        foreach (var p in typeof(Settings).GetProperties())
            if (p.CanWrite && p.PropertyType == typeof(string) && p.GetValue(s) == null)
                p.SetValue(s, "");
        s.Names ??= new();
        s.Removals ??= new();
        s.Order ??= new();
        s.Columns ??= new();
        s.Order.RemoveAll(x => x == null);
        if (!Enum.IsDefined(s.Pictures))
            s.Pictures = Backgrounds.Everywhere;
        if (s.OverlayKey != "" && !KeyNames.ForOverlay(s.OverlayKey))
            s.OverlayKey = "VK_INSERT";
        if (s.MouseKey != "" && !KeyNames.ForOverlay(s.MouseKey))
            s.MouseKey = "VK_CAPITAL";
        if (!Directory.Exists(s.Win64r))
            s.Win64r = Game.Find() ?? "";
        var m = LoaderIni.ModsDir(s.Win64r);
        if (m != null)
            s.ModsDir = m;
        Private.Now = s;
        LogFolder.Set(s);
        return s;
    }

    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, IgnoreReadOnlyProperties = true };
    static readonly object saving = new();

    public void Save() {
        lock (saving)
            SafeFile.Write(File_, JsonSerializer.Serialize(this, Readable));
    }
}
