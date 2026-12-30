namespace WwmTool;

// The small pictures in the list of step 1: a few at a time, the ones you can see first, and kept for next time
public sealed class Previews : Part {
    public Previews(MainForm m) : base(m) { }

    public readonly Dictionary<uint, Bitmap> thumbs = new();
    readonly Dictionary<uint, DateTime> asked = new();
    readonly Dictionary<uint, string> looks = new();

    void Keep(uint i, Bitmap b) {
        thumbs[i] = b;
        looks[i] = TextureFile.Look(b);
    }

    // the ones of a list that have the very same picture as one of these
    public List<uint> Same(List<uint> these, IEnumerable<uint> of) {
        var want = these.Select(looks.GetValueOrDefault).Where(x => x != null).ToHashSet();
        return want.Count == 0 ? new() : of.Where(i => looks.GetValueOrDefault(i) is { } x && want.Contains(x) && !these.Contains(i)).ToList();
    }

    // the same among everything that was ever seen
    public List<uint> Same(List<uint> these) => Same(these, looks.Keys);

    Task old;

    // the small pictures of earlier times, once. What they look like is enough, so they aren't kept in memory
    public Task Earlier() => old ??= ReadEarlier();

    async Task ReadEarlier() {
        var dir = s.Previews;
        var have = looks.Keys.ToHashSet();
        var l = await Task.Run(() => {
            var r = new List<(uint, string)>();
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*.png"))
                    try {
                        if (!uint.TryParse(Path.GetFileNameWithoutExtension(f), System.Globalization.NumberStyles.HexNumber, null, out var i) || have.Contains(i))
                            continue;
                        using var b = TextureFile.Open(f);
                        r.Add((i, TextureFile.Look(b)));
                    } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException) { Log.Once("Couldn't open " + f, e); }
            return r;
        });
        foreach (var (i, x) in l)
            looks.TryAdd(i, x);
    }

    public bool SameLook(uint a, uint b) => looks.GetValueOrDefault(a) is { } x && x == looks.GetValueOrDefault(b);

    // small pictures: ask for the lines you can see first, a few at a time, and keep them for next time
    static string PrevIn(Settings s) => Path.Combine(s.Win64r, "wwm_dx12", "previews");

    // rest: the lines out of view, a few each time, so that same pictures are found there too
    public void Pictures(List<uint> want, IEnumerable<uint> rest = null) {
        try {
            if (Directory.Exists(PrevIn(s)))
                foreach (var f in Directory.GetFiles(PrevIn(s), "*.wwmtex")) {
                    if (uint.TryParse(Path.GetFileNameWithoutExtension(f), System.Globalization.NumberStyles.HexNumber, null, out var i) && TextureFile.Small(f) is { } b) {
                        Keep(i, b);
                        Directory.CreateDirectory(s.Previews);
                        b.Save(Path.Combine(s.Previews, i.ToString("x8") + ".png"));
                    }
                    File.Delete(f);
                }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Once("Couldn't fetch the small pictures", e); }
        var ask = new HashSet<uint>();
        foreach (var i in want.Concat((rest ?? []).Where(i => !thumbs.ContainsKey(i) && !asked.ContainsKey(i)).Take(20)).ToList()) {
            if (thumbs.ContainsKey(i))
                continue;
            if (!asked.TryGetValue(i, out var t)) {
                var p = Path.Combine(s.Previews, i.ToString("x8") + ".png");
                asked[i] = DateTime.Now;
                if (File.Exists(p)) {
                    try {
                        Keep(i, TextureFile.Open(p));
                        continue;
                    } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException) { Log.Once("Couldn't open " + p, e); }
                }
            } else if ((DateTime.Now - t).TotalSeconds > 6) {
                if ((DateTime.Now - t).TotalSeconds < 60)
                    continue;
                asked[i] = DateTime.Now;
            }
            if (ask.Count < 40)
                ask.Add(i);
        }
        if (!Live.Busy)
            hunter.Want(ask);
    }
}
