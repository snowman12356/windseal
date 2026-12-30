using System.IO.MemoryMappedFiles;
using System.Text;
namespace WwmTool;

// Where things are in the memory shared with the loader, by the names they have in its hunt.h (Hunt and HuntRow). A test compares the two
public static class Wire {
    public const uint Hello = 0x544E5548;
    public const int Magic = 0, Version = 4, On = 8, AppTick = 12, AddTick = 16, Frame = 20, Rows = 24, Full = 28, ExpSeq = 32, ExpIb = 36, ExpDone = 40, ExpFiles = 44, ExpDir = 48,
        ReloadSeq = 568, ReloadDone = 572, Freeze = 576, Look = 580, App = 584, Key = 588, Pressed = 596, Down = 604, Front = 608, NoHide = 612, Row = 632;
    public const int RowUsed = 0, RowIb = 4, RowKnown = 8, RowCount = 12, RowPs = 24, RowFrame = 40, RowFlag = 44, RowSize = 48, MostRows = 8192;
    // the bits of a row's flag. Above them is the colour
    public const uint Marked = 1, Picture = 2, Together = 4;
    public const int ColourAt = 3;
}

public class Row {
    public int I;
    public uint Ib, Known, Count, Frame, Flag;
    public ulong Ps;
}

public class Mesh {
    public uint Ib;
    public bool Known;
    public uint Indices;
    public List<Row> Rows = new();
    public string Id => Ib.ToString("x8");
}

public sealed class Hunter : IDisposable {
    const int H = Wire.Row, R = Wire.RowSize, N = Wire.MostRows;
    readonly MemoryMappedFile f;
    readonly MemoryMappedViewAccessor v;
    readonly System.Threading.Timer beat;
    volatile bool on;
    readonly string name;
    MemoryMappedFile hf;
    MemoryMappedViewAccessor hv;

    public Hunter(string name = null) {
        name ??= Environment.GetEnvironmentVariable("WWMTOOL_TEST_MEMORY") ?? @"Local\WwmHuntV1";
        this.name = name;
        f = MemoryMappedFile.CreateOrOpen(name, H + R * N);
        v = f.CreateViewAccessor();
        beat = new(_ => { if (on) v.Write(Wire.AppTick, (uint)Environment.TickCount); }, null, 0, 250);
    }

    uint G(int o) => v.ReadUInt32(o);
    public bool Connected => G(Wire.Magic) == Wire.Hello && unchecked((uint)Environment.TickCount - G(Wire.AddTick)) < 3000;

    public bool Full => G(Wire.Full) > 0;
    public uint Speaks => G(Wire.Version);   // which version of this shared memory the loader knows

    public bool CanReload => Connected && Speaks >= 2;
    public bool CanPreview => Connected && Speaks >= 4;

    public void Want(HashSet<uint> ids) {
        if (!CanPreview)
            return;
        SetFlags(r => (r.Flag & ~Wire.Picture) | (ids.Contains(r.Ib) && r.Ps != 0 ? Wire.Picture : 0u));
    }

    public const int ReloadWait = 5000;   // ms. The game answers once it has read its mods, with the next picture it draws

    // true: the mods were read again. false: not in that time, such as while the game is minimised; it still does it then
    public async Task<bool> Reload() {
        if (!CanReload)
            return false;
        uint q = G(Wire.ReloadSeq) + 1;
        v.Write(Wire.ReloadSeq, q);
        for (int i = 0; i < ReloadWait / 50; i++) {
            await Task.Delay(50);
            if (unchecked((int)(G(Wire.ReloadDone) - q)) >= 0)   // several requests at once are answered together, with the newest number
                return true;
        }
        Log.Problem("The game didn't answer a reload within " + ReloadWait / 1000 + " s (asked for " + q + ", done " + G(Wire.ReloadDone) + ", " + (Connected ? "still connected" : "not connected any more") + ")");
        return false;
    }

    public void Start() {
        v.Write(Wire.On, 0u);
        Thread.Sleep(120);
        var z = new byte[R * N];
        v.WriteArray(H, z, 0, z.Length);
        v.Write(Wire.Rows, 0u);
        v.Write(Wire.Full, 0u);
        v.Write(Wire.Freeze, 0u);
        v.Write(Wire.AppTick, (uint)Environment.TickCount);
        on = true;
        v.Write(Wire.On, 1u);
    }

    public void Stop() {
        Blink(_ => false);
        Frozen = false;
        on = false;
        v.Write(Wire.On, 0u);
    }

