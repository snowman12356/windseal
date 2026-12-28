using System.Runtime.InteropServices;
namespace WwmTool;

// The Library: collect what the game draws, and use it
public sealed class LibraryPage : Page {
    public LibraryPage(MainForm m) : base(m) { }

    public override void Open() => TryAsync(LoadLibrary);
    public override bool Key(Keys key) => Ui.FindKey(libFind, key);

    List<Asset> SortAssets(List<Asset> l) {
        switch (libSort.SelectedIndex) {
            case 1:
                return l.OrderBy(a => !s.Names.ContainsKey(a.Ib.ToString("x8"))).ThenBy(a => s.Label(a.Ib), StringComparer.OrdinalIgnoreCase)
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

    readonly Tiles wall = new();
    List<Asset> assets = new();
    public bool collecting;
    int gained, run;
    Task collector = Task.CompletedTask;   // the last one started. After a stop it still finishes what it was reading
    readonly Label libInfo = Ui.Txt("", true);

    readonly TextBox libFind = new() {
        BackColor = Ui.Card, ForeColor = Ui.Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Search by name or ID",
        Font = new Font("Segoe UI", 11f),
        Margin = new(0, 8, 14, 0)
    };

    readonly AntdUI.Select libSort = Ui.Sorter("Newest first", "Name", "Biggest first", "Changed by a mod");
    readonly AntdUI.Checkbox libNow = Ui.Chk("On screen now");
    AntdUI.Button collect, use, swap, inBlender, showIt, libName, libDelete;
    HashSet<uint> nowDrawn = new();
    string libNote = "", libShown;

    public override Control View() {
        libFind.Width = LogicalToDeviceUnits(210);
        collect = Ui.InkBtn("Start collecting", (_, _) => TryAsync(Collect), true);
        use = Ui.InkBtn("Use it  →", (_, _) => TryAsync(async () => { await UseAssets(); }), true);
        swap = Ui.InkBtn("Swap its picture…",
            (_, _) => {
                using var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp" };
                if (d.ShowDialog(main) != DialogResult.OK)
                    return;
                var f = d.FileName;
                TryAsync(() => SwapPicture(One(), f));
            });
        inBlender = Ui.InkBtn("Edit in Blender", (_, _) => TryAsync(async () => { if (await UseAssets()) Change.OpenBlender(); }));
        showIt = Ui.InkBtn("Blink it in the game", (_, _) => TryAsync(ShowInGame));
        libName = Ui.InkBtn("Name it…", (_, _) => Try(() => { if (NameThing(One().Ib.ToString("x8"))) ShowAssets(); }));
        libDelete = Ui.InkBtn("Delete…",
            (_, _) => TryAsync(async () => {
                var l = wall.Selected;
                if (!Ask("Delete " + (l.Count == 1 ? "\"" + s.Label(l[0].Ib) + "\"" : l.Count + " things") + " from your library?"))
                    return;
                try {
                    await Work(() => Library.Delete(s, l));
                } finally {
                    foreach (var a in l)
                        wall.Forget(a.Id);
                    await LoadLibrary();
                }
            }));
        wall.Title = a => s.Label(a.Ib);
        wall.Mark = a => mods.FirstOrDefault(m => m.On && m.Meshes.Contains(a.Ib)) is { } m ? "Changed by " + m.Name : null;
        wall.Picked += LibraryButtons;
        wall.Opened += () => TryAsync(async () => { await UseAssets(); });
        libFind.TextChanged += (_, _) => ShowAssets();
        libSort.SelectedIndexChanged += (_, _) => ShowAssets();
        libSort.Size = LogicalToDeviceUnits(new Size(178, 36));
        libNow.CheckedChanged += (_, _) => { libShown = null; ShowAssets(); };
        // the same title and search as My mods; only the next thing to press is red
        int U(int n) => LogicalToDeviceUnits(n);
        var title = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Height = U(40), Margin = new(0) };
        title.ColumnStyles.Add(new(SizeType.Percent, 100));
        title.ColumnStyles.Add(new(SizeType.Absolute, U(230)));
        title.RowStyles.Add(new(SizeType.Percent, 100));
        libFind.PlaceholderText = "Search";
        libFind.Width = U(220);
        libFind.Margin = new(U(10), U(6), 0, 0);
        title.Controls.Add(new PartName("Your library"), 0, 0);
        title.Controls.Add(libFind, 1, 0);
        return Ui.Stack(title, Ui.Bar(collect, Ui.SortLabel(), libSort, libNow), libInfo, Ui.Bar(use, swap, inBlender, showIt, libName, libDelete), wall);
    }

    Asset One() {
        var l = wall.Selected;
        return l.Count == 1 ? l[0] : throw new Exception("Pick one thing in the library first.");
    }

    public async Task LoadLibrary() {
        mods = Mods.List(s);
        assets = await Task.Run(() => Library.List(s));
        libShown = null;
        ShowAssets();
    }

    void ShowAssets() {
        var q = libFind.Text.Trim();
        var l = assets.Where(a => (q == "" || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Label(a.Ib).Contains(q, StringComparison.OrdinalIgnoreCase))
            && (!libNow.Checked || nowDrawn.Contains(a.Ib)))
            .ToList();
        l = SortAssets(l);
        var key = string.Join(",", l.Select(a => a.Id));
        if (key != libShown) {
            libShown = key;
            wall.Set(l);
        } else
            wall.Invalidate();
        LibraryButtons();
    }

    void LibraryButtons() {
        int n = wall.Selected.Count;
        collect.Text = collecting ? "Stop collecting" : "Start collecting";
        Ui.Primary(collect, !collecting && n == 0);
        use.Visible = libDelete.Visible = n > 0;
        swap.Visible = inBlender.Visible = libName.Visible = n == 1;
        showIt.Visible = n > 0 && Live.Active && hunter?.Connected == true;
        use.Text = n > 1 ? "Use these " + n + "  →" : "Use it  →";
        libInfo.Text = collecting ? "Collected " + gained + ". " + libNote : libNote != "" ? libNote : assets.Count == 0
            ? "Empty. Play with mods, then press Start collecting." : assets.Count.ToString("N0") + (assets.Count == 1 ? " thing" : " things");
    }

    public override void Look() {
        if (Live.Active && hunter.Connected)
            nowDrawn = hunter.Meshes(true).Select(m => m.Ib).ToHashSet();
        else
            nowDrawn = new();
        if (libNow.Checked)
            ShowAssets();
        else
            LibraryButtons();
    }

    async Task Collect() {
        if (collecting) {
            collecting = false;
            LibraryButtons();
            return;
        }
        if (!Library.Room(s))
            throw new Exception("There's less than 5 GB free on that drive. Make some room, or pick another place for the library in Tools.");
        if (!Live.GoLive())
            return;
        collecting = true;
        int mine = ++run;
        var before = collector;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        collector = done.Task;
        gained = 0;
        libNote = "";
        LibraryButtons();
        var tries = new Dictionary<uint, int>();
        string why = "";
        try {
            await before;   // two at a time would delete each other's files
            var have = assets.Select(a => Convert.ToUInt32(a.Id, 16)).ToHashSet();   // a changed mesh is collected again
            await Task.Run(() => { Directory.CreateDirectory(s.Library); Library.Sweep(s); });
            while (collecting && mine == run && Live.Active) {
                if (!hunter.Connected) {
                    why = "The game closed.";
                    break;
                }
                if (!Library.Room(s)) {
                    why = "Stopped, less than 5 GB free.";
                    break;
                }
                // a mesh an active mod changes would be saved with the mod's pictures on it, so those wait
                var left = hunter.Meshes(true).Where(m => m.Known && m.Rows.Any(r => r.Ps != 0) && !have.Contains(m.Ib) && tries.GetValueOrDefault(m.Ib) < 3)
                    .ToList();
                int modded = left.RemoveAll(m => mods.Any(x => x.On && x.Meshes.Contains(m.Ib)));
                var todo = left.OrderBy(m => tries.GetValueOrDefault(m.Ib)).ThenByDescending(m => m.Indices).ToList();
                libNote = todo.Count == 0 ? "All on screen saved" + (modded > 0 ? ", except " + modded + " your mods change." : ".") : todo.Count + " waiting.";
                if (On("Library"))
                    LibraryButtons();
                if (todo.Count == 0) {
                    await Task.Delay(500);
                    continue;
                }
                var ib = todo[0].Ib;
                tries[ib] = tries.GetValueOrDefault(ib) + 1;
                var part = Path.Combine(s.Library, ib.ToString("x8") + ".part");
                Asset got = null;
                if (Directory.Exists(part))
                    await Task.Run(() => Mods.Delete(part));
                await Live.Reading.WaitAsync();
                int n;
                try {
                    n = Live.Active ? await hunter.Export(ib, part) : -1;
                } finally { Live.Reading.Release(); }
                if (n >= 0)
                    try {
                        got = await Task.Run(() => Library.Add(s, ib, part));
                    } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or ExternalException) {
                        Log.Error("Couldn't add " + ib.ToString("x8") + " to the library", e);
                        if (!Library.Room(s))
                            continue;
                    }
                if (got != null) {
                    have.Add(ib);
                    gained++;
                    assets.Insert(0, got);
                    wall.Forget(got.Id);
                    ShowAssets();
                } else
                    SafeFile.Remove(part);
            }
        } finally {
            done.SetResult();
            if (mine == run)
                collecting = false;
            if (mine == run && !main.IsDisposed) {
                libNote = (why + " Collected " + gained + (gained == 1 ? " new thing." : " new things.")).Trim();
                LibraryButtons();
            }
        }
    }

