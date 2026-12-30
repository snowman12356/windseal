using System.Text.Json;
namespace WwmTool;

// Add far LOD: picking its pictures from other grabs and from the screen, and what shows that it's still busy
public static partial class Drive {
    static void Run_farpick() {
        var b = New("a");
        using var loader = new FakeLoader();
        const string near = "0a1b2c3d", sheet = "0f0f0f01", plain = "0f0f0f02";
        const uint onScreen = 0x10000003;
        var made = Path.Combine(b.Dir, "made");
        Synthetic(made);
        var mesh = File.ReadAllBytes(Shapes.Raw(made, near));
        // the same thing on one square of a sheet of 2 x 2
        var far = (byte[])mesh.Clone();
        int v0 = 40 + 9 * 52 + 3 * 16 + 2 * 12 + 148 * 4;
        for (int v = 0; v < 25 * 33; v++)
            foreach (int off in new[] { 20, 24 }) {
                int at = v0 + 36 * v + off;
                BitConverter.GetBytes(BitConverter.ToSingle(far, at) / 2).CopyTo(far, at);
            }
        Bitmap Paint(int seed) {
            var p = new Bitmap(256, 256);
            using var g = Graphics.FromImage(p);
            var r = new Random(seed);
            g.Clear(Color.FromArgb(r.Next(200), r.Next(200), r.Next(200)));
            for (int i = 0; i < 9; i++) {
                using var q = new SolidBrush(Color.FromArgb(r.Next(255), r.Next(255), r.Next(255)));
                g.FillRectangle(q, r.Next(200), r.Next(200), 70, 60);
            }
            return p;
        }
        byte[] Tiny(Bitmap p) {
            var r = new byte[32 * 32 * 4];
            int k = p.Width / 32;
            for (int i = 0; i < 32 * 32; i++) {
                int R = 0, G = 0, B = 0;
                for (int q = 0; q < k * k; q++) {
                    var c = p.GetPixel(i % 32 * k + q % k, i / 32 * k + q / k);
                    (R, G, B) = (R + c.R, G + c.G, B + c.B);
                }
                (r[4 * i], r[4 * i + 1], r[4 * i + 2], r[4 * i + 3]) = ((byte)(R / k / k), (byte)(G / k / k), (byte)(B / k / k), 255);
            }
            return r;
        }
        string Grab(string name, string id, byte[] shape, Bitmap p) {
            var d = Path.Combine(b.S.Textures, name);
            Directory.CreateDirectory(Path.Combine(d, "shape"));
            File.WriteAllBytes(Shapes.Raw(d, id), shape);
            var png = Path.Combine(d, id + "_t00.png");
            p.Save(png);
            File.WriteAllText(Path.ChangeExtension(png, ".json"), JsonSerializer.Serialize(new { mesh = id, slot = 0, w = p.Width, h = p.Height, srgb = true, fmt = 28, look = Tiny(p) }));
            p.Dispose();
            Shapes.Write(b.S, d);
            return d;
        }
        var four = new Bitmap(512, 512);
        using (var g = Graphics.FromImage(four))
            for (int i = 0; i < 4; i++)
                using (var p = Paint(1 + i))
                    g.DrawImage(p, i % 2 * 256, i / 2 * 256, 256, 256);
        var set = Grab(near, near, mesh, Paint(1));
        Grab(sheet + " sheet", sheet, far, four);
        Grab(plain + " other", plain, mesh, Paint(77));
        Grab(sheet + " again", sheet, far, Paint(5));
        Directory.SetCreationTime(Path.Combine(b.S.Textures, sheet + " again"), DateTime.Now.AddDays(-3));

        Connected(async (f, s, hunter) => {
            FarWindow w = null;
            Bot.OnForm = x => { if (x is FarWindow q) w = q; else x.Close(); };
            async Task Open() {
                w = null;
                f.BeginInvoke(() => Get<AntdUI.Button>(f, "farBtn").PerformClick());   // it only returns once the window is closed
                await Wait(() => w != null);
            }
            async Task Closed() {
                await Wait(() => !w.Visible);
                await Wait(() => !Get<bool>(f.Change, "adding") && !f.UseWaitCursor);
                await Task.Delay(200);
            }
            WaitBar Bar() => Get<WaitBar>(w, "wait");
            string Far() => string.Join(",", FarLod.Load(set).Select(q => q.Far + (q.Near == "" ? "" : ">" + q.Near + " " + q.X + q.Y + q.Cols + q.Rows)).Order());
            string Picked() => string.Join(",", w.Wall.Chosen.Order());

            f.Change.OpenSet(set);
            await Task.Delay(300);
            await Open();
            T("it says it's looking", Bar().On && Bar().Visible, Bar().Text);
            await Wait(() => w.Quiet.IsCompleted, 30000);
            T("and stops saying so", !Bar().On && !Bar().Visible);
            T("each mesh of the other grabs is there once", string.Join(",", w.Wall.Items.Select(a => a.Id).Order()) == sheet + "," + plain, string.Join(",", w.Wall.Items.Select(a => a.Id)));
            T("the one that clearly matches comes first and is picked", w.Wall.Items[0].Id == sheet && Picked() == sheet && w.Wall.Mark(w.Wall.Items[0]) == "Has your pictures", Picked());
            T("the newest grab is used", w.Grabs.Single().Grab.EndsWith("sheet"));
            Pic(w, "found");
            w.Close();
            await Closed();
            T("closed: nothing changes", Far() == "" && f.Change.setDir == set);

            await Open();
            await Wait(() => w.Quiet.IsCompleted, 30000);
            await Clicks(B(w, "Pick nothing"), 1, stays: true);
            T("nothing picked: nothing to use", Picked() == "" && !Get<AntdUI.Button>(w, "use").Enabled);
            // a click on the tile itself, both there
            void Click(int i) {
                var r = (Rectangle)Call(w.Wall, "Box", i);
                Call(w.Wall, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, r.X + 20, r.Y + 20, 0));
            }
            Click(0);
            Click(1);
            T("a click adds one", Picked() == sheet + "," + plain, Picked());
            B(w, "Use these").PerformClick();
            await Closed();
            T("both are far LOD: one matched, the other by hand", Far() == sheet + ">" + near + " 0022," + plain, Far());
            T("their pictures are in the far folder", File.Exists(Path.Combine(set, Sets.Far, plain + "_t00.png")) && File.Exists(Path.Combine(set, Sets.Far, sheet + "_t00.png")));
            T("step 2 has the same set open again", f.Change.setDir == set && Gallery(f).Controls.Count == 3 && Get<AntdUI.Select>(f, "sets").Enabled, Gallery(f).Controls.Count + "");
            T("the grab itself keeps everything", File.Exists(Path.Combine(s.Textures, plain + " other", plain + "_t00.png")));

            // wrong one: click it away again
            await Open();
            await Wait(() => w.Quiet.IsCompleted, 30000);
            T("what's there already is picked", Picked() == sheet + "," + plain && !Get<AntdUI.Button>(w, "use").Enabled, Picked());
            Click(w.Wall.Items.FindIndex(a => a.Id == plain));
            B(w, "Use these").PerformClick();
            await Closed();
            T("taken out again", Far().StartsWith(sheet) && !Far().Contains(plain) && Directory.GetFiles(set, plain + "*", SearchOption.AllDirectories).Length == 0, Far());

            // a folder somewhere else
            var elsewhere = Path.Combine(b.Dir, "elsewhere");
            Directory.Move(Path.Combine(s.Textures, plain + " other"), elsewhere);
            var ask = FarWindow.AskFolder;
            FarWindow.AskFolder = (_, _) => elsewhere;
            await Open();
            await Wait(() => w.Quiet.IsCompleted, 30000);
            T("not among the grabs any more", !w.Wall.Items.Any(a => a.Id == plain));
            await Clicks(B(w, "From a folder"), 1, stays: true);
            await Wait(() => w.Wall.Items.Any(a => a.Id == plain) && w.Quiet.IsCompleted);
            T("From a folder adds what's in it", w.Wall.Items.Any(a => a.Id == plain) && !w.Wall.Chosen.Contains(plain));
            w.Close();
            await Closed();
            FarWindow.AskFolder = ask;

            // straight from the screen
            T("without Start there's nothing from the screen", !Get<AntdUI.Checkbox>(w, "live").Visible);
            loader.Shape = Path.Combine(b.Dir, "shapes");
            Directory.CreateDirectory(loader.Shape);
            // with a point that's no place at all, as a few of the game's have
            var odd = (byte[])mesh.Clone();
            BitConverter.GetBytes(float.PositiveInfinity).CopyTo(odd, v0);
            File.WriteAllBytes(Path.Combine(loader.Shape, onScreen.ToString("x8") + ".wwmmesh"), odd);
            f.Make.Step(1);
            await Clicks(Get<AntdUI.Button>(f, "main1"), 1);
            await Wait(() => f.Live.Active);
            await Task.Delay(400);
            f.Make.Step(2);
            await Open();
            await Wait(() => w.Quiet.IsCompleted && w.Wall.Items.Any(a => a.Ib == onScreen), 30000);
            var live = Get<AntdUI.Checkbox>(w, "live");
            live.Checked = true;
            T("only what's on screen, and what's picked", live.Visible && w.Wall.Items.All(a => a.Id.StartsWith("1000") || w.Wall.Chosen.Contains(a.Id)) && w.Wall.Items.Count == 7, w.Wall.Items.Count + "");
            Click(w.Wall.Items.FindIndex(a => a.Ib == onScreen));
            T("it's pointed out in the game", hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).SequenceEqual(new[] { onScreen }));
            loader.ExportTakes = 900;
            Pic(w, "screen");
            B(w, "Use these").PerformClick();
            await Wait(() => !w.Visible);
            await Task.Delay(400);
            var bar = Get<WaitBar>(f.Change, "farBar");
            T("step 2 shows that it's being read", bar.On && bar.Visible && bar.Text.Contains("Keep it on screen"), bar.Text);
            Pic(f, "reading");
            await Closed();
            T("read and added", Far().Contains(onScreen.ToString("x8")) && File.Exists(Shapes.Raw(set, onScreen.ToString("x8"))), Far());
            T("a mesh Blender can't be given doesn't stop the rest", File.Exists(Path.Combine(set, "far shapes.glb")) && Far().Contains(onScreen.ToString("x8")));
            T("nothing is left behind", !Directory.Exists(Path.Combine(s.Textures, ".far LOD")) && !bar.On);
            // one that can't be read
            loader.ExportTakes = 60;
            await Open();
            await Wait(() => w.Quiet.IsCompleted, 30000);
            Click(w.Wall.Items.FindIndex(a => a.Id == "10000004"));
            loader.Away = 0x10000004;
            B(w, "Use these").PerformClick();
            await Closed();
            T("one that left the screen: nothing breaks, the rest stays", !Far().Contains("10000004") && Far().Contains(onScreen.ToString("x8")) && f.Change.setDir == set, Far());

            // as narrow as the overlay can be: more lines, nothing cut off
            using (var slim = new Form { ClientSize = new(f.LogicalToDeviceUnits(240), f.LogicalToDeviceUnits(140)), BackColor = Ui.Bg, FormBorderStyle = FormBorderStyle.None }) {
                var thin = new WaitBar { Dock = DockStyle.Top };
                slim.Controls.Add(thin);
                slim.Show();
                thin.Say("Reading its pictures and shape. Keep it on screen…", 12, 40);
                T("in the overlay it takes more lines", thin.Height > f.LogicalToDeviceUnits(60) && thin.Bottom <= slim.ClientSize.Height, thin.Height + "");
                Pic(slim, "slim");
            }

            // step 1 shows it too
            loader.Away = 0;
            loader.ExportTakes = 900;
            f.Make.Step(1);
            Get<AntdUI.Checkbox>(f, "full").Checked = true;
            await Task.Delay(900);
            Call(f, "Mark", new List<uint> { 0x10000001, 0x10000002 });
            Get<AntdUI.Button>(f, "ex").PerformClick();
            var one = Get<WaitBar>(f.Find, "busy");
            await Wait(() => one.Visible, 3000);
            T("step 1 shows that it's reading, and how far", one.Visible && one.Text.StartsWith("Reading") && !Get<Label>(f, "hint").Visible, one.Text);
            Pic(f, "step 1");
            await Wait(() => !Get<bool>(f, "Busy") && f.Change.setDir != set, 9000);
            f.Make.Step(1);
            await Task.Delay(800);
            T("and that's gone afterwards", !one.On && !one.Visible);
        });
    }

    // pictures of the window with somebody's own grabs, in a folder of copies: WWMTOOL_TEST_GRABS
    static void Run_farlook() {
        var from = Mine("WWMTOOL_TEST_GRABS");
        if (from == null)
            return;
        var b = New("a");
        foreach (var x in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) {
            var to = Path.Combine(b.S.Textures, Path.GetRelativePath(from, x));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(x, to);
        }
        Gui(async f => {
            foreach (var set in Directory.GetDirectories(b.S.Textures).Where(d => Directory.Exists(Path.Combine(d, "shape")) && (Environment.GetEnvironmentVariable("WWMTOOL_TEST_ONLY") is not { } only || only.Split(',').Any(x => Path.GetFileName(d).StartsWith(x))))) {
                f.Change.OpenSet(set);
                await Task.Delay(1500);
                Pic(f, "step 2 " + Path.GetFileName(set)[..8]);
                using var w = new FarWindow(new() { S = b.S, Set = set });
                Bot.OnForm = _ => { };
                w.Show();
                await Task.Delay(700);
                Pic(w, "busy " + Path.GetFileName(set)[..8]);
                var time = System.Diagnostics.Stopwatch.StartNew();
                await Wait(() => w.Quiet.IsCompleted, 100000);
                Note(Path.GetFileName(set) + ": " + w.Wall.Items.Count + " to pick from, after " + time.ElapsedMilliseconds + " ms, matching: " + string.Join(", ", w.Grabs.Select(x => x.Id)));
                Pic(w, "done " + Path.GetFileName(set)[..8]);
                w.Close();
                // the first that isn't here yet, matching or not: some meshes of the game have points that are no place at all
                var add = FarLod.Others(b.S, set).Take(1).ToList();
                T("adding to " + Path.GetFileName(set), Err(() => FarLod.Add(b.S, set, add)) is null && File.Exists(Path.Combine(set, "far shapes.glb")), Err(() => Shapes.WriteFar(b.S, set)) ?? "");
            }
        });
    }
}
