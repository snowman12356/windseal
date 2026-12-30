using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json;
using Button = AntdUI.Button;
using CheckBox = AntdUI.Checkbox;
namespace WwmTool;

// Step 2: change its pictures, its shape, or hide parts of it
public sealed partial class ChangeStep : Part {
    public ChangeStep(MainForm m) : base(m) { }

    Button hideParts, glbBtn, farBtn;
    readonly FlowLayoutPanel gal = new() { AutoScroll = true, BackColor = Ui.Bg };
    readonly Label texInfo = Ui.Txt("", true);
    readonly AntdUI.Select sets = Ui.PickOnly(new() { List = true, Width = 360, Height = 42, Margin = new(0, 0, 8, 8) });
    public string setDir;
    public bool fromMod;
    FlowLayoutPanel shapeBar;
    readonly Label shapeInfo = Ui.Txt(""), farInfo = Ui.Txt("", true);
    readonly WaitBar farBar = new() { Below = 8 };   // while it looks for the far-away versions, or reads one
    readonly CheckBox useShape = Ui.Chk("Use my edited shape");
    readonly CheckBox allPics = Ui.Chk("Show everything");
    DateTime shapeSeen;
    bool shapeOk;

    public Panel View() {
        sets.Size = LogicalToDeviceUnits(new Size(250, 38));   // the smallest window has room for one row of each
        sets.SelectedIndexChanged += (_, _) => LoadGallery((sets.SelectedValue as SetItem)?.Dir);
        var view = Ui.Stack(Ui.Bar(sets, Ui.InkBtn("Next  →", (_, _) => Make.Step(3), true),
            Ui.InkBtn("Open folder", (_, _) => Try(() => { Directory.CreateDirectory(s.Textures); Shell.Open(Directory.Exists(setDir) ? setDir : s.Textures); })),
            Ui.InkBtn("Remove these", (_, _) => TryAsync(RemoveSet)), Ui.InkBtn("Start over", (_, _) => Try(Make.StartOver))),
            shapeBar = Ui.Bar(hideParts = Ui.InkBtn("Hide parts…", (_, _) => Try(HideParts)), Ui.InkBtn("Edit its shape in Blender", (_, _) => Try(OpenBlender)),
                farBtn = Ui.InkBtn("Add far LOD…", (_, _) => TryAsync(AddFarLod)),
                glbBtn = Ui.InkBtn("Use a .glb file…",
                    (_, _) => {
                        using var d = new OpenFileDialog { Filter = "Blender export|*.glb" };
                        if (d.ShowDialog(main) == DialogResult.OK)
                            Try(() => TakeShape(d.FileName));
                    })),
            shapeInfo, farBar, farInfo, Ui.Bar(allPics, useShape, texInfo), gal);
        shapeInfo.Padding = new(0, 0, 0, LogicalToDeviceUnits(8));
        texInfo.Margin = new(0, LogicalToDeviceUnits(14), 0, 0);   // level with the ticks before it
        glbBtn.Visible = false;
        allPics.CheckedChanged += (_, _) => ShowCards();
        return view;
    }

    string shownSet;

    public void OpenSet(string d) {
        setDir = d;
        Make.stepNow = 2;
        Go("Make a mod");
    }

    // the whole picture set goes to the Recycle Bin, so a wrong click can be undone
    async Task RemoveSet() {
        var dir = setDir ?? throw new UserError("There's no picture set to remove.");
        if (!Directory.Exists(dir)) {
            LoadGallery(null);
            LoadSets(null);
            return;
        }
        if (!Folders.Within(dir, s.Textures) || Folders.Within(s.Textures, dir))
            throw new UserError("These pictures aren't in your pictures folder, so they're left alone.");
        if (!Ask("Remove the pictures \"" + Path.GetFileName(dir) + "\"?\n\nThey go to the Recycle Bin."))
            return;
        LoadGallery(null);
        try {
            await Work(() => Bin.Send(dir));
        } finally { LoadSets(null); }
    }

