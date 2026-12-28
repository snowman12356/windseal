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

    public Hunter(string name = null) {
        name ??= Environment.GetEnvironmentVariable("WWMTOOL_TEST_MEMORY") ?? @"Local\WwmHuntV1";
        f = MemoryMappedFile.CreateOrOpen(name, H + R * N);
        v = f.CreateViewAccessor();
        beat = new(_ => { if (on) v.Write(12, (uint)Environment.TickCount); }, null, 0, 250);
    }

    uint G(int o) => v.ReadUInt32(o);
    public bool Connected => G(0) == 0x544E5548 && unchecked((uint)Environment.TickCount - G(16)) < 3000;

    public bool Full => G(28) > 0;

    public bool CanReload => Connected && G(4) >= 2;
    public bool CanPreview => Connected && G(4) >= 4;

    public void Want(HashSet<uint> ids) {
        if (!CanPreview)
            return;
        SetFlags(r => (r.Flag & 5) | (ids.Contains(r.Ib) && r.Ps != 0 ? 2u : 0u));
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
        return false;
    }

    public void Start() {
        v.Write(8, 0u);
        Thread.Sleep(120);
        var z = new byte[R * N];
        v.WriteArray(H, z, 0, z.Length);
        v.Write(24, 0u);
        v.Write(28, 0u);
        v.Write(12, (uint)Environment.TickCount);
        on = true;
        v.Write(8, 1u);
    }

    public void Stop() {
        Blink(_ => false);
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
        return Rows().Where(r => !nowOnly || unchecked(fr - r.Frame) < 30).GroupBy(r => r.Ib)
            .Select(g => new Mesh { Ib = g.Key, Known = g.Any(r => r.Known != 0), Indices = g.Max(r => r.Count), Rows = g.ToList() }).ToList();
    }

    void SetFlags(Func<Row, uint> flag) {
        foreach (var r in Rows()) {
            uint w = flag(r);
            if (w != r.Flag)
                v.Write(H + R * r.I + 44, w);
        }
    }

    public void Blink(Func<uint, bool> pick) => SetFlags(r => (pick(r.Ib) ? 1u : 0u) | (r.Flag & 6));
    // two things to ask for instead of one mesh: who wears what, and all the meshes marked with Together
    public const uint Who = 1, Many = 2;
    public bool CanPeople => Connected && G(4) >= 6;
    public void Together(HashSet<uint> ids) => SetFlags(r => (r.Flag & 3) | (ids.Contains(r.Ib) ? 4u : 0u));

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
        for (int i = 0; i < 600; i++) {
            await Task.Delay(100);
            if (G(40) == s)
                return (int)G(44);
            if (!Connected || !on)
                break;
        }
        return -1;
    }

    public void Dispose() {
        try {
            Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        beat.Dispose();
        v.Dispose();
        f.Dispose();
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
