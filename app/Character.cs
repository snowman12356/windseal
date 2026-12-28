using System.Numerics;
using System.Text;
namespace WwmTool;

// Everything one character has on. The game draws each piece by itself, but all the pieces of one person stand in the same spot
public static class People {
    public record Worn(uint Ib, int Indices, uint Frame, Matrix4x4 At) {
        public Vector3 Where => At.Translation;
    }

    public class Person {
        public List<Worn> Wears = new();
        public long Size => Wears.Sum(x => (long)x.Indices);
    }

    public static List<Worn> Read(string file) {
        using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(file)));
        var l = new List<Worn>();
        if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "WWMWHO1\0")
            return l;
        int n = r.ReadInt32();
        if (n < 0 || r.BaseStream.Length < 12 + 64L * n)
            return l;
        for (int i = 0; i < n; i++) {
            uint ib = r.ReadUInt32();
            int count = r.ReadInt32();
            uint frame = r.ReadUInt32();
            r.ReadUInt32();
            var m = new float[12];
            for (int k = 0; k < 12; k++)
                m[k] = r.ReadSingle();
            var at = new Matrix4x4(m[0], m[4], m[8], 0, m[1], m[5], m[9], 0, m[2], m[6], m[10], 0, m[3], m[7], m[11], 1);
            if (m.All(float.IsFinite) && Math.Abs(at.GetDeterminant()) > 1e-9f)
                l.Add(new(ib, count, frame, at));
        }
        return l;
    }

    // who's there, the most detailed first: that's nearly always the one closest to the camera
    public static List<Person> Sort(List<Worn> all) {
        if (all.Count == 0)
            return new();
        var l = all.GroupBy(x => x.Frame).OrderByDescending(g => g.Count()).First().GroupBy(x => (x.Ib, x.At)).Select(g => g.First()).ToList();
        var left = l.OrderByDescending(x => x.Indices).ToList();
        var r = new List<Person>();
        while (left.Count > 0) {
            var p = new Person();
            p.Wears.Add(left[0]);
            left.RemoveAt(0);
            for (int i = 0; i < p.Wears.Count; i++) {
                var near = left.Where(x => Near(x.Where, p.Wears[i].Where)).ToList();
                left.RemoveAll(near.Contains);
                p.Wears.AddRange(near.Where(x => p.Wears.All(y => y.Ib != x.Ib)));
            }
            r.Add(p);
        }
        return r.OrderByDescending(p => p.Size).ToList();
    }

    // hair or a face may hang higher up, but not next to it
    static bool Near(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length() < .4f && Math.Abs(a.Y - b.Y) < 2.5f;
}

public class CharacterWindow : Form {
    public enum Wish {
        Nothing, Get, Hide, Other
    }

    public Wish Want { get; private set; }

    public readonly PartView View;
    readonly List<uint> ids;
    readonly Label info = Ui.Txt("", true, 10f);
    readonly AntdUI.Button get, hide;
    public List<uint> Picked => View.Result().Keys.Select(x => Convert.ToUInt32(x, 16)).OrderBy(ids.IndexOf).ToList();

    public CharacterWindow(List<(Hiding.Thing t, string png)> things, List<Matrix4x4> at, bool more, Func<uint, string> named) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Get my character";
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimizeBox = ShowIcon = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        ids = things.Select(x => Convert.ToUInt32(x.t.M.Id, 16)).ToList();
        View = new PartView(things, new(), at) { Dock = DockStyle.Fill };
        var head = Ui.Txt("Click what you want", false, 17f);
        head.Font = new Font(Ui.Serif, 17f);
        head.ForeColor = Ui.Hot;
        var top = new FlowLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new(14, 10, 14, 4)
        };
        top.Controls.Add(head);
        top.Controls.Add(info);
        void End(Wish w) {
            Want = w;
            DialogResult = DialogResult.OK;
        }
        get = Ui.Btn("Get it  →", (_, _) => End(Wish.Get), true);
        hide = Ui.Btn("Hide it", (_, _) => End(Wish.Hide));
        var other = Ui.Btn("Someone else", (_, _) => End(Wish.Other));
        other.Visible = more;
        var foot = Ui.Bar(get, hide, Ui.Btn("Pick nothing", (_, _) => View.Clear()), other);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        Controls.Add(View);
        Controls.Add(top);
        Controls.Add(foot);
        void Count() {
            int n = View.Hidden;
            get.Enabled = n is > 0 and <= 12;
            hide.Enabled = n > 0;
            info.Text = n == 0 ? "Drag to turn, scroll to zoom." : n > 12 ? n + " picked. You can get up to 12 at once."
                : n + " picked" + (Picked.Select(named).Where(x => x != null).ToList() is { Count: > 0 } l ? ": " + string.Join(", ", l) : "")
                + ". Click one again to leave it out.";
        }
        View.Changed += Count;
        Count();
        var room = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new(Math.Min(LogicalToDeviceUnits(640), room.Width - 60), Math.Min(LogicalToDeviceUnits(800), room.Height - 80));
        MinimumSize = LogicalToDeviceUnits(new Size(460, 420));
    }
}

