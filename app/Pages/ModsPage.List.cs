using System.Drawing.Drawing2D;
namespace WwmTool;

// The list itself: what it shows, searching, sorting, and how a line is drawn
public sealed partial class ModsPage {
    // the part of the list the search and the sorting leave; the numbers are always the load order
    void ShowMods(string pick = null) {
        int line = mg.CurrentRow?.Index ?? 0;
        pick ??= (mg.CurrentRow?.Tag as Mod)?.Dir ?? lastPick;
        lastPick = pick;
        showing = true;
        try {
            var view = Sorted(mods.Where(Matches)).ToList();
            mg.Rows.Clear();
            foreach (var m in view) {
                int i = mg.Rows.Add(m.On ? "On" : "Off", m.Name, m.Group, string.Join("     ", m.Keys), mods.IndexOf(m) + 1, clashes.ContainsKey(m.Dir) ? "!" : "", "", "", "");
                if (clashes.TryGetValue(m.Dir, out var cl))
                    mg.Rows[i].Cells[5].ToolTipText = "Conflicts with " + string.Join(", ", cl.Select(c => c.Other.Name).Distinct());
                mg.Rows[i].Tag = m;
                ShowFacts(mg.Rows[i]);
                mg.Rows[i].Cells[0].Style.ForeColor = m.On ? Ui.Good : Ui.Dim;
                if (!m.On)
                    mg.Rows[i].DefaultCellStyle.ForeColor = Ui.Dim;
            }
            if (view.Count > 0) {
                int i = view.FindIndex(m => m.Dir.Equals(pick, StringComparison.OrdinalIgnoreCase));
                mg.CurrentCell = mg.Rows[i >= 0 ? i : Math.Min(line, view.Count - 1)].Cells[1];
            }
            modPart.Hint = mods.Count == 0 ? "No mods yet" : view.Count == 0 ? "No mod matches \"" + modFind.Text.Trim() + "\"." : !InOrder
                ? modFind.Text.Trim() != "" ? view.Count + " of " + mods.Count : "Click Load order to drag again"
                : "Drag to reorder. Lower mods win clashes. Right-click for more.";
        } finally { showing = false; }
        ShowKeys(false);
    }

    bool showing;

    // what takes a look at all of a mod's files, or into them: its size, the version it says it is, and since when it's here. Read behind the
    // window each time the list is, so a big mod doesn't hold it up. Until then a line shows what was known before
    record Facts(long Size, string Version, DateTime Added);
    readonly Dictionary<string, Facts> facts = new(StringComparer.OrdinalIgnoreCase), before = new(StringComparer.OrdinalIgnoreCase);   // by folder, and by name: a mod that's turned off has another folder
    static readonly Facts unknown = new(-1, "", default);
    int measured;
    Facts About(Mod m) => facts.TryGetValue(m.Dir, out var f) ? f : before.GetValueOrDefault(Order.Key(m), unknown);

    void ShowFacts(DataGridViewRow r) {
        var f = About((Mod)r.Tag);
        r.Cells[6].Value = f.Size < 0 ? "" : Words(f.Size);
        r.Cells[7].Value = f.Version;
        r.Cells[8].Value = f.Size < 0 ? "" : When.Day(s, f.Added);
    }

    async void Measure() {
        int mine = ++measured;
        var l = mods.ToList();
        var got = new List<(Mod m, Facts f)>();
        try {
            // in the queue, because a mod can't be moved while one of its files is being read
            await Behind(() => {
                foreach (var m in l) {
                    if (mine != Volatile.Read(ref measured))
                        return;   // the list was read again in the meantime
                    got.Add((m, new Facts(Bytes(m.Dir), Version(m), Directory.GetCreationTime(m.Dir))));
                }
            });
            if (mine != measured || main.IsDisposed)
                return;
            bool same = got.Count == facts.Count && got.All(x => facts.TryGetValue(x.m.Dir, out var was) && was == x.f);
            facts.Clear();
            before.Clear();
            foreach (var (m, f) in got)
                facts[m.Dir] = before[Order.Key(m)] = f;
            if (same)
                return;
            if (by is 6 or 7 or 8)
                ShowMods();   // sorted by one of these, so the lines may change places
            else
                foreach (DataGridViewRow r in mg.Rows)
                    ShowFacts(r);
        } catch (Exception e) { Log.Once("Couldn't look at the mods' sizes", e); }
    }

