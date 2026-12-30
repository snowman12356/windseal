using System.Numerics;
namespace WwmTool;

// Grab mesh: what's on screen as a list, and what's clicked in 3D beside it
public class MeshWindow : InkWindow {
    public CharacterWindow.Wish Want { get; private set; }   // Other = the list of all meshes
    public string To { get; private set; }                   // with Export: the folder that was chosen

    // what the window needs from step 1
    public class Needs {
        public Func<List<Mesh>> Now;
        public Func<uint, Bitmap> Picture;
        public Action<List<uint>> Pictures;                // asks for the small pictures of these
        public Func<uint, string> Label, Mod;              // Mod: the one that changes it, or null
        public Func<List<uint>, Task<Dictionary<uint, (Hiding.Thing t, string png)>>> Read;
        public Action<List<uint>> Show;                    // points them out in the game
        public Func<uint, bool> Hidden;
        public Action<List<uint>, bool> HideNow;           // null when the loader can't
        public bool Colour;
        public Func<Task<(Dictionary<uint, float> far, HashSet<uint> yours)>> Around;
    }

    readonly Needs n;
    public readonly DataGridView List = Ui.Grid(("", 15), ("What it is", 43), ("Where", 22), ("Triangles", 20));
    readonly Panel stage = new() { Dock = DockStyle.Fill };
    readonly Label info = Ui.Txt("", true, 10f), empty = new() { Dock = DockStyle.Fill, ForeColor = Ui.Dim, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10.5f) };
    readonly WaitBar wait = new() { Dock = DockStyle.Top };   // over the 3D view while something is read
    readonly AntdUI.Button get, export, hide, forNow, refresh;
    readonly Dictionary<uint, (Hiding.Thing t, string png)> shapes = new();
    readonly HashSet<uint> tried = new(), not = new();   // not: right-clicked, so it can't be picked
    readonly List<uint> order = new();
    readonly Dictionary<uint, Mesh> last = new();
    readonly System.Windows.Forms.Timer look = new() { Interval = 700 };
    static readonly Bitmap none = new(1, 1);
    uint shown;        // what's in 3D, 0 = nothing
    bool filling, reading;

    public PartView View => stage.Controls.OfType<PartView>().FirstOrDefault();
    public List<uint> Picked => List.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => (uint)r.Tag).ToList();

    (Dictionary<uint, float> far, HashSet<uint> yours) near;

    public MeshWindow(Needs needs, (Dictionary<uint, float>, HashSet<uint>) around) : base("Grab mesh") {
        n = needs;
        near = around;
        MinimizeBox = ShowIcon = false;
        var top = Heading("Click what you want", info);
        var pic = new DataGridViewImageColumn { HeaderText = "", FillWeight = 15, ImageLayout = DataGridViewImageCellLayout.Zoom, SortMode = DataGridViewColumnSortMode.NotSortable };
        pic.DefaultCellStyle.NullValue = none;
        pic.DefaultCellStyle.Padding = new(3);
        List.Columns.RemoveAt(0);
        List.Columns.Insert(0, pic);
        List.RowTemplate.Height = U(48);
        List.MultiSelect = true;
        List.DefaultCellStyle.SelectionBackColor = Color.FromArgb(120, 92, 30);
        List.SelectionChanged += (_, _) => { if (!filling) Clicked(); };
        List.CellMouseUp += (_, e) => {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                LeaveOut(e.RowIndex);
        };
        List.CurrentCellChanged += (_, _) => { if (!filling) Clicked(); };
        void End(CharacterWindow.Wish w) {
            Want = w;
            DialogResult = DialogResult.OK;
        }
        get = Ui.Btn("Get it  →", (_, _) => End(CharacterWindow.Wish.Get), true);
        export = Ui.Btn("Export to folder", (_, _) => {
            if (CharacterWindow.AskFolder(this) is not { } to)
                return;
            To = to;
            End(CharacterWindow.Wish.Export);
        });
        hide = Ui.Btn("Hide it", (_, _) => End(CharacterWindow.Wish.Hide));
        forNow = Ui.Btn("Hide for now", (_, _) => {
            n.HideNow(Picked, !AllHidden);
            Count();
        });
        forNow.Visible = n.HideNow != null;
        refresh = Ui.Btn("Refresh", (_, _) => Again());
        var foot = Ui.Bar(get, export, hide, forNow, refresh, Ui.Btn("Pick nothing", (_, _) => {
            not.Clear();
            foreach (DataGridViewRow r in List.Rows)
                Red(r);
            List.ClearSelection();
        }), Ui.Btn("All meshes", (_, _) => End(CharacterWindow.Wish.Other)));
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        var side = new Panel { Dock = DockStyle.Right, Width = U(450), Padding = new(0, 0, U(14), 0) };
        side.Controls.Add(List);
        stage.Controls.Add(empty);
        stage.Controls.Add(wait);
        stage.Padding = new(U(14), U(4), U(10), 0);
        Controls.Add(stage);
        Controls.Add(side);
        Controls.Add(top);
        Controls.Add(foot);
        Fit(1040, 760, 760, 460);
        look.Tick += (_, _) => Look();
        Shown += (_, _) => {
            Look();
            look.Start();
        };
        FormClosed += (_, _) => look.Stop();
        Count();
        Turn();
    }

    bool AllHidden => Picked is { Count: > 0 } l && l.All(n.Hidden);

    // the nearest first; what you have on yourself comes last. New things go to the end, and what's out of view turns grey instead of vanishing, so nothing moves under the mouse
    public void Look() {
        var cur = n.Now().Where(m => m.Known).ToDictionary(m => m.Ib);
        foreach (var (k, m) in cur)
            if (!last.TryGetValue(k, out var o) || m.Indices >= o.Indices)
                last[k] = m;
        var have = order.ToHashSet();
        var add = cur.Values.Where(m => !have.Contains(m.Ib)).OrderBy(m => near.yours.Contains(m.Ib)).ThenBy(m => near.far.TryGetValue(m.Ib, out var d) ? d : float.MaxValue).ThenByDescending(m => m.Indices).ThenBy(m => m.Ib).Select(m => m.Ib).ToList();
        bool first = order.Count == 0;
        order.AddRange(add);
        filling = true;
        foreach (var i in add)
            List.Rows[List.Rows.Add()].Tag = i;
        if (first) {
            List.ClearSelection();
            if (List.Rows.Count > 0)
                (List.CurrentCell = List.Rows[0].Cells[1]).OwningRow.Selected = true;   // the nearest one is there at once
        }
        foreach (DataGridViewRow r in List.Rows) {
            var id = (uint)r.Tag;
            if (add.Contains(id) && not.Contains(id))
                Red(r);   // also after a refresh
            void C(int c, object v) {
                if (!Equals(r.Cells[c].Value, v))
                    r.Cells[c].Value = v;
            }
            C(0, n.Picture(id));
            C(1, n.Label(id) + (n.Mod(id) is { } by ? ", " + by : ""));
            C(2, n.Hidden(id) ? "Hidden" : !cur.ContainsKey(id) ? "Out of view" : near.yours.Contains(id) ? "On you" : near.far.TryGetValue(id, out var d) ? d.ToString(d < 10 ? "0.0" : "0") + " m" : "");
            C(3, (last[id].Indices / 3).ToString("N0"));
            var col = cur.ContainsKey(id) ? Ui.Fg : Ui.Dim;
            if (r.DefaultCellStyle.ForeColor != col)
                r.DefaultCellStyle.ForeColor = col;
        }
        filling = false;
        if (first && List.Rows.Count > 0)
            Clicked();
        var see = Seen().Where(cur.ContainsKey).ToList();
        n.Pictures(see);
        Count();
        // what's clicked first, then what's in view, so that a click shows it at once
        if (!reading)
            Fetch(Picked.Concat(see).Where(i => cur.ContainsKey(i) && !shapes.ContainsKey(i) && !tried.Contains(i)).Distinct().Take(16).ToList());
    }

    // everything over again: what's on screen now, from where you are now, and its shapes
    async void Again() {
        look.Stop();
        refresh.Enabled = false;
        View?.Dispose();
        inView = 0;
        empty.Text = "";
        empty.Visible = true;
        wait.Say("Looking at what's around you…");
        while (reading)   // one at a time
            await Task.Delay(50);
        if (IsDisposed || !Visible)
            return;
        reading = true;
        try {
            near = await n.Around();
        } catch (Exception e) { Log.Once("Couldn't look around again", e); } finally { reading = false; }
        if (IsDisposed || !Visible)
            return;
        refresh.Enabled = true;
        filling = true;
        List.Rows.Clear();
        filling = false;
        order.Clear();
        last.Clear();
        shapes.Clear();
        tried.Clear();
        shown = 0;
        Turn();
        Look();
        look.Start();
    }

    IEnumerable<uint> Seen() {
        int at = List.FirstDisplayedScrollingRowIndex;
        for (int i = at; at >= 0 && i < Math.Min(List.Rows.Count, at + List.DisplayedRowCount(true)); i++)
            yield return (uint)List.Rows[i].Tag;
    }

    async void Fetch(List<uint> l) {
        if (l.Count == 0)
            return;
        reading = true;
        try {
            foreach (var (k, v) in await n.Read(l))
                shapes[k] = v;
        } catch (Exception e) { Log.Once("Couldn't read shapes for Grab mesh", e); } finally {
            tried.UnionWith(l);   // also when it failed: the window says so, and a click tries again
            reading = false;
        }
        if (!IsDisposed && Visible)
            Turn();
    }

    // not wanted: red, and left out however you pick, until it's right-clicked again
    public void LeaveOut(int row) {
        var r = List.Rows[row];
        if (!not.Remove((uint)r.Tag))
            not.Add((uint)r.Tag);
        Red(r);
        Clicked();
    }

    void Red(DataGridViewRow r) => r.DefaultCellStyle.BackColor = not.Contains((uint)r.Tag) ? Color.FromArgb(112, 24, 20) : Color.Empty;

    void Clicked() {
        filling = true;
        foreach (DataGridViewRow r2 in List.SelectedRows)
            if (not.Contains((uint)r2.Tag))
                r2.Selected = false;
        filling = false;
        var l = Picked;
        uint now = List.CurrentRow is { Selected: true } r ? (uint)r.Tag : l.LastOrDefault();
        if (now != shown) {
            shown = now;
            tried.Remove(now);   // it may be on screen by now
            Turn();
        }
        n.Show(l);
        Count();
    }

    uint inView;

    void Turn() {
        bool has = shapes.TryGetValue(shown, out var x);
        bool read = shown != 0 && !has && !tried.Contains(shown);
        if (read)
            wait.Say("Reading its shape. Keep it on screen…");
        else
            wait.Done();
        empty.Text = shown == 0 ? "Pick something in the list." : read ? "" : "Its shape can't be read right now.\nKeep it on screen and click it again.";
        empty.Visible = !has;
        if (has && inView == shown && View != null)
            return;
        var old = View;
        inView = has ? shown : 0;
        if (has) {
            var v = new PartView(new[] { x }, new(), new() { Matrix4x4.Identity }) { Dock = DockStyle.Fill, LookOnly = true };
            stage.Controls.Add(v);
            v.BringToFront();
        }
        old?.Dispose();
    }

    void Count() {
        var l = Picked;
        get.Enabled = export.Enabled = l.Count is > 0 and <= FindStep.Most;
        hide.Enabled = forNow.Enabled = l.Count > 0;
        forNow.Text = AllHidden ? "Show again" : "Hide for now";
        info.Text = l.Count == 0 ? "The nearest first. Right-click a line to leave it out." : l.Count > FindStep.Most ? l.Count + " picked. You can get up to " + FindStep.Most + " at once."
            : l.Count + " picked: " + IniText.Cut(string.Join(", ", l.Select(n.Label)), 60) + (AllHidden ? ". " : n.Colour ? ". In colour in the game. " : ". Blinking in the game. ") + "Ctrl+click for more.";
    }

    protected override void Dispose(bool disposing) {
        if (disposing)
            look.Dispose();
        base.Dispose(disposing);
    }
}
