using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
namespace WwmTool;

// The loader can only guess at an .ini file saved in an old Chinese, Korean or Western text format. This works out which
// one it is and saves it as UTF-8, which every PC reads the same.
public static class IniText {
    static readonly Encoding Strict = new UTF8Encoding(false, true), Plain = new UTF8Encoding(false);
    static readonly int[] Old = { 936, 949, 932, 950, 1251, 1252 };   // Chinese, Korean, Japanese, Taiwan, Russian, Western
    static IniText() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    static Encoding Page(int n) => Encoding.GetEncoding(n, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

    static string Try(byte[] b, Encoding e) {
        try {
            return e.GetString(b);
        } catch (DecoderFallbackException) { return null; }
    }

    public static bool Good(byte[] b) => Wide(b) == null && Try(b, Strict) != null;

    // UTF-16 and UTF-32, which start with a mark. Without it, every other byte of a UTF-16 .ini is empty
    static (Encoding e, int skip)? Wide(byte[] b) {
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0 && b[3] == 0)
            return (Encoding.UTF32, 4);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
            return (Encoding.Unicode, 2);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
            return (Encoding.BigEndianUnicode, 2);
        int even = 0, odd = 0;
        for (int i = 0; i < b.Length; i++)
            if (b[i] == 0) {
                if (i % 2 == 0)
                    even++;
                else
                    odd++;
            }
        if (b.Length % 2 != 0 || Math.Max(even, odd) * 8 < b.Length || Math.Min(even, odd) * 8 > Math.Max(even, odd))
            return null;
        return (odd > even ? Encoding.Unicode : Encoding.BigEndianUnicode, 0);
    }

    // for a file of this PC's own: an old text format is then the one this PC uses, as the loader takes it too
    public static string Local(byte[] b) => Wide(b) != null || Try(b, Strict) != null ? Text(b) : Encoding.GetEncoding(0).GetString(b);
    // no longer than n, and never through the middle of an emoji; Halves takes out what someone else cut that way
    public static string Cut(string t, int n) => t.Length <= n ? t : t[..(char.IsHighSurrogate(t[n - 1]) ? n - 1 : n)];
    public static string Halves(string t) => string.Concat(t.EnumerateRunes().Where(r => r != Rune.ReplacementChar));

    // the text of a file, whatever it was saved as. have = is there a file with this name next to it?
    public static string Text(byte[] b, Func<string, bool> have = null) {
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
            b = b[3..];
        if (Wide(b) is { } w)
            return w.e.GetString(b, w.skip, b.Length - w.skip);
        if (Try(b, Strict) is { } t)
            return t;
        // the right one is the one whose picture names exist; when that says nothing, go by what the letters look like
        var by = Old.Select(n => (n, t: Try(b, Page(n)))).Where(x => x.t != null).ToList();
        int guess = Guess(b);
        if (by.Count == 0)
            return Encoding.Latin1.GetString(b);
        return by.OrderByDescending(x => have == null ? 0 : Names(x.t).Count(have)).ThenByDescending(x => x.n == guess).First().t;
    }

    public static string Read(string file) {
        return Text(File.ReadAllBytes(file), n => Beside(file, n) is { } there && File.Exists(there));
    }

    public static string[] Lines(string file) => Read(file).Replace("\r\n", "\n").Split('\n');

    static IEnumerable<string> Names(string t) =>
        Regex.Matches(t, @"(?im)^\s*filename\s*=\s*(.+?)\s*$").Select(m => m.Groups[1].Value).Where(n => n.Any(c => c > 126)).Distinct();

    static int Guess(byte[] b) {
        int pairs = 0, single = 0, hangul = 0, kana = 0;
        for (int i = 0; i < b.Length; i++) {
            if (b[i] < 0x80)
                continue;
            if (i + 1 < b.Length && b[i + 1] >= 0x80) {
                pairs++;
                if (b[i] is >= 0xB0 and <= 0xC8 && b[i + 1] >= 0xA1)
                    hangul++;
                i++;
            } else
                single++;
        }
        var jp = Try(b, Page(932));
        if (jp != null)
            kana = jp.Count(c => c is >= '\u3040' and <= '\u30FF');
        if (jp != null && kana * 4 >= jp.Count(c => c > 126) && kana > 0)
            return 932;
        if (single > pairs)
            return 1252;                       // accents stand alone between plain letters
        if (Try(b, Page(949)) != null && hangul == pairs)
            return 949;
        return 936;
    }

    public static string History(Mod m, string file) => Path.Combine(Settings.Home, "Ini history", m.Name, Path.GetRelativePath(m.Dir, file));

    public static string NewCopy(Mod m, string file) {
        var d = History(m, file);
        Directory.CreateDirectory(d);
        return Path.Combine(d, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".ini");
    }

    // before the tool changes a mod's .ini by itself: a copy goes to Ini history, unless the newest one there already is this file.
    // The load order lines don't count, since Windseal takes those out again
    public static void Keep(Mod m, string file) {
        var d = History(m, file);
        var last = Directory.Exists(d) ? Directory.GetFiles(d, "*.ini").Max(StringComparer.Ordinal) : null;
        if (last == null || Order.Strip(Read(last)) != Order.Strip(Read(file)))
            File.Copy(file, NewCopy(m, file), true);
    }