    public List<Row> Rows() {
        var b = new byte[R * N];
        v.ReadArray(H, b, 0, b.Length);
        var l = new List<Row>();
        for (int i = 0; i < N; i++) {
            var s = b.AsSpan(i * R, R);
            if (BitConverter.ToInt32(s[Wire.RowUsed..]) != 2)
                continue;
            l.Add(new Row {
                I = i, Ib = BitConverter.ToUInt32(s[Wire.RowIb..]), Known = BitConverter.ToUInt32(s[Wire.RowKnown..]), Count = BitConverter.ToUInt32(s[Wire.RowCount..]),
                Ps = BitConverter.ToUInt64(s[Wire.RowPs..]), Frame = BitConverter.ToUInt32(s[Wire.RowFrame..]), Flag = BitConverter.ToUInt32(s[Wire.RowFlag..])
            });
        }
        return l;
    }

    public uint Frame => G(Wire.Frame);

    public List<Mesh> Meshes(bool nowOnly) {
        uint fr = Frame;
        return Rows().Where(r => !nowOnly || unchecked((int)(fr - r.Frame)) < 30)   // below 0: drawn since the line above
            .GroupBy(r => r.Ib)
            .Select(g => new Mesh { Ib = g.Key, Known = g.Any(r => r.Known != 0), Indices = g.Max(r => r.Count), Rows = g.ToList() }).ToList();
    }

    void SetFlags(Func<Row, uint> flag) {
        foreach (var r in Rows()) {
            uint w = flag(r);
            if (w != r.Flag)
                v.Write(H + R * r.I + Wire.RowFlag, w);
        }
    }

    // what's marked gets a steady colour in the game. An older loader, or one that finds no place for a colour, makes it blink
    public enum Colour { Yellow, Pink, Green, Orange, Blue, Purple }   // the loader's numbers
    public Func<uint, Colour> Paint = _ => Colour.Yellow;
    public Func<bool> Plain = () => false;   // true = blink all the same
    public bool CanColour => Connected && Speaks >= 9;
    public bool InColour => CanColour && !Plain();

    // the overlay's keys: the loader sees them in the game, where Windows keeps them from Windseal
    public bool CanKeys => Connected && Speaks >= 10;
    public void Watch(Keys open, Keys mouse) {
        foreach (var (o, x) in new[] { (Wire.App, (uint)Environment.ProcessId), (Wire.Key, (uint)open), (Wire.Key + 4, (uint)mouse) })
            if (G(o) != x)
                v.Write(o, x);
    }
    public int Presses(int key) => v.ReadInt32(Wire.Pressed + 4 * key);
    public bool Held(int key) => (G(Wire.Down) >> key & 1) != 0;
    public void ToFront(nint window) => v.Write(Wire.Front, (int)window);

    public void Blink(Func<uint, bool> pick) {
        uint look = InColour ? 1u : 0u;
        if (G(Wire.Look) != look && Speaks >= 9)
            v.Write(Wire.Look, look);
        SetFlags(r => (pick(r.Ib) ? Wire.Marked | (uint)Paint(r.Ib) << Wire.ColourAt : 0u) | (r.Flag & (Wire.Picture | Wire.Together)));
    }

    // two things to ask for instead of one mesh: who wears what, and all the meshes marked with Together
    public const uint Who = 1, Many = 2;
    public bool CanPeople => Connected && Speaks >= 6;
    public void Together(HashSet<uint> ids) => SetFlags(r => (r.Flag & ~Wire.Together) | (ids.Contains(r.Ib) ? Wire.Together : 0u));

    // holds the picture still; the game itself goes on. The loader lets go by itself when Windseal is gone
    public bool CanFreeze => Connected && Speaks >= 7;
    // what's marked blinks in the frozen picture too
    public bool BlinksFrozen => Connected && Speaks >= 8;
    public bool OnScreen(HashSet<uint> ids) => Meshes(true).Any(m => ids.Contains(m.Ib));
    public bool Frozen {
        get => CanFreeze && on && G(Wire.Freeze) != 0;
        set => v.Write(Wire.Freeze, value ? 1u : 0u);
    }

    // hidden for now: the loader keeps this list, so it outlives Windseal, and empties it when the game starts
    public const int MaxHidden = 256;
    public bool CanHide => Connected && Speaks >= 7 && G(Wire.NoHide) == 0 && HiddenList();

