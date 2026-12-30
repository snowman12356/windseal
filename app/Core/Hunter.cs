using System.IO.MemoryMappedFiles;
using System.Text;
namespace WwmTool;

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
    const int H = 632, R = 48, N = 8192;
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
        beat = new(_ => { if (on) v.Write(12, (uint)Environment.TickCount); }, null, 0, 250);
    }

    uint G(int o) => v.ReadUInt32(o);
    public bool Connected => G(0) == 0x544E5548 && unchecked((uint)Environment.TickCount - G(16)) < 3000;

    public bool Full => G(28) > 0;
    public uint Speaks => G(4);   // which version of this shared memory the loader knows

    public bool CanReload => Connected && G(4) >= 2;
    public bool CanPreview => Connected && G(4) >= 4;

    public void Want(HashSet<uint> ids) {
        if (!CanPreview)
            return;
        SetFlags(r => (r.Flag & 61) | (ids.Contains(r.Ib) && r.Ps != 0 ? 2u : 0u));
    }

    public async Task<bool> Reload() {
        if (!CanReload)
            return false;
        uint q = G(568) + 1;
        v.Write(568, q);
        for (int i = 0; i < 40; i++) {
            await Task.Delay(50);
            if (unchecked((int)(G(572) - q)) >= 0)   // several requests at once are answered together, with the newest number
                return true;
        }
        Log.Problem("The game didn't answer a reload within 2 s (asked for " + q + ", done " + G(572) + ", " + (Connected ? "still connected" : "not connected any more") + ")");
        return false;
    }

    public void Start() {
        v.Write(8, 0u);
        Thread.Sleep(120);
        var z = new byte[R * N];
        v.WriteArray(H, z, 0, z.Length);
        v.Write(24, 0u);
        v.Write(28, 0u);
        v.Write(576, 0u);
        v.Write(12, (uint)Environment.TickCount);
        on = true;
        v.Write(8, 1u);
    }

    public void Stop() {
        Blink(_ => false);
        Frozen = false;
        on = false;
        v.Write(8, 0u);
    }

    public List<Row> Rows() {
        var b = new byte[R * N];
        v.ReadArray(H, b, 0, b.Length);
        var l = new List<Row>();
        for (int i = 0; i < N; i++) {
            var s = b.AsSpan(i * R, R);
            if (BitConverter.ToInt32(s) != 2)
                continue;
            l.Add(new Row {
                I = i, Ib = BitConverter.ToUInt32(s[4..]), Known = BitConverter.ToUInt32(s[8..]), Count = BitConverter.ToUInt32(s[12..]),
                Ps = BitConverter.ToUInt64(s[24..]), Frame = BitConverter.ToUInt32(s[40..]), Flag = BitConverter.ToUInt32(s[44..])
            });
        }
        return l;
    }

    public uint Frame => G(20);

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
                v.Write(H + R * r.I + 44, w);
        }
    }

    // what's marked gets a steady colour in the game. An older loader, or one that finds no place for a colour, makes it blink
    public enum Colour { Yellow, Pink, Green, Orange, Blue, Purple }   // the loader's numbers
    public Func<uint, Colour> Paint = _ => Colour.Yellow;
    public Func<bool> Plain = () => false;   // true = blink all the same
    public bool CanColour => Connected && G(4) >= 9;
    public bool InColour => CanColour && !Plain();

    // the overlay's keys: the loader sees them in the game, where Windows keeps them from Windseal
    public bool CanKeys => Connected && G(4) >= 10;
    public void Watch(Keys open, Keys mouse) {
        foreach (var (o, x) in new[] { (584, (uint)Environment.ProcessId), (588, (uint)open), (592, (uint)mouse) })
            if (G(o) != x)
                v.Write(o, x);
    }
    public int Presses(int key) => v.ReadInt32(596 + 4 * key);
    public bool Held(int key) => (G(604) >> key & 1) != 0;
    public void ToFront(nint window) => v.Write(608, (int)window);

    public void Blink(Func<uint, bool> pick) {
        uint look = InColour ? 1u : 0u;
        if (G(580) != look && G(4) >= 9)
            v.Write(580, look);
        SetFlags(r => (pick(r.Ib) ? 1u | (uint)Paint(r.Ib) << 3 : 0u) | (r.Flag & 6));
    }

    // two things to ask for instead of one mesh: who wears what, and all the meshes marked with Together
    public const uint Who = 1, Many = 2;
    public bool CanPeople => Connected && G(4) >= 6;
    public void Together(HashSet<uint> ids) => SetFlags(r => (r.Flag & 59) | (ids.Contains(r.Ib) ? 4u : 0u));

    // holds the picture still; the game itself goes on. The loader lets go by itself when Windseal is gone
    public bool CanFreeze => Connected && G(4) >= 7;
    // what's marked blinks in the frozen picture too
    public bool BlinksFrozen => Connected && G(4) >= 8;
    public bool OnScreen(HashSet<uint> ids) => Meshes(true).Any(m => ids.Contains(m.Ib));
    public bool Frozen {
        get => CanFreeze && on && G(576) != 0;
        set => v.Write(576, value ? 1u : 0u);
    }

    // hidden for now: the loader keeps this list, so it outlives Windseal, and empties it when the game starts
    public const int MaxHidden = 256;
    public bool CanHide => Connected && G(4) >= 7 && HiddenList();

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

    public async Task<int> Export(uint ib, string dir) {
        Directory.CreateDirectory(dir);
        var b = new byte[520];
        if (dir.Length > 259)
            throw new Exception("The path of the Textures or Library folder is too long for the game. Pick a shorter one in Tools.");
        Encoding.Unicode.GetBytes(dir).CopyTo(b, 0);
        v.WriteArray(48, b, 0, b.Length);
        v.Write(36, ib);
        uint s = G(32) + 1;
        v.Write(32, s);
        var what = ib == Who ? "who wears what" : ib == Many ? "several shapes" : ib.ToString("x8");
        var time = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 600; i++) {
            await Task.Delay(100);
            if (G(40) == s) {
                Log.Write("read " + what + ": " + G(44) + " in " + time.ElapsedMilliseconds + " ms");
                return (int)G(44);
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