    // which program it is, is kept beside Windseal, where a mod pack that's unzipped over it could bring its own. One that wasn't picked here is named first
    bool MayStart(string exe, string what) {
        if (Trust.Program(exe))
            return true;
        if (!AskWindow.Say(main, "Start this program?", exe + "\n\nIt's set as your " + what + ". If you didn't pick it in Tools, a mod may have.", "Start it", "Cancel"))
            return false;
        Trust.AddProgram(exe);
        return true;
    }

    public void OpenBlender() {
        if (setDir == null || !File.Exists(Shapes.Out(setDir)))
            throw new UserError("There's no shape in this set. Get the thing again in step 1.");
        var b = Shapes.FindBlender(s);
        if (b == null) {
            using var d = new OpenFileDialog { Filter = "blender.exe|blender.exe", Title = "Find blender.exe" };
            if (d.ShowDialog(main) != DialogResult.OK)
                return;
            b = s.Blender = d.FileName;
            Trust.AddProgram(b);
            s.Save();
        }
        if (b == s.Blender && !MayStart(b, "Blender"))
            return;
        var py = Path.Combine(setDir, "open in blender.py");
        IniText.Write(py, Shapes.Script(setDir));
        var i = new ProcessStartInfo(b) { UseShellExecute = false };
        i.ArgumentList.Add("--python");
        i.ArgumentList.Add(py);
        Process.Start(i);
    }

    public void TakeShape(string f) {
        if (setDir == null || !Directory.Exists(Path.Combine(setDir, "shape")))
            throw new UserError("Pick the set this shape belongs to in step 2 first.");
        Shapes.Take(setDir, f);
        Make.stepNow = 2;
        Go("Make a mod");
        shapeSeen = default;
        LookAtShape();
    }

    // notices when Blender sends a shape back, and checks it right away
    public void LookAtShape() {
        bool has = setDir != null && File.Exists(Shapes.Out(setDir));
        shapeBar.Visible = shapeInfo.Visible = has;
        if (!has) {
            shapeOk = useShape.Visible = false;
            return;
        }
        LookAtHidden();
        var f = new FileInfo(Shapes.Back(setDir));
        useShape.Visible = f.Exists;
        if (!f.Exists) {
            shapeOk = false;
            shapeSeen = default;
            shapeInfo.ForeColor = Ui.Dim;
            shapeInfo.Text = "In Blender, press Send to Windseal when done.";
            return;
        }
        if (f.LastWriteTime == shapeSeen)
            return;
        shapeSeen = f.LastWriteTime;
        string d = setDir;
        TryAsync(async () => {
            shapeInfo.ForeColor = Ui.Dim;
            shapeInfo.Text = "Checking the shape…";
            try {
                (int changed, List<string> notes) r = default;
                await Task.Run(() => r = Shapes.Try(d, Shapes.Back(d)));
                if (d != setDir)
                    return;
                shapeOk = r.changed > 0;
                useShape.Checked = shapeOk;
                shapeInfo.ForeColor = shapeOk ? Ui.Good : Ui.Dim;
                shapeInfo.Text = r.changed == 0 ? "Shape not changed yet"
            : "Shape ready: " + r.changed + (r.changed == 1 ? " part" : " parts") + " changed."
            + (r.notes.Count > 0 ? " " + string.Join(" ", r.notes.Take(3)) : "");
            } catch (Exception e) {
                Log.Told(e);
                if (d != setDir)
                    return;
                shapeOk = useShape.Checked = false;
                shapeInfo.ForeColor = Ui.Bad;
                shapeInfo.Text = Plain.Words(e);
            }
        });
    }

    record SetItem(string Dir) {
        public override string ToString() => Path.GetFileName(Dir);
    }

    bool closed;   // by Start over: no older set opens by itself until one is picked or made