    // a line of its own in one of the mod's .ini files, such as "; Version 1.2", "version = 1.2" or "global $mod_version = 1.2"
    static readonly System.Text.RegularExpressions.Regex Stated = new(
        @"^[ \t]*;*[ \t]*(?:global[ \t]+(?:persist[ \t]+)?)?\$?(?:mod[ _]?)?version(?:[ \t]*[:=][ \t]*|[ \t]+)v?(\d{1,4}(?:\.\d{1,4}){0,3}[a-z]?)[ \t\r]*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);

    static string Version(Mod m) {
        try {
            foreach (var f in m.Inis.OrderBy(f => f.Count(c => c == '\\')).ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
                if (new FileInfo(f).Length < 2_000_000 && Stated.Match(File.ReadAllText(f)) is { Success: true } x)
                    return x.Groups[1].Value;
        } catch (Exception e) {
            Log.Error("Couldn't read a mod's version", e);
        }
        return "";
    }

    // everything in the mod's folder; what can't be read counts as nothing
    static long Bytes(string dir) {
        try {
            return new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).Sum(f => f.Length);
        } catch (Exception e) {
            Log.Error("Couldn't measure a mod", e);
            return 0;
        }
    }

    static string Words(long b) => b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0") + " GB"
        : b >= 1L << 20 ? (b / (double)(1L << 20)).ToString("0.#") + " MB" : Math.Max(1, (b + 1023) / 1024) + " KB";

    readonly TextBox modFind = new();

    string lastPick;
    int by = 4;
    bool flipped;   // the column the list is sorted by (4 is the load order), and whether it was clicked again
    static readonly string[] HeadText = { "Active", "Mod", "Group", "Keys in the game", "Load order", "", "Size", "Version", "Installed" };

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
        ClashMark.Draw(g, by == 5 ? cx - 6 * k : cx, cy, 6.5f * k);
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
            7 => Text(m => About(m).Version),
            8 => flipped ? l.OrderBy(m => About(m).Added) : l.OrderByDescending(m => About(m).Added),
            6 => flipped ? l.OrderBy(m => About(m).Size) : l.OrderByDescending(m => About(m).Size),
            _ => flipped ? l.Reverse() : l
        };
    }

    Control ModsLayout(Control beside) {
        int U(int n) => LogicalToDeviceUnits(n);
        ToolCard Card(string name, string art, string line, Action act) => new(name, art, line, act) {
            Dock = DockStyle.None, Size = new(U(236), U(64)), Margin = new(0, 0, U(8), U(4))
        };
        reload = Card("Reload in game", "backups", "Show changes now",
            () => TryAsync(async () => { if (!await Reload()) throw new UserError("The game didn't answer. Reload needs the game running with mods in DirectX 12."); }));
        empty = Card("Removed mods", "removed", "", () => TryAsync(Empty));
        reload.Visible = empty.Visible = false;

        var title = TitleBar(modPart, modFind);

        pane.More += at => mg.ContextMenuStrip.Show(at, 0, at.Height);
        CardRows();
        var page = Ui.Stack(Ui.Bar(reload, empty), title, beside);
        // the dotted box is how a mod is added: drop it there, or click to pick the file
        page.Controls.Add(new DropArea(PickMod) { Dock = DockStyle.Bottom, Height = U(96) });
        return page;
    }

    // each row is drawn as a card with cut corners; the cells then draw only what's in them
    void CardRows() {
        mg.BackgroundColor = Ui.Bg;
        mg.CellBorderStyle = DataGridViewCellBorderStyle.None;
        mg.RowTemplate.Height = LogicalToDeviceUnits(46);
        mg.ColumnHeadersDefaultCellStyle.ForeColor = mg.ColumnHeadersDefaultCellStyle.SelectionForeColor = Ui.Dim;
        mg.Columns[1].DefaultCellStyle.Font = new Font(Ui.Serif, 12.5f);
        mg.RowPrePaint += (_, e) => {
            var g = e.Graphics;
            float k = DeviceDpi / 96f;
            var was = g.SmoothingMode;
            bool picked = (e.State & DataGridViewElementStates.Selected) != 0;
            using (var back = new SolidBrush(Ui.Bg))
                g.FillRectangle(back, e.RowBounds);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(e.RowBounds.X + k, e.RowBounds.Y + 2 * k, e.RowBounds.Width - 3 * k, e.RowBounds.Height - 4 * k);
            if (!picked) {
                using var plain = new SolidBrush(Ui.Card);
                g.FillRectangle(plain, r);
            } else
                using (var path = PlayButton.Frame(r, 8 * k))
                using (var fill = new LinearGradientBrush(r, Color.FromArgb(104, 40, 32), Ui.Card, LinearGradientMode.Horizontal))
                using (var edge = new Pen(Ui.Hot, 1.2f * k)) {
                    g.FillPath(fill, path);
                    g.DrawPath(edge, path);
                }
            g.SmoothingMode = was;
            e.PaintParts &= DataGridViewPaintParts.ContentForeground | DataGridViewPaintParts.ErrorIcon;
        };
    }
}
