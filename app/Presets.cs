using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// One setting a mod cycles through with a key: [KeyName] type = cycle, $var = 1, 2, 3
public record Choice(string Title, string Key, string UserName, string Default, string[] Values);

// The buttons do what the mod's own keys do. The value goes in d3dx_user.ini, where the loader
// keeps it, and a reload makes a running game take it. The game is never sent a key press.
public static class Presets {
    static string UserFile(Settings s) => Path.Combine(s.ModsDir, "d3dx_user.ini");

    // how the loader names a file's settings. It never loads a DISABLED_ folder, so what counts is the name without it
    static string Key(Settings s, string path) =>
        "$\\" + string.Join("\\", Path.GetRelativePath(s.ModsDir, path).Split('\\').Select(Mods.Bare)).ToLowerInvariant() + "\\";

    // a renamed or regrouped mod keeps the choices made for it
    public static void Moved(Settings s, string from, string to) {
        try {
            string a = Key(s, from), b = Key(s, to);
            var file = UserFile(s);
            if (a == b || !File.Exists(file))
                return;
            var lines = File.ReadAllLines(file);
            bool Under(string l, string k) => l.TrimStart().StartsWith(k, StringComparison.OrdinalIgnoreCase);
            if (!lines.Any(l => Under(l, a)))
                return;
            File.WriteAllText(file, string.Join("\r\n", lines.Where(l => !Under(l, b)).Select(l => Under(l, a) ? b + l.TrimStart()[a.Length..] : l)) + "\r\n",
                new UTF8Encoding(false));
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the move itself worked; the presets go back to their defaults
    }

    public static List<Choice> Read(Settings s, Mod m) {
        var list = new List<Choice>();
        foreach (var file in m.Inis) {
            var lines = IniText.Lines(file).Select(x => x.Trim()).ToArray();
            var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines) {
                var d = Regex.Match(l, @"^global\s+persist\s+\$([^\s=]+)\s*(?:=\s*(\S+))?", RegexOptions.IgnoreCase);
                if (d.Success)
                    saved[d.Groups[1].Value] = d.Groups[2].Success ? d.Groups[2].Value : "0";
            }
            var own = lines.TakeWhile(l => !l.StartsWith('[')).Select(l => Regex.Match(l, @"^namespace\s*=\s*(.+)$", RegexOptions.IgnoreCase))
                .FirstOrDefault(x => x.Success);
            var prefix = own != null ? "$\\" + own.Groups[1].Value.Trim().ToLowerInvariant() + "\\" : Key(s, file);
            string section = null, key = "";
            var type = "";
            var vars = new List<(string name, string[] values)>();
            void End() {
                if (section != null && type == "cycle")
                    foreach (var (name, values) in vars)
                        if (saved.TryGetValue(name, out var def) && values.Length > 1)
                            list.Add(new Choice(Title(section, m.Name, name), Nice(key), prefix + name.ToLowerInvariant(), def, values));
                section = null;
                key = "";
                type = "";
                vars.Clear();
            }
            foreach (var l in lines) {
                if (l.StartsWith('[')) {
                    End();
                    if (l.StartsWith("[Key", StringComparison.OrdinalIgnoreCase))
                        section = l.Trim('[', ']')[3..];
                    continue;
                }
                if (section == null || l.StartsWith(';'))
                    continue;
                var at = l.IndexOf('=');
                if (at < 0)
                    continue;
                var left = l[..at].Trim();
                var right = l[(at + 1)..].Trim();
                if (left.Equals("key", StringComparison.OrdinalIgnoreCase)) {
                    if (key == "")
                        key = right;
                } else if (left.Equals("type", StringComparison.OrdinalIgnoreCase))
                    type = right.ToLowerInvariant();
                else if (left.StartsWith('$'))
                    vars.Add((left[1..], right.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
            }
            End();
        }
        return list;
    }

    internal static string Title(string section, string mod, string name) {
        var t = section;
        if (t.StartsWith(mod, StringComparison.OrdinalIgnoreCase))
            t = t[mod.Length..].TrimStart('_', ' ');
        if (t.Length == 0)
            t = name;
        return Regex.Replace(t.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ");
    }

    static string Nice(string key) =>
        Regex.Replace(Regex.Replace(key, @"\bno_\w+\s*", ""), @"\s+", " ").Trim().Replace("VK_OEM_5", "\\").Replace("alt ", "Alt+").Replace("ctrl ", "Ctrl+")
            .Replace("shift ", "Shift+");

    static bool Same(string a, string b) =>
        a == b || double.TryParse(a, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, CultureInfo.InvariantCulture, out var y) && x == y;

    // the mod's own name comes first in a line and may have an = in it, so the last one counts
    public static string Current(Settings s, Choice c) {
        if (File.Exists(UserFile(s)))
            foreach (var l in File.ReadLines(UserFile(s))) {
                var at = l.LastIndexOf('=');
                if (at > 0 && l[..at].Trim().Equals(c.UserName, StringComparison.OrdinalIgnoreCase))
                    return l[(at + 1)..].Trim();
            }
        return c.Default;
    }

    public static bool Is(Settings s, Choice c, string value) => Same(Current(s, c), value);

    // only this one line changes; the first change of a day keeps a copy of the file as it was
    public static void Set(Settings s, Choice c, string value) {
        Mods.Ready();
        var file = UserFile(s);
        var lines = File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
        if (File.Exists(file)) {
            var copy = Path.Combine(Settings.Home, "Ini history", "d3dx_user " + DateTime.Now.ToString("yyyy-MM-dd") + ".ini");
            if (!File.Exists(copy)) {
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.Copy(file, copy);
            }
        }
        var line = c.UserName + " = " + value;
        int i = lines.FindIndex(l => l.LastIndexOf('=') > 0 && l[..l.LastIndexOf('=')].Trim().Equals(c.UserName, StringComparison.OrdinalIgnoreCase));
        if (i >= 0)
            lines[i] = line;
        else {
            int head = lines.FindIndex(l => l.Trim().Equals("[Constants]", StringComparison.OrdinalIgnoreCase));
            if (head < 0) {
                lines.Add("[Constants]");
                head = lines.Count - 1;
            }
            lines.Insert(head + 1, line);
        }
        File.WriteAllText(file, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
    }
}

public class PresetWindow : Form {
    public PresetWindow(Settings s, Mod m, Func<Task<bool>> reload) {
        var choices = Presets.Read(s, m);
        if (choices.Count == 0)
            throw new Exception(m.Name + " has no presets.");
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Presets of " + m.Name;
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MaximizeBox = MinimizeBox = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        FormBorderStyle = FormBorderStyle.FixedDialog;
        var rows = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            Padding = new(16, 12, 16, 8)
        };
        var info = Ui.Txt(m.On ? "" : "Mod is off", true);
        info.MaximumSize = new(LogicalToDeviceUnits(520), 0);
        info.Margin = new(0, 12, 0, 0);
        foreach (var c in choices) {
            var title = Ui.Txt(c.Title + (c.Key == "" ? "" : "   (" + c.Key + ")"), false, 11f, true);
            title.Margin = new(0, 8, 0, 4);
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new(0), MaximumSize = new(LogicalToDeviceUnits(520), 0) };
            var values = c.Values.OrderBy(v => double.TryParse(v, CultureInfo.InvariantCulture, out var n) ? n : 0).ToArray();
            bool toggle = values.SequenceEqual(new[] { "0", "1" });
            var buttons = new List<(AntdUI.Button button, string value)>();
            void Mark() {
                foreach (var (b, v) in buttons)
                    Ui.Primary(b, Presets.Is(s, c, v));
            }
            foreach (var v in values) {
                var value = v;
                var b = Ui.Btn(toggle ? value == "1" ? "On" : "Off" : value, async (_, _) => {
                    try {
                        Presets.Set(s, c, value);
                        Mark();
                        bool live = await reload();
                        info.Text = live ? "Switched in the game" : Game.Running ? "Saved. Restart the game to see it." : "Saved";
                    } catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
                });
                buttons.Add((b, value));
                bar.Controls.Add(b);
            }
            Mark();
            rows.Controls.Add(title);
            rows.Controls.Add(bar);
        }
        rows.Controls.Add(info);
        Controls.Add(rows);
        ClientSize = new(LogicalToDeviceUnits(560), Math.Min(LogicalToDeviceUnits(96 + 78 * choices.Count), Screen.PrimaryScreen.WorkingArea.Height - 80));
    }
}