public partial class MainForm {
    async Task Character() {
        if (!live)
            return;
        var tmp = Path.Combine(s.Textures, ".character");
        busy = true;
        me.Enabled = false;
        List<uint> want = null;
        var wish = CharacterWindow.Wish.Nothing;
        async Task<int> Ask(uint what, string dir) {
            await reading.WaitAsync();
            try {
                return live ? await hunter.Export(what, dir) : -1;
            } finally { reading.Release(); }
        }
        try {
            if (Directory.Exists(tmp))
                Mods.Delete(tmp);
            hint.Text = "Looking at who's there…";
            if (await Ask(Hunter.Who, tmp) < 0)
                throw new Exception("The game stopped answering.");
            var who = await Task.Run(() => People.Sort(People.Read(Path.Combine(tmp, "who.bin"))));
            if (who.Count == 0)
                throw new Exception("Nobody found. Open your character screen, or stand where you can see yourself, and try again.");
            for (int k = 0; wish is CharacterWindow.Wish.Nothing or CharacterWindow.Wish.Other; k = (k + 1) % who.Count) {
                var p = who[k];
                var dir = Path.Combine(tmp, k.ToString());
                busy = true;
                if (!Directory.Exists(dir)) {
                    hint.Text = "Reading " + p.Wears.Count + (p.Wears.Count == 1 ? " piece" : " pieces") + ". Keep it on screen…";
                    hunter.Together(p.Wears.Select(x => x.Ib).ToHashSet());
                    try {
                        if (await Ask(Hunter.Many, dir) < 0)
                            throw new Exception("The game stopped answering.");
                    } finally { hunter.Together(new()); }
                }
                var things = new List<(Hiding.Thing, string)>();
                var at = new List<Matrix4x4>();
                Matrix4x4.Invert(p.Wears[0].At, out var home);
                await Work(() => {
                    foreach (var w in p.Wears)
                        try {
                            var f = Path.Combine(dir,
                    w.Ib.ToString("x8"));
                            if (!File.Exists(f + ".wwmmesh"))
                                continue;
                            var m = GameMesh.Load(f + ".wwmmesh",
                    w.Ib.ToString("x8"));
                            if (!File.Exists(f + ".png")
                        && File.Exists(f + ".wwmtex"))
                                using (var b = Tex_.Small(f + ".wwmtex"))
                                    b?.Save(f
                            + ".png");
                            things.Add((Hiding.Split(m), File.Exists(f + ".png") ? f + ".png"
                        : null));
                            at.Add(w.At * home);
                        } catch (Exception e) when (e is not OutOfMemoryException) { /* a piece that can't be read is left out */ }
                });
                if (!live)
                    return;
                if (things.Count == 0) {
                    if (k + 1 < who.Count) {
                        wish = CharacterWindow.Wish.Other;
                        continue;
                    }
                    throw new Exception("That character couldn't be read. Stand still, keep it on screen and try again.");
                }
                busy = false;
                using var win = new CharacterWindow(things, at, who.Count > 1, x => s.Names.GetValueOrDefault(x.ToString("x8")));
                if (win.ShowDialog(this) != DialogResult.OK)
                    return;
                wish = win.Want;
                want = win.Picked;
            }
        } finally { busy = false; me.Enabled = true; try { if (Directory.Exists(tmp)) Mods.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } Tick(); }
        if (!live)
            return;
        if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want);
        else
            await Export(want);
    }
}