    public void Close() {
        closed = true;
        allPics.Checked = false;
        sets.SelectedIndex = -1;
        sets.Text = "";
        LoadGallery(null);
    }

    public void LoadSets(string pick) {
        if (adding)
            return;
        pick ??= setDir;
        var l = Directory.Exists(s.Textures)
            ? Directory.GetDirectories(s.Textures).Where(Sets.HasSet).OrderByDescending(Directory.GetCreationTime).Select(d => new SetItem(d)).ToList() : new();
        if (setDir != null && setDir == shownSet && l.Select(x => x.Dir).SequenceEqual(sets.Items.OfType<SetItem>().Select(x => x.Dir))
            && l.Any(x => x.Dir == setDir))
            return; /* the same set is still open: keep what's ticked */
        sets.SelectedIndex = -1;
        sets.Text = "";
        sets.Items.Clear();
        sets.Items.AddRange(l.ToArray());
        int i = l.FindIndex(x => x.Dir.Equals(pick, StringComparison.OrdinalIgnoreCase));
        if (l.Count > 0 && (i >= 0 || !closed))
            sets.SelectedIndex = Math.Max(0, i);
        else
            LoadGallery(null);
    }

    // ---- a picture that was clicked: what it's on gets a colour in the game

    public HashSet<uint> Lit { get; private set; }   // null: none
    PictureCard litCard;
    string Hint => fromMod ? "Click a picture, edit it, save it." : "Click a picture to see it in the game. Double-click to edit it.";

    // the picture's own mesh, and the ones the game draws in its place from further away
    HashSet<uint> AtAnyDistance(uint m) => Sets.Same(setDir).FirstOrDefault(g => g.Count > 0 && g[0] == m) is { } g ? g.ToHashSet() : new() { m };

    void Light(PictureCard c) {
        bool off = litCard == c;
        Unlight();
        if (off)
            return;
        if (!Live.Active && (hunter is not { Connected: true } || !Live.GoLive())) {
            texInfo.Text = "Start the game with mods to see it there. Double-click to edit it.";
            return;
        }
        Lit = AtAnyDistance(c.Mesh);
        litCard = c;
        Find.PointOut(Lit.ToList());
        c.View.Parent.Invalidate();
        LookAtLit();
    }

    public void Unlight() {
        if (Lit == null)
            return;
        var c = litCard;
        bool mine = Live.Blink.SetEquals(Lit);
        Lit = null;
        litCard = null;
        if (mine)
            Find.PointOut(new());
        if (!c.View.IsDisposed)
            c.View.Parent.Invalidate();
        texInfo.Text = Hint;
    }

    // something else may have been pointed out since, or the game closed
    public void LookAtLit() {
        if (Lit == null)
            return;
        if (!Live.Active || !Live.Blink.SetEquals(Lit)) {
            Unlight();
            return;
        }
        var t = !hunter.OnScreen(Lit) ? "That isn't on screen in the game now." : hunter.InColour ? "It's yellow in the game now. Click it again to stop." : "It's blinking in the game now. Click it again to stop.";
        if (texInfo.Text != t)
            texInfo.Text = t;
    }

    public void LoadGallery(string d) {
        Unlight();
        setDir = shownSet = d;
        foreach (var c in gal.Controls.Cast<Control>().ToList()) {
            foreach (var q in c.Controls.OfType<PictureBox>())
                q.Image?.Dispose();
            c.Dispose();
        }
        gal.Controls.Clear();
        shapeSeen = default;
        useShape.Checked = false;
        fromMod = false;
        LookAtShape();
        LookAtFar();
        if (d == null) {
            texInfo.Text = closed && sets.Items.Count > 0 ? "Nothing picked yet. Go to step 1, or pick earlier pictures above." : "No pictures yet";
            return;
        }
        closed = false;
        var farLod = FarLod.All(d).Select(x => x.ToString("x8")).ToHashSet();
        var byHand = FarLod.Load(d).Where(x => x.Near == "").Select(x => x.Far).ToHashSet();   // nothing goes there by itself, so show them
        var far = Lods.Far(d).Select(x => x.ToString("x8")).Union(farLod).ToHashSet();
        var meshes = Sets.Cards(d).Select(x => Path.GetFileName(x).Split('_')[0]).Where(x => x.Length == 8 && !far.Contains(x)).Distinct().ToList();
        foreach (var j in Sets.Cards(d))
            AddCard(j, meshes, far, farLod, byHand);
        texInfo.Text = Hint;
        ShowCards();
    }

