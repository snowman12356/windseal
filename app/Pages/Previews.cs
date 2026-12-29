namespace WwmTool;

// The small pictures in the list of step 1: a few at a time, the ones you can see first, and kept for next time
public sealed class Previews : Part {
    public Previews(MainForm m) : base(m) { }

    public readonly Dictionary<uint, Bitmap> thumbs = new();
    readonly Dictionary<uint, DateTime> asked = new();

    // small pictures: ask for the lines you can see first, a few at a time, and keep them for next time
    static string PrevIn(Settings s) => Path.Combine(s.Win64r, "wwm_dx12", "previews");

    public void Pictures(List<uint> want) {
        try {
            if (Directory.Exists(PrevIn(s)))
                foreach (var f in Directory.GetFiles(PrevIn(s), "*.wwmtex")) {
                    if (uint.TryParse(Path.GetFileNameWithoutExtension(f), System.Globalization.NumberStyles.HexNumber, null, out var i) && TextureFile.Small(f) is { } b) {
                        thumbs[i] = b;
                        Directory.CreateDirectory(s.Previews);
                        b.Save(Path.Combine(s.Previews, i.ToString("x8") + ".png"));
                    }
                    File.Delete(f);
                }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Once("Couldn't fetch the small pictures", e); }
        var ask = new HashSet<uint>();
        foreach (var i in want) {
            if (thumbs.ContainsKey(i))
                continue;
            if (!asked.TryGetValue(i, out var t)) {
                var p = Path.Combine(s.Previews, i.ToString("x8") + ".png");
                asked[i] = DateTime.Now;
                if (File.Exists(p)) {
                    try {
                        thumbs[i] = TextureFile.Open(p);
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
