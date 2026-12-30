using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json;
using Button = AntdUI.Button;
using CheckBox = AntdUI.Checkbox;
namespace WwmTool;

// Step 2: change its pictures, its shape, or hide parts of it
public sealed partial class ChangeStep : Part {
    public ChangeStep(MainForm m) : base(m) { }

    Button hideParts, glbBtn;
    readonly FlowLayoutPanel gal = new() { AutoScroll = true, BackColor = Ui.Bg };
    readonly Label texInfo = Ui.Txt("", true);
    readonly AntdUI.Select sets = Ui.PickOnly(new() { List = true, Width = 360, Height = 42, Margin = new(0, 0, 8, 8) });
    public string setDir;
    public bool fromMod;
    FlowLayoutPanel shapeBar;
    readonly Label shapeInfo = Ui.Txt(""), farInfo = Ui.Txt("", true);
    readonly CheckBox useShape = Ui.Chk("Use my edited shape");
    readonly CheckBox allPics = Ui.Chk("Show everything");
    DateTime shapeSeen;
    bool shapeOk;

    public Panel View() {
        sets.Size = LogicalToDeviceUnits(new Size(300, 38));
        sets.SelectedIndexChanged += (_, _) => LoadGallery((sets.SelectedValue as SetItem)?.Dir);
        var view = Ui.Stack(Ui.Bar(sets, Ui.InkBtn("Next  →", (_, _) => Make.Step(3), true), allPics,
            Ui.InkBtn("Open folder", (_, _) => Try(() => { Directory.CreateDirectory(s.Textures); Shell.Open(Directory.Exists(setDir) ? setDir : s.Textures); })),
            Ui.InkBtn("Remove these", (_, _) => TryAsync(RemoveSet)), Ui.InkBtn("Start over", (_, _) => Try(Make.StartOver))),
            shapeBar = Ui.Bar(hideParts = Ui.InkBtn("Hide parts…", (_, _) => Try(HideParts)), Ui.InkBtn("Edit its shape in Blender", (_, _) => Try(OpenBlender)),
                glbBtn = Ui.InkBtn("Use a .glb file…",
                    (_, _) => {
                        using var d = new OpenFileDialog { Filter = "Blender export|*.glb" };
                        if (d.ShowDialog(main) == DialogResult.OK)
                            Try(() => TakeShape(d.FileName));
                    }),
                useShape),
            shapeInfo, farInfo, texInfo, gal);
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
        if (!Path.GetFullPath(dir).StartsWith(Path.GetFullPath(s.Textures).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            throw new UserError("These pictures aren't in your pictures folder, so they're left alone.");
        if (!Ask("Remove the pictures \"" + Path.GetFileName(dir) + "\"?\n\nThey go to the Recycle Bin."))
            return;
        LoadGallery(null);
        try {
            await Work(() => Bin.Send(dir));
        } finally { LoadSets(null); }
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
            s.Save();
        }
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
            shapeOk = false;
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

    public void LoadSets(string pick) {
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
        if (l.Count > 0)
            sets.SelectedIndex = Math.Max(0, i);
        else
            LoadGallery(null);
    }

    public void LoadGallery(string d) {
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
            texInfo.Text = "No pictures yet";
            return;
        }
        texInfo.Text = "Click a picture, edit it, save it.";
        var far = Lods.Far(d).Select(x => x.ToString("x8")).ToHashSet();
        var meshes = Sets.Cards(d).Select(x => Path.GetFileName(x).Split('_')[0]).Where(x => x.Length == 8 && !far.Contains(x)).Distinct().ToList();
        foreach (var j in Sets.Cards(d))
            AddCard(j, meshes, far);
        ShowCards();
    }

    void AddCard(string j, List<string> meshes, HashSet<string> far) {
        bool many = meshes.Count > 1;
        try {
            var p = Path.ChangeExtension(j, ".png");
            using var doc = JsonDocument.Parse(File.ReadAllText(j));
            var e = doc.RootElement;
            int t = e.TryGetProperty("slot", out var q) ? q.GetInt32() : -1;
            fromMod = t < 0;
            bool ed = File.GetLastWriteTime(p) > File.GetLastWriteTime(j).AddSeconds(3);
            var card = new Panel { Size = new(204, 272), BackColor = Ui.Card, Margin = new(0, 0, 12, 12) };
            var pb = new PictureBox { Bounds = new(8, 8, 188, 188), Cursor = Cursors.Hand, BackColor = Ui.Bg };
            pb.Click += (_, _) => Try(() => {
                if (s.Paint != "" && File.Exists(s.Paint)) {
                    var i = new ProcessStartInfo(s.Paint) { UseShellExecute = false };
                    i.ArgumentList.Add(p);
                    Process.Start(i);
                } else
                    Shell.Open(p);
            });
            var mh = e.TryGetProperty("mesh", out var ms) && ms.GetString() is { Length: 8 } x8 ? x8 : "";
            var kind = t == 0 ? "Colour" : t == 11 ? "Makeup colour" : TextureFile.Hint(t) is { Length: > 0 } h ? char.ToUpper(h[2]) + h[3..^1] : "Other (t" + t + ")";
            var part = far.Contains(mh) ? ", from afar" : !many || mh == "" ? "" : s.Names.TryGetValue(mh, out var pn) ? ", " + pn : ", part " + (meshes.IndexOf(mh) + 1);
            bool usual = t < 0 || (t is 0 or 11 && e.GetProperty("w").GetInt32() > 16 && !far.Contains(mh));
            var cb = new CheckBox {
                Text = t < 0 ? Path.GetFileNameWithoutExtension(p) : kind + part, Tag = p, Bounds = new(6, 198, 194, 34), ForeColor = Ui.Fg,
                Checked = ed
            };
            tip.SetToolTip(cb, cb.Text + (t < 0 ? "" : "   (t" + t + " " + mh + ")"));
            card.Tag = new PictureCard {
                Png = p, Usual = usual, Seen = File.GetLastWriteTime(p), Box = cb,
                Info = new Label { Text = e.GetProperty("w").GetInt32() + " × " + e.GetProperty("h").GetInt32(), Bounds = new(10, 234, 190, 28) }, View = pb,
                Made = File.GetLastWriteTime(j)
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
        var d = setDir;
        int all = d == null ? 0 : Lods.Far(d).Count;
        farInfo.Visible = all > 0;
        if (all == 0)
            return;
        var wait = Lods.Waiting(d);
        farInfo.ForeColor = wait.Count == 0 ? Ui.Good : Ui.Dim;
        farInfo.Text = wait.Count == 0 ? "Seen from afar it changes too. If a picture is different there, Show everything has it."
            : reading ? "Reading how it looks from afar…"
            : (all > 1 ? all - wait.Count + " of " + all + " far-away versions are read. " : "Seen from afar only its colour picture changes. ")
                + (Live.Active ? "Walk away from it in the game for the rest." : "For the rest, press Start in step 1, come back here and walk away from it in the game.");
        if (reading || wait.Count == 0 || !Live.Active || Live.Busy || !hunter.Connected)
            return;
        bool Again(uint m) => !tried.TryGetValue(m, out var at) || (DateTime.Now - at).TotalSeconds > 4;
        if (hunter.Meshes(true).FirstOrDefault(m => m.Known && wait.Contains(m.Ib) && Again(m.Ib)) is { } go)
            ReadFar(d, go.Ib);
    }

    async void ReadFar(string d, uint m) {
        var id = m.ToString("x8");
        var tmp = Path.Combine(d, ".far");
        reading = true;
        tried[m] = DateTime.Now;
        try {
            await Live.Reading.WaitAsync();
            try {
                if (!Live.Active || !Directory.Exists(d) || await hunter.Export(m, tmp) < 0)
                    return;
            } finally { Live.Reading.Release(); }
            if (!File.Exists(Path.Combine(tmp, "mesh.wwmmesh")))
                return;
            await Behind(() => {
                if (!Directory.Exists(d))   // removed in the meantime
                    return;
                TextureFile.Convert(tmp, id, d);
                Shapes.Keep(d, tmp, id);
                Shapes.WriteFar(s, d);
            });
            if (d != setDir)
                return;
            foreach (var j in Sets.Cards(d).Where(j => Path.GetFileName(j).StartsWith(id)))
                AddCard(j, new(), new() { id });
            ShowCards();
            if (useShape.Checked)
                shapeSeen = default;   // try the shape on this one too
        } catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("Couldn't read how it looks from afar, " + id, e); } finally {
            SafeFile.Remove(tmp);
            tried[m] = DateTime.Now;
            reading = false;
            LookAtFar();
        }
    }

    sealed class PictureCard {
        public string Png;
        public bool Usual;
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

    void LookAtHidden() {
        int n = Hiding.Load(setDir).Count;
        hideParts.Text = n > 0 ? "Hide parts…  (on)" : "Hide parts…";
        hideParts.ForeColor = n > 0 ? Ui.Hot : Ui.Fg;
    }
}
