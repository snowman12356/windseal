namespace WwmTool;

// Add far LOD: every picture that could be the far one, from the other grabs and from the screen, and the person picks. What clearly has
// this set's pictures on it is found by itself and picked already
public class FarWindow : InkWindow {
    // what the window needs from step 2
    public class Needs {
        public Settings S;
        public string Set;
        public Func<List<uint>> Now;             // what's on screen, without what's in the set; null when the game isn't read
        public Func<uint, Bitmap> Picture;
        public Action<List<uint>> Pictures;      // asks for the small pictures of these
        public Action<List<uint>> Show;          // points them out in the game
    }

    readonly Needs n;
    readonly Label info = Ui.Txt("", true, 10f);
    readonly WaitBar wait = new() { Dock = DockStyle.Top, Below = 10 };
    public readonly Tiles Wall = new() { Dock = DockStyle.Fill, Each = true };
    readonly AntdUI.Checkbox live = Ui.Chk("Only what's on screen now");
    readonly AntdUI.Button use;
    readonly List<string> had;                                  // the far LOD the set has already
    readonly List<FarLod.Found> found = new();                  // from the other grabs
    readonly List<uint> screen = new();
    readonly Dictionary<string, Bitmap> small = new();
    readonly System.Windows.Forms.Timer look = new() { Interval = 700 };
    HashSet<string> now = new();
    bool touched, filling;
    volatile bool closed;
    readonly Queue<Func<Task>> jobs = new();

    // files are read until this ends: nothing may be moved before
    public Task Quiet { get; private set; } = Task.CompletedTask;

    HashSet<string> Picked => Wall.Chosen;
    public List<FarLod.Found> Grabs => found.Where(f => Picked.Contains(f.Id)).ToList();
    public List<uint> Live => screen.Where(m => Picked.Contains(m.ToString("x8")) && !found.Any(f => f.Id == m.ToString("x8"))).ToList();
    public List<string> Out => had.Where(x => !Picked.Contains(x)).ToList();

    // which folder to look in; null when that was closed. A test answers it by itself
    public static Func<IWin32Window, string, string> AskFolder = (o, at) => {
        using var d = new FolderBrowserDialog { Description = "The grab of the far LOD", UseDescriptionForTitle = true, SelectedPath = at };
        return d.ShowDialog(o) == DialogResult.OK ? d.SelectedPath : null;
    };

    public FarWindow(Needs needs) : base("Add far LOD") {
        n = needs;
        MinimizeBox = ShowIcon = false;
        had = FarLod.Load(n.Set).Select(q => q.Far).Distinct().ToList();
        var top = Heading("Click its far-away pictures", info);
        use = Ui.Btn("Use these", (_, _) => DialogResult = DialogResult.OK, true);
        live.Visible = n.Now != null;
        live.CheckedChanged += (_, _) => Fill();
        var foot = Ui.Bar(use, Ui.Btn("Pick nothing", (_, _) => Wall.Pick(Array.Empty<string>())), Ui.Btn("From a folder…", (_, _) => {
            if (AskFolder(this, n.S.Textures) is { } d)
                From(d);
        }), live);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        var room = new Panel { Dock = DockStyle.Fill, Padding = new(U(14), U(4), U(6), 0) };
        room.Controls.Add(Wall);
        room.Controls.Add(wait);
        Controls.Add(room);
        Controls.Add(top);
        Controls.Add(foot);
        Wall.Title = a => n.S.Label(a.Ib);
        Wall.Mark = a => had.Contains(a.Id) ? "Far LOD of this" : found.Any(f => f.Id == a.Id && f.Same) ? "Has your pictures" : null;
        Wall.Under = a => found.FirstOrDefault(f => f.Id == a.Id) is { } f ? Path.GetFileName(f.Grab) : now.Contains(a.Id) ? "On screen now" : "Out of view";
        Wall.Picture = a => small.GetValueOrDefault(a.Id) ?? n.Picture?.Invoke(a.Ib);
        Wall.Picked += () => {
            touched |= !filling;
            Count();
            n.Show?.Invoke(Wall.Selected.Where(a => now.Contains(a.Id)).Select(a => a.Ib).ToList());
        };
        look.Tick += (_, _) => Look();
        Shown += (_, _) => {
            Look();
            if (n.Now != null)
                look.Start();
            Read(() => FarLod.Others(n.S, n.Set));
        };
        FormClosed += (_, _) => {
            closed = true;
            look.Stop();
        };
        Fit(900, 760, 560, 460);
        filling = true;
        Fill();
        Wall.Pick(had);
        filling = false;
        Count();
    }

