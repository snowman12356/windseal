namespace WwmTool;

// My mods: the list, its order, its keys, and everything you can do with one mod
public sealed partial class ModsPage : Page {
    public ModsPage(MainForm m) : base(m) { }

    public override void Open() => LoadMods();

    public override bool Key(Keys key) {
        if (key == Keys.F2 && mg.CurrentRow != null && !mg.Dragging) {
            TryAsync(RenameMod);
            return true;
        }
        if (Ui.FindKey(modFind, key))
            return true;
        if (key != Keys.Escape || !pane.Visible || mg.Dragging)
            return false;
        pane.Shut();
        return true;
    }

    readonly OrderGrid mg = (OrderGrid)Ui.Grid(("", 7), ("Mod", 40), ("Group", 26), ("Keys in the game", 60), ("", 5), ("", 5), ("", 5), ("", 5), ("", 5));

    Dictionary<string, List<Clash>> clashes = new();
    public ToolCard reload, empty;
    readonly PartName modPart = new("Your mods");

    Mod Sel() {
        var m = mg.CurrentRow?.Tag as Mod ?? throw new UserError("Pick a mod in the list first.");
        if (Directory.Exists(m.Dir))
            return m;
        LoadMods();
        throw new UserError("\"" + m.Name + "\" isn't there any more.");
    }