    // a file named in an .ini, or null when it's a whole path. A mod only has files next to its .ini, and just looking whether
    // \\server\file is there would already tell that server who's asking
    public static string Beside(string ini, string name) => Path.IsPathRooted(name) ? null : Path.Combine(Path.GetDirectoryName(ini), name);

    // saves a mod's .ini files as UTF-8 where they aren't, keeping the original in Ini history. Returns how many
    public static int Fix(Mod m) {
        int n = 0;
        foreach (var f in m.Inis) {
            var b = File.ReadAllBytes(f);
            if (Good(b))
                continue;
            SafeFile.Write(NewCopy(m, f), b);
            Write(f, Read(f));
            n++;
        }
        return n;
    }

    public static void Write(string file, string text) => SafeFile.Write(file, Plain.GetBytes(text));

    // Mac computers store Korean and accented letters in pieces; a mod's .ini has them whole, so the names wouldn't match
    [DllImport("normaliz", CharSet = CharSet.Unicode, SetLastError = true)] static extern int NormalizeString(int form, string s, int n, StringBuilder to, int max);

    public static string Whole(string s) {
        if (s.All(c => c < 0x300))
            return s;
        var o = new StringBuilder(s.Length * 2 + 8);
        int n = NormalizeString(1, s, s.Length, o, o.Capacity);
        return n > 0 ? o.ToString(0, n) : s;
    }

    // older zip programs store names in the maker's own Windows text format and don't say which
    public static Encoding ZipNames(string zip) {
        List<string> Leaves(Encoding e) {
            using var z = new ZipArchive(File.OpenRead(zip), ZipArchiveMode.Read, false, e);
            return z.Entries.Select(x => x.FullName).ToList();
        }
        var a = Leaves(Encoding.Latin1);
        var c = Leaves(Page(437));
        var raw = a.Zip(c).Where(x => x.First != x.Second).Select(x => Encoding.Latin1.GetBytes(x.First)).ToList();
        if (raw.Count == 0)
            return null;
        if (raw.All(r => Try(r, Strict) != null))
            return Encoding.UTF8;
        var inis = new List<byte[]>();
        using (var z = new ZipArchive(File.OpenRead(zip), ZipArchiveMode.Read, false, Encoding.Latin1))
            foreach (var x in z.Entries.Where(x => x.FullName.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && x.Length < 1 << 20).Take(40)) {
                using var s = x.Open();
                using var m = new MemoryStream();
                s.CopyTo(m);
                inis.Add(m.ToArray());
            }
        int guess = Guess(raw.Concat(inis.Where(i => !Good(i))).SelectMany(r => r.Append((byte)'\n')).ToArray());
        if (guess == 1252)
            guess = 437;
        var best = Old.Append(437)
            .Select(n => {
                var e = Page(n);
                if (raw.Any(r => Try(r, e) == null))
                    return (n,
            hit: -1);
                var have = raw.Select(r => e.GetString(r).Split('/', '\\').Last())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
                return (n,
            hit: inis.Sum(i => (Try(i, Strict) ?? Try(i, e)) is { } t ? Names(t).Count(x => have.Contains(x.Split('/', '\\').Last())) : 0));
            })
            .Where(x => x.hit >= 0).OrderByDescending(x => x.hit).ThenByDescending(x => x.n == guess).FirstOrDefault();
        return Encoding.GetEncoding(best.n == 0 ? 437 : best.n);
    }
}

// The loader's own settings file. Read in any text format, saved as UTF-8.
public static class LoaderIni {
    static readonly Regex Dir = new(@"(?m)^(\s*mods_dir\s*=\s*)([^\r\n]*)");
    static string Read(string f) => IniText.Local(File.ReadAllBytes(f));
    static string At(string w) => Path.Combine(w, "wwm_dx12.ini");

    public static string ModsDir(string w) {
        try {
            var m = Dir.Match(Read(At(w)));
            return m.Success && m.Groups[2].Value.Trim() != "" ? m.Groups[2].Value.Trim() : null;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    // one load_dll line for each DLL the loader takes into the game
    static readonly Regex Dll = new(@"(?im)^[ \t]*load_dll[ \t]*=[ \t]*([^\r\n]*)(\r?\n|\z)");

    public static List<string> Dlls(string w) {
        try {
            return Dll.Matches(Read(At(w))).Select(m => m.Groups[1].Value.Trim()).Where(x => x != "").ToList();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return new(); }
    }

    public static void SetDlls(string w, List<string> l) {
        if (!HasDir(w))
            throw new Exception("The mod loader's settings (wwm_dx12.ini) aren't in the game folder.");
        SafeFile.KeepToday(At(w), "wwm_dx12");
        IniText.Write(At(w), Dir.Replace(Dll.Replace(Read(At(w)), ""), m => m.Value + string.Concat(l.Select(x => "\r\nload_dll = " + x)), 1));
    }

    public static bool HasDir(string w) => File.Exists(At(w)) && Dir.IsMatch(Read(At(w)));

    public static void SetModsDir(string w, string d) {
        var t = Dir.Replace(Read(At(w)), m => m.Groups[1].Value + d);
        SafeFile.KeepToday(At(w), "wwm_dx12");
        IniText.Write(At(w), t);
    }
}
