using System.Globalization;
using System.Text.RegularExpressions;
namespace WwmTool;

// Dates and times the way the person wants to see them, set in Preferences. Logs, reports and names of files keep one fixed form
public static class When {
    public static readonly string[] Dates = { "dd/MM/yy", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "d MMM yyyy" };

    static string In(DateTime t, string form) => t.ToString(form, CultureInfo.InvariantCulture);
    public static string Day(string form, DateTime t) => In(t, Dates.Contains(form) ? form : Dates[0]);
    public static string Hour(bool twelve, DateTime t) => In(t, twelve ? "h:mm tt" : "HH:mm");

    public static string Day(Settings s, DateTime t) => Day(s.DateForm, t);
    public static string Full(Settings s, DateTime t) => Day(s, t) + " " + Hour(s.TwelveHours, t);

    // a backup's folder starts with its date; one the person renamed is shown as it is
    public static string Backup(Settings s, string folder) {
        var n = Path.GetFileName(folder);
        return Regex.Match(n, @"^(\d{4}-\d\d-\d\d \d\d\.\d\d) (.+)$") is { Success: true } m
            && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
                ? Full(s, t) + "  " + m.Groups[2].Value : n;
    }
}
