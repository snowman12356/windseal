namespace WwmTool;

// searching and sorting, for My mods and the Library
public partial class MainForm {
    static AntdUI.Select Sorter(params string[] ways) {
        var c = PickOnly(new AntdUI.Select { List = true, Margin = new(0, 2, 14, 0) });
        c.Items.AddRange(ways.ToArray<object>());
        c.SelectedIndex = 0;
        return c;
    }

    // a list you pick from and can't type in. Not ReadOnly: that also stops the list from opening
    static AntdUI.Select PickOnly(AntdUI.Select c) {
        c.VerifyChar += (_, e) => e.Result = false;
        c.VerifyKeyboard += (_, e) => { if (e.KeyData is Keys.Back or Keys.Delete or (Keys.Control | Keys.V) or (Keys.Control | Keys.X)) e.Result = false; };
        return c;
    }

    static Label SortLabel(string t = "Sort by") {
        var l = Ui.Txt(t, true);
        l.Margin = new(0, 11, 8, 0);
        return l;
    }

    readonly TextBox modFind = new() {
        BackColor = Ui.Card, ForeColor = Ui.Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Name, group or key",
        Font = new Font("Segoe UI", 11f), Margin = new(3, 8, 18, 0), Width = 300
    };

    string lastPick;
    int by = 4;
    bool flipped;   // the column the list is sorted by (4 is the load order), and whether it was clicked again
    static readonly string[] HeadText = { "On", "Mod", "Group", "Keys in the game", "Load order", "" };

    void SortBy(int column) {
        flipped = column == by && !flipped;
        by = column;
        Heads();
        ShowMods();
    }

    void Heads() {
        for (int i = 0; i < mg.Columns.Count; i++) {
            var h = mg.Columns[i].HeaderCell;
            h.Value = HeadText[i] + (i == by && i != 5 ? flipped ? "  ▼" : "  ▲" : "");
            h.Style.ForeColor = h.Style.SelectionForeColor = i == by ? Ui.Hot : Ui.Dim;
        }
        mg.Columns[5].HeaderCell.ToolTipText = "Conflicts";
        mg.Columns[4].HeaderCell.ToolTipText = "Higher number wins";
    }

    void PaintSwordHead(DataGridViewCellPaintingEventArgs e) {
        float k = DeviceDpi / 96f;
        e.PaintBackground(e.CellBounds, false);
        var g = e.Graphics;
        var was = g.SmoothingMode;
        float cx = e.CellBounds.X + e.CellBounds.Width / 2f, cy = e.CellBounds.Y + e.CellBounds.Height / 2f;
        Conflicts.Draw(g, by == 5 ? cx - 6 * k : cx, cy, 6.5f * k);
        if (by == 5)
            TextRenderer.DrawText(g, flipped ? "▼"
                : "▲", e.CellStyle.Font, new Rectangle((int)(cx + 4 * k), e.CellBounds.Y, (int)(16 * k), e.CellBounds.Height), Ui.Hot,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        g.SmoothingMode = was;
        e.Handled = true;
    }

    // only then is a line's place in the list also its place in the load order
    bool InOrder => by == 4 && !flipped && modFind.Text.Trim() == "";

    bool Matches(Mod m) {
        var all = m.Name + " " + m.Group + " " + string.Join(" ", m.Keys);
        return modFind.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => all.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    // the first click puts the useful end on top (A to Z, on, clashing), the next one turns it round; equal ones keep their load order
    IEnumerable<Mod> Sorted(IEnumerable<Mod> l) {
        IEnumerable<Mod> Text(Func<Mod, string> f) {
            var x = l.OrderBy(m => f(m) == "");
            return flipped ? x.ThenByDescending(f, StringComparer.OrdinalIgnoreCase) : x.ThenBy(f, StringComparer.OrdinalIgnoreCase);
        }   // empty ones stay last both ways
        IEnumerable<Mod> First(Func<Mod, bool> f) => flipped ? l.OrderBy(f) : l.OrderByDescending(f);
        return by switch {
            0 => First(m => m.On),
            1 => Text(m => m.Name),
            2 => Text(m => m.Group),
            3 => Text(m => m.Keys.FirstOrDefault() ?? ""),
            5 => First(m => clashes.ContainsKey(m.Dir)),
            _ => flipped ? l.Reverse() : l
        };
    }

    List<Asset> SortAssets(List<Asset> l) {
        switch (libSort.SelectedIndex) {
            case 1:
                return l.OrderBy(a => !s.Names.ContainsKey(a.Id)).ThenBy(a => s.Label(a.Ib), StringComparer.OrdinalIgnoreCase)
                    .ToList();   // the ones you named come first
            case 2:
                return l.OrderByDescending(a => a.Triangles).ToList();
            case 3:
                var by = mods.Where(m => m.On).SelectMany(m => m.Meshes).ToHashSet();
                return l.OrderByDescending(a => by.Contains(a.Ib)).ToList();
            default:
                return l;
        }
    }
}