    bool HiddenList() {
        if (hv != null)
            return true;
        try {
            hf = MemoryMappedFile.OpenExisting(name + "-hidden");
            hv = hf.CreateViewAccessor();
            return true;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            Log.Once("The list of hidden things can't be opened", e);
            hf?.Dispose();
            hf = null;
            return false;
        }
    }

    public List<uint> Hidden {
        get {
            if (!CanHide)
                return new();
            var l = new uint[Math.Clamp(hv.ReadInt32(0), 0, MaxHidden)];
            hv.ReadArray(8, l, 0, l.Length);
            return l.ToList();
        }
    }

    // false when the game isn't there or the list is full
    public bool Hide(IEnumerable<uint> ids, bool hide) {
        if (!CanHide)
            return false;
        var l = (hide ? Hidden.Union(ids) : Hidden.Except(ids)).ToArray();
        if (l.Length > MaxHidden)
            return false;
        hv.WriteArray(8, l, 0, l.Length);
        hv.Write(0, l.Length);
        return true;
    }

    // any program can write in the shared memory, so where it says things are saved only counts when it's the loader's own folder, in a game folder of this PC
    internal static bool Right(string from) => from.EndsWith(@"\wwm_dx12\export", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(from) && !Mods.Elsewhere(from)
        && !from.Contains("..") && File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(from)), "wwm.exe"));

    // in a game folder that's protected, Windseal may read but not delete. The loader empties it before the next one
    static void Fetch(string from, string to) {
        if (!Directory.Exists(from))
            return;
        foreach (var f in Directory.GetFiles(from).Where(f => Path.GetExtension(f) is ".wwmtex" or ".wwmmesh" || Path.GetFileName(f) == "who.bin")) {
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            SafeFile.Quietly("clear " + f, () => File.Delete(f));
        }
    }

    public async Task<int> Export(uint ib, string dir) {
        Directory.CreateDirectory(dir);
        var b = new byte[520];
        // the game has more rights than other programs, so since loader 0.19 nobody can tell it where to write: it has a folder of its own, and what's in there is fetched
        bool own = Speaks >= 11;
        if (!own) {
            if (dir.Length > 259)
                throw new UserError("The path of the Textures or Library folder is too long for the game. Pick a shorter one in Tools.");
            Encoding.Unicode.GetBytes(dir).CopyTo(b, 0);
            v.WriteArray(Wire.ExpDir, b, 0, b.Length);
        }
        v.Write(Wire.ExpIb, ib);
        uint s = G(Wire.ExpSeq) + 1;
        v.Write(Wire.ExpSeq, s);
        var what = ib == Who ? "who wears what" : ib == Many ? "several shapes" : ib.ToString("x8");
        var time = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 600; i++) {
            await Task.Delay(100);
            if (G(Wire.ExpDone) == s) {
                int n = (int)G(Wire.ExpFiles);
                if (own) {
                    v.ReadArray(Wire.ExpDir, b, 0, b.Length);
                    var from = Encoding.Unicode.GetString(b).Split('\0')[0];
                    if (!Right(from)) {
                        Log.Problem("Reading " + what + ": the folder it was saved in isn't the mod loader's, so nothing was fetched");
                        return -1;
                    }
                    await Task.Run(() => Fetch(from, dir));
                }
                Log.Write("read " + what + ": " + n + " in " + time.ElapsedMilliseconds + " ms");
                return n;
            }
            if (!Connected || !on) {
                Log.Problem("Reading " + what + " stopped after " + time.ElapsedMilliseconds + " ms: " + (on ? "the connection to the game was lost" : "finding was switched off"));
                return -1;
            }
        }
        Log.Problem("Reading " + what + " got no answer in a minute, though the loader is there. Its log says what it was doing");
        return -1;
    }

    public void Dispose() {
        try {
            Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        beat.Dispose();
        v.Dispose();
        f.Dispose();
        hv?.Dispose();
        hf?.Dispose();
    }
}

// "Is it blinking?" – halves the candidates each time
public class Finder {
    public List<uint> Left;
    List<uint> half;

    public Finder(IEnumerable<uint> all) {
        Left = all.Distinct().ToList();
        Next();
    }

    public IReadOnlyList<uint> Half => half;
    public bool Done => Left.Count <= 1;

    void Next() => half = Left.Take((Left.Count + 1) / 2).ToList();

    public void Answer(bool yes) {
        var h = half.ToHashSet();
        Left = yes ? half : Left.Where(x => !h.Contains(x)).ToList();
        Next();
    }

    public int StepsLeft => (int)Math.Ceiling(Math.Log2(Math.Max(1, Left.Count)));
}