    void AddCard(string j, List<string> meshes, HashSet<string> far, HashSet<string> farLod = null, HashSet<string> byHand = null) {
        bool many = meshes.Count > 1;
        try {
            var p = Path.ChangeExtension(j, ".png");
            var note = PictureNote.Of(p);
            int t = note.FromGame ? note.Slot : -1;
            fromMod = t < 0;
            bool ed = File.GetLastWriteTime(p) > File.GetLastWriteTime(j).AddSeconds(3);
            var card = new Panel { Size = new(204, 272), BackColor = Ui.Card, Margin = new(0, 0, 12, 12) };
            var pb = new PictureBox { Bounds = new(8, 8, 188, 188), Cursor = Cursors.Hand, BackColor = Ui.Bg };
            void Edit() => Try(() => {
                if (s.Paint != "" && File.Exists(s.Paint)) {
                    if (!MayStart(s.Paint, "paint program"))
                        return;
                    var i = new ProcessStartInfo(s.Paint) { UseShellExecute = false };
                    i.ArgumentList.Add(p);
                    Process.Start(i);
                } else
                    Shell.Open(p);
            });
            var mh = note.Mesh;
            bool known = uint.TryParse(mh, System.Globalization.NumberStyles.HexNumber, null, out var ib);
            if (t < 0 || !known)   // a mod's own picture doesn't say what it's on
                pb.Click += (_, _) => Edit();
            else {
                pb.Click += (_, _) => Try(() => Light((PictureCard)card.Tag));
                pb.DoubleClick += (_, _) => Edit();
            }
            card.Paint += (_, e) => {
                if (litCard != card.Tag)
                    return;
                using var edge = new Pen(Ui.Hot, LogicalToDeviceUnits(3)) { Alignment = PenAlignment.Inset };
                e.Graphics.DrawRectangle(edge, 0, 0, card.Width - 1, card.Height - 1);
            };
            var kind = t == 0 ? "Colour" : t == 11 ? "Makeup colour" : TextureFile.Hint(t) is { Length: > 0 } h ? char.ToUpper(h[2]) + h[3..^1] : "Other (t" + t + ")";
            var part = farLod?.Contains(mh) == true ? ", far LOD" : far.Contains(mh) ? ", LOD" : !many || mh == "" ? "" : s.Names.TryGetValue(mh, out var pn) ? ", " + pn : ", part " + (meshes.IndexOf(mh) + 1);
            bool usual = t < 0 || (t is 0 or 11 && note.W > 16 && (!far.Contains(mh) || byHand?.Contains(mh) == true));
            var cb = new CheckBox {
                Text = t < 0 ? Path.GetFileNameWithoutExtension(p) : kind + part, Tag = p, Bounds = new(6, 198, 194, 34), ForeColor = Ui.Fg,
                Checked = ed
            };
            tip.SetToolTip(cb, cb.Text + (t < 0 ? "" : "   (t" + t + " " + mh + ")"));
            card.Tag = new PictureCard {
                Png = p, Usual = usual, Seen = File.GetLastWriteTime(p), Box = cb,
                Info = new Label { Text = note.W + " × " + note.H, Bounds = new(10, 234, 190, 28) }, View = pb,
                Made = File.GetLastWriteTime(j), Mesh = ib
            };
            var lb = ((PictureCard)card.Tag).Info;
            lb.Text += ed ? "   edited" : "";
            lb.ForeColor = ed ? Ui.Hot : Ui.Dim;
            card.Controls.AddRange(new Control[] { pb, cb, lb });
            gal.Controls.Add(card);
            Thumb(p, pb);
        } catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IOException) { Log.Once("Left out a damaged picture, " + j, e); }
    }

    bool reading;
    readonly Dictionary<uint, DateTime> tried = new();

    // how it looks from afar can only be read while the game draws it. So wait for that, and read it then
    public void LookAtFar() {
        if (adding)
            return;
        var d = setDir;
        int all = d == null ? 0 : Lods.Far(d).Count;
        var wait = all == 0 ? new() : Lods.Waiting(d);
        farInfo.Visible = all > 0 && wait.Count == 0;
        void Next() {
            if (d == null || reading || !Live.Active || Live.Busy || !hunter.Connected)
                return;
            bool Again(uint m) => !tried.TryGetValue(m, out var at) || (DateTime.Now - at).TotalSeconds > 4;
            var here = hunter.Meshes(true).Where(m => m.Known).Select(m => m.Ib).ToList();
            // the one that waited longest first, so that a few that can't be read don't keep the others from their turn
            if (here.Where(m => wait.Contains(m) && Again(m)).OrderBy(m => tried.GetValueOrDefault(m)).Cast<uint?>().FirstOrDefault() is { } go)
                ReadFar(d, go);
            else if (Unseen(d, here) is { } x)
                ReadFar(d, x.far, x.thing);
        }
        if (wait.Count == 0) {
            farBar.Done();
            if (all == 0) {
                Next();
                return;
            }
            farInfo.ForeColor = Ui.Good;
            farInfo.Text = "Seen from afar it changes too. If a picture is different there, Show everything has it.";
            Next();
            return;
        }
        farBar.Say(reading ? "Reading how it looks from afar…" : Live.Active ? "Looking for how it looks from afar. Walk away from it in the game."
            : "Some far-away versions are missing. Press Start in step 1, then walk away from it.", all - wait.Count, all, reading || Live.Active);
        Next();
    }

    readonly HashSet<(string set, uint far)> other = new();   // looked like something of this set, but it's another thing

    // a far-away version nobody knew of when this was grabbed: it has the same picture, and comes on screen when the thing itself leaves it
    (uint far, uint thing)? Unseen(string d, List<uint> here) {
        if (fromMod)
            return null;
        Previews.Earlier();
        Find.Scan();
        var far = Lods.Far(d);
        far.UnionWith(FarLod.All(d));
        var have = Shapes.Ids(d).Select(x => Convert.ToUInt32(x, 16)).ToHashSet();
        var things = have.Where(x => !far.Contains(x) && !here.Contains(x)).ToList();
        if (things.Count == 0 || other.Count(x => x.set == d) >= 40)
            return null;
        foreach (var m in here)
            if (!have.Contains(m) && !far.Contains(m) && !other.Contains((d, m)) && !mods.Any(q => q.On && q.Meshes.Contains(m)))
                foreach (var t in things)
                    if (Previews.SameLook(t, m))
                        return (m, t);
        return null;
    }

    // thing: what it seems to be a far-away version of; its shape has to say so too
    async void ReadFar(string d, uint m, uint? thing = null) {
        var id = m.ToString("x8");
        var tmp = Path.Combine(d, ".far");
        reading = true;
        tried[m] = DateTime.Now;
        if (thing == null)
            LookAtFar();
        bool isIt = true;
        try {
            await Live.Reading.WaitAsync();
            try {
                if (!Live.Active || !Directory.Exists(d) || await hunter.Export(m, tmp) < 0)
                    return;
            } finally { Live.Reading.Release(); }
            if (!File.Exists(Path.Combine(tmp, "mesh.wwmmesh"))) {
                if (thing != null)
                    other.Add((d, m));
                return;
            }
            await Behind(() => {
                if (!Directory.Exists(d))   // removed in the meantime
                    return;
                if (thing is { } t) {
                    var near = t.ToString("x8");
                    isIt = Lods.Same(GameMesh.Load(Path.Combine(tmp, "mesh.wwmmesh"), id), GameMesh.Load(Shapes.Raw(d, near), near));
                    Log.Write("far away, " + id + " has the picture of " + near + (isIt ? " and its shape: added" : ", but another shape"));
                    if (!isIt)
                        return;
                }
                TextureFile.Convert(tmp, id, d);
                Shapes.Keep(d, tmp, id);
                if (thing is { } of)
                    Sets.Join(d, of, m);
                if (Sets.Sorted(d))
                    Sets.Sort(s, d);
                Shapes.WriteFar(s, d);
            });
            if (!isIt)
                other.Add((d, m));
            if (d != setDir || !isIt)
                return;
            foreach (var j in Sets.Cards(d).Where(j => Path.GetFileName(j).StartsWith(id)))
                AddCard(j, new(), new() { id });
            ShowCards();
            if (useShape.Checked)
                shapeSeen = default;   // try the shape on this one too
        } catch (Exception e) when (e is not OutOfMemoryException) { 
            if (thing != null)
                other.Add((d, m));
            Log.Error("Couldn't read how it looks from afar, " + id, e);
        } finally {
            SafeFile.Remove(tmp);
            tried[m] = DateTime.Now;
            reading = false;
            LookAtFar();
        }
    }

    sealed class PictureCard {
        public string Png;
        public bool Usual;
        public uint Mesh;
        public DateTime Seen, Made;
        public CheckBox Box;
        public Label Info;
        public PictureBox View;
    }

    // only the pictures you would normally change, unless you ask for everything
    void ShowCards() {
        bool any = gal.Controls.Cast<Control>().Any(c => ((PictureCard)c.Tag).Usual);
        foreach (Control c in gal.Controls) {
            var q = (PictureCard)c.Tag;
            c.Visible = allPics.Checked || !any || q.Usual || q.Box.Checked;
        }
        if (glbBtn != null)
            glbBtn.Visible = allPics.Checked;
    }

    // a saved picture is noticed and ticked without pressing anything
    public void LookAtPictures() {
        foreach (Control c in gal.Controls) {
            var q = (PictureCard)c.Tag;
            if (!File.Exists(q.Png))
                continue;
            var at = File.GetLastWriteTime(q.Png);
            if (at == q.Seen)
                continue;
            q.Seen = at;
            if (at <= q.Made.AddSeconds(3))
                continue;
            q.Box.Checked = true;
            if (!q.Info.Text.EndsWith("edited"))
                q.Info.Text += "   edited";
            q.Info.ForeColor = Ui.Hot;
            q.View.Image?.Dispose();
            q.View.Image = null;
            Thumb(q.Png, q.View);
        }
    }

    static readonly SemaphoreSlim two = new(2);

    static async void Thumb(string p, PictureBox pb) {
        await two.WaitAsync();
        try {
            if (pb.IsDisposed)
                return;
            var b = await Task.Run(() => {
                using var fs = File.OpenRead(p);
                using var im = Image.FromStream(fs, false, false);
                var th = new Bitmap(188, 188);
                using var g = Graphics.FromImage(th);
                using var a = new System.Drawing.Imaging.ImageAttributes();
                a.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                float k = Math.Min(188f / im.Width, 188f / im.Height);
                int w = Math.Max(1, (int)(im.Width * k)), h = Math.Max(1, (int)(im.Height * k));
                g.DrawImage(im, new Rectangle((188 - w) / 2, (188 - h) / 2, w, h), 0, 0, im.Width, im.Height, GraphicsUnit.Pixel, a);
                return th;
            });
            if (pb.IsDisposed)
                b.Dispose();
            else
                pb.Image = b;
        } catch (Exception e) { Log.Once("No small picture of " + p, e); } finally { two.Release(); }
    }

    public List<string> Ticked() => gal.Controls.Cast<Control>().SelectMany(c => c.Controls.OfType<CheckBox>()).Where(c => c.Checked).Select(c => (string)c.Tag).ToList();
    public bool Shape => setDir != null && useShape.Checked && shapeOk;

    // some pieces, in step 2
    void HideParts() {
        if (setDir == null)
            return;
        using var w = new HideWindow(setDir);
        if (w.ShowDialog(main) != DialogResult.OK)
            return;
        Hiding.Save(setDir, w.View.Result());
        LookAtHidden();
    }

    bool adding;   // a far LOD is being added: the set is closed until that's done

    // the person picks which pictures are the far LOD: from other grabs, or from what's on screen, which is read then
    async Task AddFarLod() {
        var d = setDir ?? throw new UserError("Pick a set of pictures first.");
        Unlight();
        bool on = Live.Active && hunter.Connected;
        List<uint> Now() {
            var have = Shapes.Ids(d);
            return Live.Active ? hunter.Meshes(true).Where(m => m.Known && !have.Contains(m.Id)).Select(m => m.Ib).ToList() : new();
        }
        using var win = new FarWindow(new() {
            S = s, Set = d, Now = on ? Now : null, Picture = Previews.thumbs.GetValueOrDefault, Pictures = l => { if (Live.Active) Previews.Pictures(l); }, Show = Find.PointOut
        });
        bool yes;
        try {
            yes = win.ShowDialog(main) == DialogResult.OK;
        } finally { Find.PointOut(new()); }
        var (picked, live, gone) = (win.Grabs, win.Live, win.Out);
        if (!yes)
            return;
        (int added, int matched) r = default;
        var tmp = Path.Combine(s.Textures, ".far LOD");
        LoadGallery(null);   // no small picture may be read while files move into their folders
        texInfo.Text = "";
        adding = true;
        sets.Enabled = false;
        try {
            farBar.Say("Adding the far LOD…");
            await win.Quiet;
            if (live.Count > 0) {
                SafeFile.Remove(tmp);
                Directory.CreateDirectory(tmp);
                List<uint> miss;
                using (Live.Working())
                    miss = await Live.Grab.ToSet(live, tmp, Work, k => farBar.Say("Reading the far LOD. Keep it on screen…", k, live.Count));
                if (miss == null)
                    throw new UserError("The connection to the game stopped, so the far LOD wasn't added.");
                farBar.Say("Adding the far LOD…");
            }
            await Work(() => {
                if (live.Count > 0)
                    picked.AddRange(FarLod.Others(s, d, tmp));
                FarLod.Remove(s, d, gone);
                r = FarLod.Add(s, d, picked);
            });
        } finally {
            SafeFile.Remove(tmp);
            adding = false;
            sets.Enabled = true;
            farBar.Done();
            LoadGallery(closed ? null : d);   // Start over was pressed meanwhile
        }
        int not = picked.Count(f => f.Grab != tmp) + live.Count - r.added;
        if (not > 0)
            Warn((r.added > 0 ? r.added + " added. " : "") + not + " couldn't be read. Keep " + (not == 1 ? "it" : "them") + " on screen and try again.");
        else if (r.added > 0)
            Say(r.matched > 0 ? "Far LOD added. What you change close by goes there too." : "Far LOD added. Change its pictures there yourself: they're in " + Sets.Far + ".");
        else
            Say("Far LOD taken out.");
    }

    void LookAtHidden() {
        bool far = FarLod.All(setDir).Count > 0;
        farBtn.Text = far ? "Add far LOD…  (on)" : "Add far LOD…";
        farBtn.ForeColor = far ? Ui.Hot : Ui.Fg;
        int n = Hiding.Load(setDir).Count;
        hideParts.Text = n > 0 ? "Hide parts…  (on)" : "Hide parts…";
        hideParts.ForeColor = n > 0 ? Ui.Hot : Ui.Fg;
    }
}
