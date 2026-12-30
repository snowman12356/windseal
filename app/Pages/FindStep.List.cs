namespace WwmTool;

// The full list of what the game draws, and the panel beside it with what's selected
public sealed partial class FindStep {
    readonly DataGridView hg = Ui.Grid(("What it is", 46), ("Size", 26), ("Notes", 50));
    readonly List<uint> order = new();
    readonly Dictionary<uint, Mesh> last = new();
    static readonly Bitmap none = new(44, 44);
    bool filling;

    readonly FlowLayoutPanel side = new() {
        Dock = DockStyle.Right,
        Width = 250, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(16, 0, 0, 0),
        BackColor = Ui.Bg
    };

    public List<uint> Chosen() => hg.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag).OfType<uint>().ToList();

    public void Mark(List<uint> k) {
        filling = true;
        hg.ClearSelection();
        foreach (DataGridViewRow r in hg.Rows)
            if (r.Tag is uint u && k.Contains(u))
                r.Selected = true;
        filling = false;
        Picked();
    }

    void Picked() {
        if (!Live.Active || finder != null)
            return;
        Live.Blink = flash.Checked ? Chosen().ToHashSet() : new();
        hunter.Blink(Live.Blink.Contains);
        Side();
        Buttons();
    }

    List<uint> sideNow = new();
    int sideThumbs;
    string sideNames = "";

    void Side() {
        var l = Chosen();
        var names = string.Join("|", l.Select(s.Label));
        int th = l.Count(Previews.thumbs.ContainsKey);
        if (l.SequenceEqual(sideNow) && th == sideThumbs && names == sideNames && side.Controls.Count > 0)
            return;
        sideNow = l;
        sideThumbs = th;
        sideNames = names;
        side.SuspendLayout();
        foreach (var c in side.Controls.Cast<Control>().ToList())
            c.Dispose();
        side.Controls.Clear();
        int W(int x) => LogicalToDeviceUnits(x);
        side.Controls.Add(Ui.Txt(l.Count == 0 ? "Nothing selected" : l.Count == 1 ? "Selected" : l.Count + " selected", false, 12f, true));
        if (l.Count == 0)
            side.Controls.Add(new Label { Text = "Ctrl+click to pick several", ForeColor = Ui.Dim, Width = W(200), Height = W(70) });
        foreach (var i in l.Take(12)) {
            var p = new Panel { Width = W(212), Height = W(l.Count == 1 ? 236 : 66), BackColor = Ui.Card, Margin = new(0, 0, 0, W(8)) };
            int k = W(l.Count == 1 ? 150 : 50);
            p.Controls.Add(new PictureBox {
                Image = Previews.thumbs.GetValueOrDefault(i), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new(W(8), W(8), k, k),
                BackColor = Ui.Bg
            });
            var m = last.GetValueOrDefault(i);
            var t = new Label {
                Text = s.Label(i) + (s.Names.ContainsKey(i.ToString("x8")) ? "\n" + i.ToString("x8") : "")
                    + (l.Count == 1 && m != null && m.Indices > 0 ? "\n" + (m.Indices / 3).ToString("N0") + " triangles" : ""),
                ForeColor = Ui.Fg, AutoEllipsis = true, Bounds = l.Count == 1 ? new(W(8), W(166), W(190), W(66)) : new(W(66), W(8), W(110), W(50))
            };
            p.Controls.Add(t);
            {
                var x = new Label {
                    Text = "✕", ForeColor = Ui.Dim, Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleCenter,
                    Bounds = new(W(182), W(6), W(24), W(24))
                };
                x.Click += (_, _) => main.BeginInvoke(() => Mark(Chosen().Where(q => q != i).ToList()));
                p.Controls.Add(x);
            }
            side.Controls.Add(p);
        }
        if (l.Count > 12)
            side.Controls.Add(Ui.Txt("and " + (l.Count - 12) + " more", true));
        side.ResumeLayout();
    }

    // the game often has another mesh for the same thing seen from afar. Its picture is the same, and that's how it's found
    readonly HashSet<uint> twins = new();
    List<uint> Same(List<uint> l) => Previews.Same(l, order.Where(i => last[i].Known));

    List<uint> worn = new();   // what the person in the Grab NPC window has on

    // notes what everything on screen looks like, also far away: walking up to someone is enough to know both of their meshes
    public void Scan() => Previews.Pictures(worn, hunter.Meshes(true).Where(m => m.Known).Select(m => m.Ib));

    // far-away versions of these: the same picture, not worn by the same person, and not in use by a mod
    List<uint> Far(List<uint> l) {
        var no = hunter.Meshes(false).Where(m => !m.Known).Select(m => m.Ib).Concat(worn).Concat(mods.Where(m => m.On).SelectMany(m => m.Meshes)).ToHashSet();
        return Previews.Same(l).Where(i => !no.Contains(i)).ToList();
    }

    void AddSame() {
        var l = Chosen();
        var more = Same(l);
        twins.ExceptWith(l);
        twins.UnionWith(more);
        Mark(l.Concat(more).ToList());
    }

    IEnumerable<Mesh> Cands() => hunter.Meshes(now.Checked).Where(m => baseline == null || !baseline.Contains(m.Ib));

    // lines keep their place: new things go to the end, and things out of view turn grey instead of vanishing
    public void Fill() {
        var cur = Cands().ToDictionary(m => m.Ib);
        foreach (var (k, m) in cur)
            if (!last.TryGetValue(k, out var o) || m.Indices >= o.Indices)
                last[k] = m;
            else {
                m.Indices = o.Indices;
                last[k] = m;
            }
        var have = order.ToHashSet();
        var add = cur.Values.Where(m => !have.Contains(m.Ib)).OrderByDescending(m => s.Names.ContainsKey(m.Id)).ThenByDescending(m => m.Known)
            .ThenByDescending(m => m.Indices).ThenBy(m => m.Ib).Select(m => m.Ib).ToList();
        bool fresh = order.Count == 0;
        order.AddRange(add);
        var gone = hunter.Hidden.ToHashSet();
        filling = true;
        hg.SuspendLayout();
        if (fresh)
            hg.Rows.Clear();
        if (add.Count > 0) {
            int at = hg.Rows.Count;
            hg.Rows.Add(add.Count);
            for (int i = 0; i < add.Count; i++)
                hg.Rows[at + i].Tag = add[i];
            if (fresh)
                hg.ClearSelection();
        }
        foreach (DataGridViewRow r in hg.Rows) {
            var id = (uint)r.Tag;
            var m = last[id];
            bool here = cur.ContainsKey(id);
            void C(int c, string t) {
                if ((r.Cells[c].Value as string) != t)
                    r.Cells[c].Value = t;
            }
            if (Previews.thumbs.TryGetValue(id, out var th) && !ReferenceEquals(r.Cells[0].Value, th))
                r.Cells[0].Value = th;
            var use = mods.FirstOrDefault(x => x.On && x.Meshes.Contains(id));
            C(1, s.Names.TryGetValue(m.Id, out var nm) ? nm + "   (" + m.Id + ")" : m.Id);
            C(2, m.Indices == 0 ? "" : (m.Indices / 3).ToString("N0") + " triangles");
            C(3, gone.Contains(id) ? "Hidden for now" : !here ? "Not on screen now" : use != null ? "Changed by " + use.Name : m.Known ? "" : "Can't be modded");
            var col = here && m.Known ? Ui.Fg : Ui.Dim;
            if (r.DefaultCellStyle.ForeColor != col)
                r.DefaultCellStyle.ForeColor = col;
        }
        hg.ResumeLayout();
        filling = false;
        var see = new List<uint>(Chosen());
        if (hg.Rows.Count > 0 && hg.FirstDisplayedScrollingRowIndex >= 0)
            for (int i = hg.FirstDisplayedScrollingRowIndex, e = Math.Min(hg.Rows.Count, i + hg.DisplayedRowCount(true) + 12); i < e; i++)
                see.Add((uint)hg.Rows[i].Tag);
        Previews.Pictures(see.Where(cur.ContainsKey).Distinct().ToList(), order.Where(cur.ContainsKey));
        Side();
    }
}