    async Task<bool> UseAssets() {
        var l = wall.Selected;
        if (l.Count == 0)
            throw new Exception("Pick something in the library first.");
        if (l.Count > 12)
            throw new Exception("That's a lot at once. Pick up to 12 things.");
        string d = null;
        await Work(() => d = Library.Use(s, l, Find.SetDir(l.Select(a => a.Ib).ToList())));
        Change.OpenSet(d);
        return true;
    }

    async Task ShowInGame() {
        var l = wall.Selected.Select(a => a.Ib).ToHashSet();
        var seen = hunter.Meshes(true).Select(m => m.Ib).ToHashSet();
        if (!l.Overlaps(seen))
            throw new Exception("The game isn't drawing it right now.");
        Live.Blink = l;
        hunter.Blink(Live.Blink.Contains);
        await Task.Delay(5000);
        if (ReferenceEquals(Live.Blink, l)) {
            Live.Blink = new();
            if (Live.Active)
                hunter.Blink(_ => false);
        }
    }

    public async Task SwapPicture(Asset a, string picture) {
        var by = Mods.List(s).FirstOrDefault(m => m.On && m.Meshes.Contains(a.Ib));
        Mod into = null;
        if (by != null && by.Meshes.Distinct().Count() == 1 && File.Exists(Path.Combine(by.Dir, "t00.dds"))) {
            if (!Ask("\"" + by.Name + "\" already changes this. Update that mod?\n\nThe old picture is kept in Backups."))
                return;
            into = by;
        }
        string name = null;
        await Work(() => name = Library.Swap(s, a, picture, into));
        mods = Mods.List(s);
        ShowAssets();
        bool r = await Reload();
        Say(r ? "Done, live in the game" : "Done");
    }

    // a picture dropped on the library goes on the thing under the mouse, or else on the one that's selected
    public Asset DropTarget(string f, Point screen) => On("Library") && MainForm.IsPicture(f) ? wall.At(wall.PointToClient(screen)) ?? One() : null;
}