    public override Control View() {
        var menu = ModMenu();
        mg.RowTemplate.Height = 46;
        mg.MultiSelect = false;
        var no = mg.Columns[4];
        no.DisplayIndex = 0;
        no.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        no.Width = LogicalToDeviceUnits(104);
        no.DefaultCellStyle.Alignment = no.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        no.DefaultCellStyle.Font = new Font("Segoe UI Semibold", 12f);
        no.DefaultCellStyle.ForeColor = Ui.Hot;
        var mark = mg.Columns[5];
        mark.DisplayIndex = 3;
        mark.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        mark.Width = LogicalToDeviceUnits(46);
        var ver = mg.Columns[7];
        ver.DisplayIndex = 5;
        ver.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        ver.Width = LogicalToDeviceUnits(84);
        ver.DefaultCellStyle.Alignment = ver.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        ver.DefaultCellStyle.ForeColor = Ui.Dim;
        var size = mg.Columns[6];
        size.DisplayIndex = 6;
        size.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        size.Width = LogicalToDeviceUnits(80);
        size.DefaultCellStyle.Alignment = size.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        size.DefaultCellStyle.ForeColor = Ui.Dim;
        var added = mg.Columns[8];
        added.DisplayIndex = 7;
        added.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        added.Width = LogicalToDeviceUnits(100);
        added.DefaultCellStyle.Alignment = added.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        added.DefaultCellStyle.ForeColor = Ui.Dim;
        mg.CanDrag = c => InOrder && c is not (0 or 5);
        mg.Nudged += by => TryAsync(() => Step1(by));
        modFind.TextChanged += (_, _) => ShowMods();
        mg.ColumnHeaderMouseClick += (_, e) => { if (e.Button == MouseButtons.Left) SortBy(e.ColumnIndex); };
        Heads();
        mg.Held = i => (mg.Rows[i].Tag as Mod)?.Name ?? "";
        mg.Moved += (a, to) => TryAsync(() => Reorder((Mod)mg.Rows[a].Tag, to));
        mg.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        mg.Columns[0].Width = LogicalToDeviceUnits(86);
        mg.CellPainting += (_, e) => {
            if (e.RowIndex < 0 && e.ColumnIndex == 5) {
                PaintSwordHead(e);
                return;
            }
            if (e.RowIndex >= 0 && e.ColumnIndex == 0 && e.Value is string v)
                Ui.PaintSwitch(e, v == "On", DeviceDpi / 96f);
            if (e.RowIndex >= 0 && e.ColumnIndex == 5 && e.Value is "!")
                ClashMark.PaintMark(e, DeviceDpi / 96f);
        };
        mg.CellMouseEnter += (_, e) => {
            if (!mg.Dragging)
                mg.Cursor = e.RowIndex < 0 || e.RowIndex >= 0 && e.ColumnIndex == 5 && mg.Rows[e.RowIndex].Cells[5].Value is "!"
        ? Cursors.Hand : Cursors.Default;
        };
        mg.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right) missed = mg.HitTest(e.X, e.Y).RowIndex < 0; };
        mg.CellMouseDown += (_, e) => { if (e.Button == MouseButtons.Right && e.RowIndex >= 0) mg.CurrentCell = mg.Rows[e.RowIndex].Cells[1]; };
        mg.ContextMenuStrip = menu;
        mg.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 5) TryAsync(Flip); };
        mg.CellClick += (_, e) => {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0)
                TryAsync(Flip);
            if (e.RowIndex >= 0 && e.ColumnIndex == 5 && mg.Rows[e.RowIndex].Cells[5].Value is "!")
                TryAsync(() => ShowClashes((Mod)mg.Rows[e.RowIndex].Tag));
        };
        mg.Columns[3].Visible = false;
        pane.Width = LogicalToDeviceUnits(300);
        pane.Picked += (k, raw) => TryAsync(() => ChangeKey(k, raw));
        pane.AddOne += () => TryAsync(AddKeyTo);
        pane.Rename += () => TryAsync(RenameMod);
        var beside = new Panel();
        beside.Controls.Add(mg);
        beside.Controls.Add(pane);
        bool filling2 = false;
        mg.CellClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex is not (0 or 5)) Try(() => { Sel(); ShowKeys(true); }); };
        mg.CurrentCellChanged += (_, _) => {
            if (filling2 || !pane.Visible || showing)
                return;
            filling2 = true;
            main.BeginInvoke(() => { filling2 = false; ShowKeys(false); });
        };
        KeepColumns();
        mg.Columns[1].MinimumWidth = LogicalToDeviceUnits(140);
        mg.Columns[2].MinimumWidth = LogicalToDeviceUnits(56);
        mg.SizeChanged += (_, _) => FitColumns();
        return ModsLayout(beside);
    }

    // headings can be dragged left and right, and stay where they were put
    void KeepColumns() {
        if (s.Columns.Order().SequenceEqual(Enumerable.Range(0, mg.Columns.Count)))
            for (int i = 0; i < s.Columns.Count; i++)
                mg.Columns[s.Columns[i]].DisplayIndex = i;
        mg.AllowUserToOrderColumns = true;
        bool waiting = false;
        // one move shifts several columns, so they are saved once, after all of them
        mg.ColumnDisplayIndexChanged += (_, _) => {
            if (waiting || !main.IsHandleCreated)
                return;
            waiting = true;
            main.BeginInvoke(() => {
                waiting = false;
                Try(() => {
                    s.Columns = mg.Columns.Cast<DataGridViewColumn>().OrderBy(c => c.DisplayIndex).Select(c => c.Index).ToList();
                    s.Save();
                });
            });
        };
    }

    // where there isn't room, as beside the keys, the extra columns step aside so the names stay readable
    void FitColumns() {
        var c = mg.Columns;
        int room = mg.ClientSize.Width - c[4].Width - c[0].Width - c[5].Width - c[1].MinimumWidth - c[2].MinimumWidth;
        foreach (var x in new[] { c[6], c[7], c[8] }) {   // size, version, date: the last goes first
            bool fits = room >= x.Width;
            x.Visible = fits;
            room = fits ? room - x.Width : -1;
        }
    }

    void PickMod() {
        using var d = new OpenFileDialog { Filter = "Mod archives|*.zip;*.rar;*.7z" };
        if (d.ShowDialog(main) == DialogResult.OK) {
            var f = d.FileName;
            TryAsync(() => Install(f));
        }
    }

    async Task Empty() {
        var l = Mods.Gone(s);
        if (l.Count == 0)
            throw new UserError("There are no removed mods to delete.");
        if (!Ask("Delete " + (l.Count == 1 ? "this removed mod" : "these " + l.Count + " removed mods") + " for good?\n\n• "
            + string.Join("\n• ", l.Take(20).Select(Path.GetFileName)) + (l.Count > 20 ? "\n• and " + (l.Count - 20) + " more" : "") + "\n\nThis can't be undone."))
            return;
        try {
            await Work(() => Mods.Purge(s, l));
        } finally { LoadMods(); }
    }

    async Task Reorder(Mod m, int to) {
        await Work(() => Order.Place(s, m, to));
        await Changed(m.Dir);
    }

    async Task Step1(int by) {
        var m = Sel();
        int a = mods.IndexOf(m);
        if (a >= 0 && a + by >= 0 && a + by < mods.Count)
            await Reorder(m, a + by);
    }

    // after everything that changes a mod: the files put in order once, then the list, then the game
    public async Task Changed(string dir = null) {
        bool live = hunter is { CanReload: true };
        try {
            await Work(() => {
                if (live)
                    Mods.Fix(s);
                Order.Apply(s);
            });
        } finally { LoadMods(dir); }   // the folders may have changed already, so the list has to follow
        if (live)
            await Tell();
    }

    // a change to one mod, and all that follows from it. change returns the folder the mod is in afterwards
    async Task Alter(Func<string> change) {
        string dir = null;
        await Work(() => dir = change());
        await Changed(dir);
    }

    public async Task Install(string f) {
        if (f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) {
            Change.TakeShape(f);
            return;
        }
        (List<string> n, List<string> k) = (null, null);
        await Work(() => { (n, k) = Mods.Install(s, f); Order.Apply(s); });
        Go("My mods");
        LoadMods(Path.Combine(Mods.Root(s), n[^1]));
        TryAsync(Reload);
        Say("Added: " + string.Join(", ", n) + (k.Count > 0 ? "\n\nLeft out, not safe:\n" + string.Join("\n", k.Take(12)) : ""));
    }

    // the same mod stays selected, by its folder; two groups can hold mods with the same name
    public void LoadMods(string pick = null) {
        if (!Game.Running || Mods.CanReload()) {
            var named = Mods.Straighten(s);
            if (named.Count > 0)
                Say("Renamed so Windows can open it: " + string.Join(", ", named));
        }
        int gone = Mods.Gone(s).Count;
        empty.Visible = gone > 0;
        empty.Line = gone + " to delete for good";
        bool asked = pick != null;
        pick ??= (mg.CurrentRow?.Tag as Mod)?.Dir;
        mods = Mods.List(s);
        Measure();
        clashes = Conflicts.Find(s, mods);
        if (asked && modFind.Text != "" && mods.FirstOrDefault(m => m.Dir.Equals(pick, StringComparison.OrdinalIgnoreCase)) is { } hidden && !Matches(hidden))
            modFind.Text = "";
        ShowMods(pick);
    }

    readonly KeyPane pane = new();

    // opens on a click; while it's open it follows whichever mod is selected
    void ShowKeys(bool open) {
        if (!open && !pane.Visible)
            return;
        if (mg.CurrentRow?.Tag is Mod m && Directory.Exists(m.Dir))
            pane.Show(m, ModKeys.Read(s, m));
        else
            pane.Shut();
    }

    async Task ChangeKey(ModKey k, string raw) {
        var m = mods.FirstOrDefault(x => x.Dir.Equals(pane.Shown, StringComparison.OrdinalIgnoreCase));
        if (m == null)
            return;
        var press = Mods.Nice(raw);
        var used = mods.Where(o => o.On && o != m && o.RawKeys.Contains(press, StringComparer.OrdinalIgnoreCase)).Select(o => "\"" + o.Name + "\"").ToList();
        if (ModKeys.Read(s, m).Any(x => (x.File != k.File || x.Line != k.Line) && x.Press.Equals(press, StringComparison.OrdinalIgnoreCase)))
            used.Insert(0, "another setting of this mod");
        if (used.Count > 0 && !Ask(press + " is already used by " + string.Join(" and ", used) + ". Use it anyway?"))
            return;
        await Work(() => ModKeys.Change(m, k, raw));
        await Reload();
        pane.Note(m.Dir, "Saved" + (KeyNames.Common(raw) ? ". The game may use " + press + " too." : ""));
        LoadMods(m.Dir);
    }
}