    static Asset Tile(string id) => new() { Id = id, Ib = Convert.ToUInt32(id, 16) };

    // those that clearly match come first, but only until something was clicked: after that nothing moves under the mouse
    void Fill() {
        var l = had.Concat(found.OrderByDescending(f => f.Same && !touched).Select(f => f.Id)).Concat(screen.Select(m => m.ToString("x8"))).Distinct();
        if (live.Checked)
            l = l.Where(x => now.Contains(x) || Picked.Contains(x));
        var ids = l.ToList();
        if (!ids.SequenceEqual(Wall.Items.Select(a => a.Id)))
            Wall.Set(ids.Select(Tile).ToList(), keep: true);
        Wall.Invalidate();
    }

    void Count() {
        int k = Picked.Count, same = found.Count(f => f.Same && Picked.Contains(f.Id));
        use.Enabled = !Picked.SetEquals(had);
        info.Text = k == 0 ? "What the game shows of it from very far away. Often one sheet with everything on it."
            : k + " picked" + (same > 0 ? ", " + same + (same == 1 ? " has" : " have") + " your pictures on it" : "") + ". Click one again to leave it out.";
    }

    void Look() {
        if (n.Now == null)
            return;
        var l = n.Now();
        now = l.Select(m => m.ToString("x8")).ToHashSet();
        var have = screen.ToHashSet();
        screen.AddRange(l.Where(m => !have.Contains(m)));   // new ones at the end, so nothing moves under the mouse
        Fill();
        n.Pictures?.Invoke(Wall.Seen().Where(a => now.Contains(a.Id) && !small.ContainsKey(a.Id)).Select(a => a.Ib).ToList());
    }

    void From(string folder) {
        touched = true;
        Read(() => FarLod.Others(n.S, n.Set, folder), true);
    }

    // one after the other: lists what's there, makes the small pictures, then compares each with this set
    void Read(Func<List<FarLod.Found>> what, bool must = false) {
        jobs.Enqueue(() => Go(what, must));
        if (Quiet.IsCompleted)
            Quiet = All();
    }

    async Task All() {
        while (!closed && jobs.TryDequeue(out var j))
            await j();
        if (!closed)
            wait.Done();
    }

    async Task Go(Func<List<FarLod.Found>> what, bool must) {
        try {
            wait.Say("Looking through your grabs…");
            var add = await Task.Run(() => {
                var l = what();
                foreach (var id in had.Where(x => !small.ContainsKey(x)).ToList())
                    l.Insert(0, new() { Id = id, Png = Sets.Find(n.Set, id + "_t00.png") });
                return l;
            });
            if (closed)
                return;
            var fresh = add.Where(f => f.Grab != null && !found.Any(x => x.Id == f.Id)).ToList();
            found.AddRange(fresh);
            Fill();
            if (must && fresh.Count == 0)
                MessageBox.Show(this, "That folder has no grabbed mesh that isn't here already.", Text);
            var bare = add.Where(f => !small.ContainsKey(f.Id)).ToList();
            int k = 0;
            foreach (var f in bare) {
                wait.Say("Reading the pictures…", k++, bare.Count);
                var b = await Task.Run(() => {
                    try {
                        return File.Exists(f.Png) ? Thumbs.Flat(f.Png) : null;
                    } catch (Exception e) when (OwnPictures.Unreadable(e)) {
                        Log.Once("No small picture of " + f.Png, e);
                        return null;
                    }
                });
                if (closed) {
                    b?.Dispose();
                    return;
                }
                if (b != null)
                    small[f.Id] = b;
                Wall.Invalidate();
            }
            for (k = 0; k < fresh.Count; k++) {
                wait.Say("Finding the ones with your pictures on them…", k, fresh.Count);
                var f = fresh[k];
                await Task.Run(() => FarLod.Match(n.Set, f));
                if (closed)
                    return;
                if (!f.Same)
                    continue;
                if (!touched) {
                    filling = true;
                    Fill();
                    Wall.Pick(Picked.Append(f.Id).ToList());
                    Wall.Top_();
                    filling = false;
                }
                Wall.Invalidate();
                Count();
            }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Couldn't look through the grabs", e); }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            closed = true;
            look.Dispose();
            foreach (var b in small.Values)
                b.Dispose();
            small.Clear();
        }
        base.Dispose(disposing);
    }
}
