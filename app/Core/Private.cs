using System.Text.RegularExpressions;
namespace WwmTool;

// People send their logs along when something is wrong, so nothing in them may say who they are or where they keep things. Everything that's
// written to a log or a report goes through Mask. Of a path only Windseal's own part stays: <mods>\Mods\Coat\a.dds, <elsewhere>\*.png
public static class Private {
    public static Settings Now;   // for the folders that are in use

    static readonly string[] Common = { "user", "users", "admin", "administrator", "owner", "player", "gamer", "guest", "test", "windows", "game", "public", "default", "mods", "steam", "windseal", "desktop", "laptop" };
    // files whose name says something about a problem; any other name may be the person's own
    static readonly string[] Telling = { ".dll", ".exe", ".ini", ".dds", ".log", ".hlsl", ".dxil", ".json", ".vdf", ".acf", ".item", ".off", ".py", ".cs" };

    static readonly List<(Regex, string)> names = Names();
    static readonly Regex Path_ = new(@"(?<![A-Za-z0-9])(?:[A-Za-z]:[\\/]+|\\\\(?=[A-Za-z0-9?.]))(?:(?!(?<![A-Za-z0-9])[A-Za-z]:[\\/])[^\\/:*?""<>|\r\n])*(?:[\\/]+(?:(?!(?<![A-Za-z0-9])[A-Za-z]:[\\/])[^\\/:*?""<>|\r\n])*)*");
    static readonly Regex File_ = new(@"^(.*?)(\.[A-Za-z0-9]{1,6})(?=$|[\s'"",;:)\]]|\.(?![A-Za-z0-9]))(.*)$", RegexOptions.Singleline);
    static readonly Regex Mail = new(@"[\w.+-]+@[\w-]+(\.[\w-]+)+");
    static readonly Regex Numbers = new(@"(?<!\d)7656119\d{10}(?!\d)");   // Steam accounts

    static List<(Regex, string)> Names() {
        var l = new List<(Regex, string)>();
        void Add(string n, string to) {
            if (n is { Length: > 2 } && !Common.Contains(n, StringComparer.OrdinalIgnoreCase))
                l.Add((new Regex(@"(?<![\w])" + Regex.Escape(n) + @"(?![\w])", RegexOptions.IgnoreCase), to));
        }
        Add(Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "<user>");
        Add(Environment.UserName, "<user>");
        Add(Environment.MachineName, "<pc>");
        Add(Environment.UserDomainName, "<pc>");
        return l;
    }

    public static string Mask(string t) {
        if (string.IsNullOrEmpty(t))
            return t ?? "";
        t = t.Replace(@"\\?\", "");
        var s = Now;
        // the longest first: one of them may be inside another
        foreach (var (dir, to) in new[] { (s?.Win64r, "<game>"), (s?.ModsDir, "<mods>"), (s?.LogsDir, "<logs>"), (Settings.Home, "<windseal>") }
            .Where(x => x.Item1?.TrimEnd('\\').Length > 3).OrderByDescending(x => x.Item1.Length))
            t = Regex.Replace(t, Regex.Escape(dir.TrimEnd('\\')) + @"(?![\w])", to.Replace("$", "$$"), RegexOptions.IgnoreCase);
        t = Path_.Replace(t, m => Elsewhere(m.Value));
        t = Mail.Replace(t, "<email>");
        t = Numbers.Replace(t, "<account>");
        foreach (var (r, to) in names)
            t = r.Replace(t, to);
        return t;
    }

    static string Elsewhere(string p) {
        var last = p[(p.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        if (last.Trim() == "")
            return "<elsewhere>\\" + last;
        var f = File_.Match(last);
        if (!f.Success)   // a folder, and maybe the rest of a sentence. What comes after a closing ' stays; else it can't be told apart, and goes
            return "<elsewhere>\\*" + Regex.Match(last, @"'(?=$|[\s.,;:)]).*$", RegexOptions.Singleline).Value;
        bool tells = Telling.Contains(f.Groups[2].Value, StringComparer.OrdinalIgnoreCase);
        return "<elsewhere>\\" + (tells ? f.Groups[1].Value : "*") + f.Groups[2].Value + f.Groups[3].Value;
    }
}
