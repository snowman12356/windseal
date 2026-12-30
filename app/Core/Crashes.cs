using System.Diagnostics.Eventing.Reader;
namespace WwmTool;

// What Windows wrote down about crashes of the game and of Windseal. Only which part broke and where: no folders, no names, no memory dumps,
// which can hold a login
public static class Crashes {
    static readonly string[] Ours = { "wwm.exe", "Windseal.exe" };

    // stands in the list when Windows' own one couldn't be looked through: then nothing found doesn't mean that nothing happened
    const string NotKnown = "(Windows' list of crashes ";
    public static bool Unsure(List<string> l) => l.Any(x => x.StartsWith(NotKnown));

    // of the game this loader's log is from. The loader writes a line every minute, so a crash is close to its last one
    public static List<string> Of(string log) => File.GetLastWriteTime(log) is var end && end < DateTime.Now.AddDays(-30) ? new()
        : Since(end.AddMinutes(-2), end.AddMinutes(5)).Where(x => x.Contains("wwm.exe") || x.StartsWith(NotKnown)).ToList();

    public static List<string> Since(DateTime from, DateTime? to = null) {
        var l = new List<(DateTime at, string text)>();
        var ms = Math.Max(1000, (long)(DateTime.Now - from).TotalMilliseconds);
        string When(string who) => "*[System[" + who + " and TimeCreated[timediff(@SystemTime) <= " + ms + "]]]";
        bool all = true;
        var t = Task.Run(() => {
            Read("Application", When("Provider[@Name='Application Error' or @Name='Application Hang' or @Name='.NET Runtime']"), e => {
                var p = e.Properties.Select(x => x.Value?.ToString() ?? "").ToList();
                string P(int i) => i < p.Count ? p[i] : "";
                if (e.ProviderName == ".NET Runtime") {
                    if (P(0).Contains("Application: Windseal.exe"))
                        return string.Join(" / ", P(0).Split('\n').Select(x => x.Trim()).Where(x => x != "").Take(14));
                    return null;
                }
                if (!Ours.Contains(P(0), StringComparer.OrdinalIgnoreCase))
                    return null;
                if (e.ProviderName == "Application Hang")
                    return P(0) + " stopped answering and was closed";
                // in the same form as in the loader's log, so that tests\where.py reads it
                return P(0) + " " + P(1) + " crashed in " + P(3) + " " + P(4) + ", code " + P(6) + ", at " + P(3) + "+0x" + P(7).Replace("0x", "").TrimStart('0').ToLowerInvariant();
            });
            // the graphics driver starting over takes the game with it
            Read("System", When("Provider[@Name='Display'] and EventID=4101"), _ => "the graphics driver stopped answering and was started again");
            Read("System", When("Provider[@Name='nvlddmkm' or @Name='amdkmdag' or @Name='amduw23g' or @Name='igfx'] and Level<=2"), e => "the graphics driver reported an error (" + e.ProviderName + " " + e.Id + ")");
        });
        if (!t.Wait(8000))
            return new() { NotKnown + "took too long to look through)" };
        return l.Where(x => to == null || x.at <= to).OrderByDescending(x => x.at).GroupBy(x => x.text).Take(20)
            .Select(g => g.First().at.ToString("yyyy-MM-dd HH:mm:ss") + "  " + g.Key + (g.Count() > 1 ? "  (" + g.Count() + " times)" : "")).Concat(all ? Array.Empty<string>() : new[] { NotKnown + "couldn't be read)" }).ToList();

        void Read(string log, string query, Func<EventRecord, string> say) {
            try {
                using var r = new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true });
                for (int i = 0; i < 300 && r.ReadEvent() is { } e; i++)
                    using (e)
                        if (say(e) is { } x)
                            l.Add((e.TimeCreated ?? DateTime.MinValue, Private.Mask(x)));
            } catch (Exception e) when (e is EventLogException or UnauthorizedAccessException or InvalidOperationException) {
                all = false;
                Log.Once("Couldn't read Windows' list of crashes", e);
            }
        }
    }
}
