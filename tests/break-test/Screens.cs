using System.Text;
namespace WwmTool;

public static partial class Drive {
    static DataGridView Grid(MainForm f) => Get<DataGridView>(f, "mg");
    static void Pick(MainForm f, Func<Mod, bool> w) {
        var g = Grid(f);
        g.CurrentCell = g.Rows.Cast<DataGridViewRow>().First(r => w((Mod)r.Tag)).Cells[1];
    }
    static Mod Cur(MainForm f) => Grid(f).CurrentRow?.Tag as Mod;
    static ToolStripItem Menu(MainForm f, string t) => AllItems(f).First(i => i.Text.StartsWith(t));
    static List<ToolStripMenuItem> AllItems(MainForm f) {
        var l = new List<ToolStripMenuItem>();
        void Go(ToolStripItemCollection c) {
            foreach (var i in c.OfType<ToolStripMenuItem>()) {
                if (i.Name != "title" && i.DropDownItems.Count == 0)
                    l.Add(i);
                Go(i.DropDownItems);
            }
        }
        Go(Grid(f).ContextMenuStrip.Items);
        return l;
    }
    static async Task Choose(MainForm f, string t) {
        Menu(f, t).PerformClick();
        await Task.Delay(180);
        while (f.UseWaitCursor)
            await Task.Delay(30);
        await Task.Delay(40);
    }
    static string LastBox => Bot.Boxes.LastOrDefault() ?? "";

    // every button on the Play, My mods and Tools pages, one after the other, with real answers
    static void Run_pages() {
        var b = New("a");
        Mod(b, @"G1\Twin", "[TextureOverride_1]\nhash = 77770001\n");
        Mod(b, @"G2\Twin", "[TextureOverride_2]\nhash = 77770002\n");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            f.Go("Play");
            await Task.Delay(300);
            Pic(f, "play");
            await Press(f, "Mods look right");
            T("Mods look right", Bot.Boxes.Count == 0 && s.LastBuild == "27614371");
            await Press(f, "Back up now", 400);
            T("Back up now", Backups.List(s).Count == 1, LastBox);
            answers.Enqueue(null);
            await Press(f, "Restore a backup");
            T("Restore, cancelled", Backups.List(s).Count == 1);
            answers.Enqueue(new[] { "rubbish" });
            await Press(f, "Restore a backup");
            T("Restore with a made-up name is refused", LastBox.Contains("Pick one"), LastBox);
            answers.Enqueue(new string[] { null });
            answers.Enqueue(new string[] { "" });   // the risk, asked before mods can be in the game
            await Press(f, "Restore a backup", 600);
            T("Restore", Mods.List(s).Count == 5 && Backups.List(s).Count == 2, LastBox);
            await Press(f, "Change DirectX");
            T("Change DirectX version", !Bot.Started.Any(x => x.Contains("steam:")));
            var play = Get<PlayButton>(f, "play");
            var plain = Get<PlayButton>(f, "plain");
            Call(plain, "OnClick", EventArgs.Empty);
            await Wait(() => !Game.LoaderOn(b.W) && !play.Enabled, 4000);
            T("Play without mods", !Game.LoaderOn(b.W) && !Bot.Started.Any(x => x.Contains("steam:")));
            T("Play buttons wait while the game starts", !play.Enabled && !plain.Enabled);
            Put(f, "started", default(DateTime));
            Call(f, "Tick");
            s.Warned = true; // the warning itself is tried in the legal suite
            Call(play, "OnClick", EventArgs.Empty);
            await Wait(() => Game.LoaderOn(b.W), 4000);
            T("Play with mods", Game.LoaderOn(b.W) && !Bot.Started.Any(x => x.Contains("steam:")));
            Put(f, "started", default(DateTime));
            f.Go("My mods");
            await Task.Delay(200);
            Pic(f, "mods");
            Bot.Boxes.Clear();
            // selection has to stay on the mod it was on
            Pick(f, m => m.Group == "G1");
            await Press(f, "Turn on / off");
            T("turning a mod off keeps it selected, even if another group has the same name",
                Cur(f)?.Group == "G1" && !Cur(f).On && Mods.List(s).First(m => m.Group == "G2").On,
                Cur(f)?.Group + "/" + Cur(f)?.Name);
            if (Cur(f)?.Group != "G1")
                Pick(f, m => m.Group == "G1");
            await Press(f, "Turn on / off");
            T("and back on", Mods.List(s).All(m => m.On));
            Pick(f, m => m.Name == "HideUI");
            answers.Enqueue(new[] { "Zed UI" });
            await Choose(f, "Rename");
            T("Rename keeps the renamed mod selected", Cur(f)?.Name == "Zed UI", "now on " + Cur(f)?.Name);
            Pick(f, m => m.Name == "Zed UI");
            answers.Enqueue(new[] { "Screens" });
            await Choose(f, "Group");
            T("Put in a group keeps it selected", Cur(f)?.Name == "Zed UI" && Cur(f).Group == "Screens",
                "now on " + Cur(f)?.Group + "/" + Cur(f)?.Name);
            Pick(f, m => m.Name == "Zed UI");
            answers.Enqueue(new[] { "" });
            await Choose(f, "Group");
            T("an empty group takes it out", Find(b, "Zed UI")?.Group == "");
            Pick(f, m => m.Name == "Hat");
            answers.Enqueue(new[] { "Hat two" });
            await Choose(f, "Make a copy");
            T("Make a copy", Find(b, "Hat two") is { On: false });
            Pick(f, m => m.Name == "Hat");
            answers.Enqueue(new[] { "f11" });
            await Choose(f, "Add an on/off key");
            T("Add an on/off key", Find(b, "Hat").RawKeys.Contains("F11"), LastBox);
            Pick(f, m => m.Name == "Hat");
            await Choose(f, "Check for mistakes");
            T("Check for mistakes", true, LastBox);
            Bot.Files.Enqueue(new[] { Path.Combine(b.Dir, "hat.zip") });
            await Choose(f, "Pack to share");
            T("Pack to share", File.Exists(Path.Combine(b.Dir, "hat.zip")), LastBox);
            await Choose(f, "Pack to share");
            await Choose(f, "Open folder");
            T("Open its folder", Bot.Started.Last().Contains(@"\Hat"), Bot.Started.Last());
            Pick(f, m => m.Name == "Hat");
            answers.Enqueue(new[] { "0a1b2c3d", "deadbeef", MeshIds.OneMod });
            await Choose(f, "Fix its mesh ID");
            T("Fix its mesh ID", Find(b, "Hat").Meshes.Contains(0xdeadbeef), LastBox);
            {
                var hat = Find(b, "Hat");
                using var ed = new IniEditor(s, hat, () => Task.FromResult(false));
                ed.Previous();
                T("Last version brings the old ID back", ed.Box.Text.Contains("0a1b2c3d") && !ed.Box.Text.Contains("deadbeef"));
                await ed.SaveNow();
                T("and saving it undoes the fix", Find(b, "Hat").Meshes.Contains(0x0a1b2c3d));
                f.Go("My mods");
                Call(f, "Found", new List<uint> { 0xcafe0001, 0xcafe0002 });
                s.Names["cafe0001"] = "New hat";
                Pick(f, m => m.Name == "Hat");
                answers.Enqueue(new string[] { null, null, MeshIds.OneMod });
                await Choose(f, "Fix its mesh ID");
                T("what was found is filled in, name and all", Find(b, "Hat").Meshes.Contains(0xcafe0001), LastBox);
                Pick(f, m => m.Name == "Hat");
                answers.Enqueue(new[] { "cafe0001", "deadbeef", MeshIds.OneMod });
                await Choose(f, "Fix its mesh ID");
            }
            Pick(f, m => m.Name == "Hat");
            answers.Enqueue(new[] { "xyz", "1" });
            await Choose(f, "Fix its mesh ID");
            T("a bad ID is refused", LastBox.Contains("8 characters"), LastBox);
            Pick(f, m => m.Name == "Zed UI");
            await Choose(f, "Fix its mesh ID");
            T("a mod with no mesh is explained", LastBox.Contains("doesn't change any mesh"), LastBox);
            Pick(f, m => m.Name == "Body");
            await Press(f, "Presets");
            T("Presets opens", forms.Last() == "Presets of Body", forms.Last());
            Pick(f, m => m.Name == "Hat");
            await Press(f, "Presets");
            T("Presets on Hat (one on/off key)", forms.Last() == "Presets of Hat", LastBox);
            Pick(f, m => m.Name == "Twin");
            await Press(f, "Presets");
            T("no presets is explained", LastBox.Contains("no presets"), LastBox);
            await Press(f,
                "Edit .ini");
            T("Edit .ini opens", forms.Last() == "Settings of Twin", forms.Last());
            await Choose(f, "Edit .ini");
            Pick(f, m => m.Name == "Hat");
            await Choose(f, "Edit pictures");
            await Task.Delay(500);
            T("Edit its pictures goes to step 2", Get<int>(f, "stepNow") == 2 && Get<FlowLayoutPanel>(f, "gal").Controls.Count == 1, LastBox);
            Pic(f, "modpics");
            f.Go("My mods");
            await Task.Delay(80);
            Pick(f, m => m.Name == "Hat");
            Bot.OnBox = (_, _) => DialogResult.No;
            await Choose(f, "Remove");
            T("Remove, answered No", Find(b, "Hat") != null);
            Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            await Choose(f, "Remove");
            T("Remove", Find(b, "Hat") == null && Mods.Gone(s).Count == 1, LastBox);
            await Press(f, "Empty removed");
            T("Empty removed mods", Mods.Gone(s).Count == 0, LastBox);
            T("its button goes grey", !Buttons(f).Any(x => x.Text.StartsWith("Empty")));
            Bot.Files.Enqueue(new[] { Path.Combine(b.Dir, "hat.zip") });
            await Press(f, "+  Add a mod");
            T("Add a mod selects the new mod", Cur(f)?.Name == "Hat", "now on " + Cur(f)?.Name);
            await Press(f, "+  Add a mod");
            T("Add a mod, cancelled", Mods.List(s).Count(m => m.Name == "Hat") == 1);
            // several things dropped at once, one of them bad
            File.WriteAllText(Path.Combine(b.Dir, "bad.zip"), "x");
            var ok = Zip(b, "Good.zip", ("Good/g.ini", "[TextureOverride_G]\nhash = 0000beef\n"));
            var drop = new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { Path.Combine(b.Dir, "bad.zip"), ok }),
                0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
            typeof(Control).GetMethod("OnDragDrop", All).Invoke(f, new object[] { drop });
            await Task.Delay(500);
            T("one bad file in a drop doesn't stop the others", Find(b, "Good") != null, LastBox);
            Get<Settings>(f, "s");
            foreach (var m in Mods.List(s))
                Mods.Remove(s, m);
            f.Go("My mods");
            await Task.Delay(100);
            Bot.Boxes.Clear();
            await Press(f, "Turn on / off");
            await Press(f, "Presets");
            await Press(f,
                "Edit .ini");
            foreach (var i in AllItems(f)) {
                i.PerformClick();
                await Task.Delay(40);
            }
            T("with no mods at all every action says to pick one",
                Bot.Boxes.All(x => x.Contains("Pick a mod")) && Bot.Boxes.Count >= 13, string.Join(" | ", Bot.Boxes.Distinct()));
            Pic(f, "nomods");
        });
    }

    static void Run_tools() {
        var b = New("a");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            f.Go("Tools");
            await Task.Delay(300);
            Pic(f, "tools");
            string P(string n) => Path.Combine(b.Dir, n);
            answers.Enqueue(null);
            await Press(f, "New empty mod");
            answers.Enqueue(new[] { "", "", "" });
            await Press(f, "New empty mod");
            T("no name is refused", LastBox.Contains("name"), LastBox);
            answers.Enqueue(new[] { "Fresh", "", "12" });
            await Press(f, "New empty mod");
            T("a short mesh ID is refused", LastBox.Contains("8 characters") && Find(b, "Fresh") == null, LastBox);
            answers.Enqueue(new[] { "Fresh", "New ones", "ABCDEF12" });
            await Press(f, "New empty mod", 300);
            T("New empty mod", Find(b, "Fresh")?.Group == "New ones" && forms.Last() == "Settings of Fresh", LastBox);
            f.Go("Tools");
            answers.Enqueue(new[] { "Inside", "Hat", "" });
            await Press(f, "New empty mod", 200);
            T("a mod can't be used as a group", LastBox.Contains("is a mod") && !Directory.Exists(b.M("Hat\\Inside")), LastBox);
            f.Go("Tools");
            await Task.Delay(100);
            Png(P("glass.png"), 16, 16, Color.FromArgb(80, 200, 10, 10), true);
            Png(P("pic.png"), 16, 16, Color.Teal);
            Png(P("pic_alpha.png"), 16, 16, Color.FromArgb(50, 50, 50));
            Bot.Files.Enqueue(new[] { P("glass.png"), P("pic.png"), P("pic_alpha.png") });
            await Press(f, "PNG → DDS", 300);
            T("PNG → DDS", File.Exists(P("glass.dds")) && File.ReadAllBytes(P("pic.dds"))[151] == 50, LastBox);
            T("a see-through PNG stays see-through",
                File.Exists(P("glass.dds")) && File.ReadAllBytes(P("glass.dds"))[151] == 80,
                "alpha " + (File.Exists(P("glass.dds")) ? File.ReadAllBytes(P("glass.dds"))[151] : -1));
            Bot.Boxes.Clear();
            Bot.Files.Enqueue(new[] { P("pic.png") });
            await Press(f, "PNG → DDS", 300);
            T("won't overwrite a .dds",
                LastBox.Contains("already exists"), LastBox);
            Bot.Boxes.Clear();
            Bot.Files.Enqueue(new[] { P("pic_alpha.png") });
            await Press(f, "PNG → DDS", 300);
            T("picking only the _alpha picture doesn't claim it's done", !Bot.Log.Last().Contains("Done") && Bot.Boxes.Count > 0,
                LastBox + " / " + Bot.Log.Last());
            File.WriteAllText(P("txt.png"), "hello");
            Bot.Files.Enqueue(new[] { P("txt.png") });
            await Press(f, "PNG → DDS", 300);
            T("a file that isn't a picture is explained", LastBox.Contains("picture"), LastBox);
            File.Copy(P("glass.dds"), P("back.dds"), true);
            Png(P("back_alpha.png"), 4, 4, Color.Red);
            var keep = File.ReadAllBytes(P("back_alpha.png"));
            Bot.Files.Enqueue(new[] { P("back.dds") });
            await Press(f, "DDS → PNG", 400);
            T("DDS → PNG won't overwrite a picture named _alpha", File.ReadAllBytes(P("back_alpha.png")).SequenceEqual(keep), LastBox);
            File.Move(P("pic.dds"), P("pic2.dds"));
            Bot.Files.Enqueue(new[] { P("pic2.dds") });
            await Press(f, "DDS → PNG", 500);
            T("DDS → PNG", File.Exists(P("pic2.png")) && File.Exists(P("pic2_alpha.png")), LastBox);
            File.WriteAllText(P("j.dds"), "junk");
            Bot.Files.Enqueue(new[] { P("j.dds") });
            await Press(f, "DDS → PNG", 300);
            T("a bad .dds is explained", LastBox.Contains("isn't a DDS"),
                LastBox);
            await Press(f, "Check all mods", 300);
            T("Check all mods", true, LastBox);
            File.Delete(Path.Combine(b.W, "windseal_loader.log"));
            Bot.Boxes.Clear();
            await Press(f, "Logs and report");
            T("no loader log yet is no problem", Bot.Boxes.Count == 0, Bot.Boxes.LastOrDefault());
            // the folder rows, top to bottom: Mods, Pictures, Backups, Removed, Paint, Blender, Game
            var places = Get<List<(ToolCard card, AntdUI.Button reset)>>(f, "places");
            int At(string n) => places.FindIndex(x => x.card.Text == n);
            void Row(int r, string t) {
                if (t != "Reset") {
                    Call(places[r].card, "OnClick", EventArgs.Empty);
                    return;
                }
                T(places[r].card.Text + " offers Reset", places[r].reset.Visible);
                if (r == 4)
                    Pic(f, "reset");
                places[r].reset.PerformClick();
            }
            async Task Ch(int r, string t, params string[] pick) {
                if (pick.Length > 0)
                    Bot.Files.Enqueue(pick);
                Row(r, t);
                await Task.Delay(200);
                while (f.UseWaitCursor)
                    await Task.Delay(20);
            }
            for (int r = 0; r < 9; r++)
                await Ch(r, "Change");
            T("every Change… can be cancelled", s.ModsDir == b.Mods && s.TexturesDir == "" && s.Paint == "");
            foreach (var (r, n, get) in new (int, string, Func<string>)[] { (1, "Pictures", () => s.TexturesDir),
                (2, "Library", () => s.LibraryDir), (3, "Backups", () => s.BackupsDir),
                (4, "Removed mods", () => s.RemovedDir), (8, "Logs", () => s.LogsDir) }) {
                var d = Directory.CreateDirectory(P("my " + n)).FullName;
                await Ch(r, "Change", d);
                T(n + ": Change", get() == d, LastBox);
                await Ch(r, "Change", Path.Combine(b.Mods, "Mods"));
                T(n + ": inside the mods folder is refused", get() == d && LastBox.Contains("outside"), LastBox);
                await Ch(r, "Reset");
                T(n + ": Reset", get() == "", LastBox);
            }
            await Ch(At("Paint program"), "Change", Path.Combine(b.W, "wwm.exe"));
            T("Paint program: Change", s.Paint != "");
            await Ch(At("Paint program"), "Reset");
            T("Paint program: Reset", s.Paint == "");
            await Ch(At("Blender"), "Change", Path.Combine(b.W, "wwm.exe"));
            T("Blender: Change", s.Blender != "");
            await Ch(At("Blender"), "Reset");
            T("Blender: Reset", s.Blender == "");
            if (Versions.All().Any(p => p.Folder != b.W))
                answers.Enqueue(new[] { "Pick it myself…" });
            await Ch(At("Game"), "Change", Path.Combine(b.W, "wwm.exe"));
            T("Game: Change", s.Win64r == b.W);
            Directory.CreateDirectory(P("new mods"));
            await Ch(0, "Change", P("new mods"));
            T("Mods: Change copies the setup", s.ModsDir == P("new mods") && Mods.List(s).Count == 4 && LoaderIni.ModsDir(b.W) == s.ModsDir, LastBox);
            await Ch(0, "Change", b.Dir);
            T("Mods: a folder with other things is refused", s.ModsDir == P("new mods"), LastBox);
            T("settings are saved", Settings.Load().ModsDir == P("new mods"));
            T("the card shows the new folder, and no Reset on defaults", places[0].card.Line == P("new mods") && places.All(x => !x.reset.Visible));
            T("every card is on the right folder",
                places.Select(x => x.card.Text).SequenceEqual(((System.Collections.IEnumerable)Call(f, "Places")).Cast<object>()
                    .Select(x => (string)x.GetType().GetProperty("Name").GetValue(x))));
            Pic(f, "tools2");
            await Task.CompletedTask;
        });
    }

    // steps 2 and 3 without a game
    // step 2 at the smallest window: every row of buttons is one row, whatever is on
    static void Run_rows() {
        var b = New("a");
        var d = Path.Combine(b.Home, "Textures", "0a1b2c3d + 1 more");
        Directory.CreateDirectory(d);
        Synthetic(d);
        Shapes.Write(b.S, d);
        File.Copy(Shapes.Out(d), Shapes.Back(d));
        Gui(async f => {
            f.Size = f.MinimumSize;
            Call(f, "OpenSet", d);
            await Task.Delay(900);
            var all = Get<AntdUI.Checkbox>(f, "allPics");
            var use = Get<AntdUI.Checkbox>(f, "useShape");
            var bars = new[] { ("the set and its buttons", Get<AntdUI.Select>(f, "sets").Parent), ("the shape buttons", (Control)Get<FlowLayoutPanel>(f, "shapeBar")), ("the ticks", all.Parent) };
            void Look(string when) {
                f.PerformLayout();
                foreach (var (what, bar) in bars) {
                    var c = bar.Controls.Cast<Control>().Where(x => x.Visible).ToList();
                    int right = c.Max(x => x.Right);
                    // one row: nothing starts under something else, and nothing is cut off
                    bool one = c.Count > 0 && c.Max(x => x.Top) < c.Min(x => x.Bottom);
                    T(what + ", " + when, one && right <= bar.ClientSize.Width, right + " of " + bar.ClientSize.Width + " wide, " + c.Count + " things");
                }
            }
            T("the smallest window", f.Size == f.MinimumSize, f.Width + " x " + f.Height);
            T("the edited shape's tick is there", use.Visible && use.Parent == all.Parent);
            Look("as it opens");
            all.Checked = true;
            await Task.Delay(300);
            Look("with Show everything");
            Get<AntdUI.Button>(f, "hideParts").Text = "Hide parts…  (on)";
            Get<AntdUI.Button>(f, "farBtn").Text = "Add far LOD…  (on)";
            await Task.Delay(300);
            Look("with everything on");
            Pic(f, "small");
            var bare = Set(b, "0a1b2c99");
            Call(f, "OpenSet", bare);
            await Task.Delay(600);
            T("no shape, no tick for it", !use.Visible && !bars[1].Item2.Visible && all.Visible);
        });
    }

    static void Run_make() {
        var b = New("a");
        Set(b, "0a1b2c99");
        Set(b, "0a1b2c98 Cape");
        var renamed = Set(b, "0a1b2c97");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            f.Go("Make a mod");
            await Task.Delay(200);
            Pic(f, "step1");
            Bot.OnBox = (_, x) => DialogResult.No;
            await Press(f, "Start");
            T("Start with the game closed asks to start it", LastBox.Contains("Start the game"), LastBox);
            Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            void Step(int n) => Call(f, "Step", n);
            List<string> Ticks() => (List<string>)Call(f, "Ticked");
            var gal = Get<FlowLayoutPanel>(f, "gal");
            AntdUI.Select sets = Get<AntdUI.Select>(f, "sets");
            AntdUI.Checkbox Box(int i) => gal.Controls[i].Controls.OfType<AntdUI.Checkbox>().First();
            void Sel(string n) {
                sets.SelectedIndex = Enumerable.Range(0, sets.Items.Count).First(i => sets.Items[i].ToString() == n);
            }
            Step(2);
            await Task.Delay(500);
            T("step 2 lists the picture sets", sets.Items.Count == 3);
            Sel("0a1b2c98 Cape");
            await Task.Delay(200);
            Pic(f, "step2");
            T("only usual pictures show at first", gal.Controls.Cast<Control>().Count(c => c.Visible) == 2);
            Get<AntdUI.Checkbox>(f, "allPics").Checked = true;
            await Task.Delay(100);
            T("Show everything", gal.Controls.Cast<Control>().Count(c => c.Visible) == 3);
            Box(0).Checked = true;
            await Press(f, "Next");
            T("Next goes to step 3 with 1 picture",
                Get<int>(f, "stepNow") == 3 && Get<Label>(f, "fin").Text.StartsWith("1 picture"), Get<Label>(f, "fin").Text);
            var nm = Get<AntdUI.Input>(f, "nm");
            T("the name comes from the set", nm.Text == "Cape", nm.Text);
            nm.Text = "My cape";
            Get<AntdUI.Select>(f, "gp").Text = "Capes";
            Pic(f, "step3");
            Step(2);
            await Task.Delay(200);
            T("going back keeps what I ticked", Ticks().Count == 1, Ticks().Count + " ticked");
            if (Ticks().Count == 0)
                Box(0).Checked = true;
            Step(3);
            T("and the name I typed", nm.Text == "My cape", nm.Text);
            f.Go("My mods");
            await Task.Delay(100);
            f.Go("Make a mod");
            await Task.Delay(200);
            T("so does looking at another page", nm.Text == "My cape" && Ticks().Count == 1, nm.Text + ", " + Ticks().Count + " ticked");
            T("and the group", Get<AntdUI.Select>(f, "gp").Text == "Capes", Get<AntdUI.Select>(f, "gp").Text);
            if (Ticks().Count == 0) {
                Step(2);
                Box(0).Checked = true;
                Step(3);
            }
            nm.Text = "My cape";
            await Press(f, "Make the mod", 400);
            T("Make the mod", Find(b, "My cape") != null, LastBox);
            T("and it's selected in My mods", Cur(f)?.Name == "My cape", "now on " + Cur(f)?.Name);
            Get<List<Mod>>(f, "mods");
            f.Go("Make a mod");
            Step(2);
            await Task.Delay(200);
            Box(0).Checked = true;
            Step(3);
            nm.Text = "Second";
            await Press(f, "Make the mod", 400);
            T("two mods on one mesh are refused", LastBox.Contains("clash"), LastBox);
            nm.Text = "";
            await Press(f, "Make the mod", 200);
            T("no name is refused", LastBox.Contains("name"), LastBox);
            nm.Text = "帽子";
            await Press(f, "Make the mod", 200);
            T("a name with no plain letters gets as far as the clash check", LastBox.Contains("clash"), LastBox);
            // a picture saved by a paint program is ticked by itself, once
            Step(2);
            Sel("0a1b2c99");
            await Task.Delay(400);
            var p0 = Path.Combine(s.Textures, "0a1b2c99", "0a1b2c99_t00.png");
            Png(p0, 64, 32, Color.Red);
            await Task.Delay(1100);
            T("saving a picture ticks it", Ticks().Contains(p0));
            Box(0).Checked = false;
            Step(3);
            Step(2);
            await Task.Delay(200);
            T("a picture I unticked stays unticked", Ticks().Count == 0, Ticks().Count + " ticked");
            using (var hold = new FileStream(p0, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                File.SetLastWriteTime(hold.SafeFileHandle, DateTime.Now.AddSeconds(9));
                await Task.Delay(1000);
            }
            T("a picture still being saved causes no error", unhandled.Count == 0);
            Get<PictureBox>(gal.Controls[0].Tag, "View");
            Call(Get<PictureBox>(gal.Controls[0].Tag, "View"), "OnDoubleClick", EventArgs.Empty);
            T("double-clicking a picture opens it", Bot.Started.LastOrDefault()?.Contains("_t00.png") == true);
            await Press(f, "Open folder");
            T("Open folder", Bot.Started.Last().Contains("0a1b2c99"));
            // someone renames a set folder, or a file in it is damaged
            Directory.Move(renamed, Path.Combine(s.Textures, "Boots"));
            Step(2);
            Sel("Boots");
            await Task.Delay(200);
            Box(0).Checked = true;
            Step(3);
            nm.Text = "Boots mod";
            await Press(f, "Make the mod", 400);
            T("a set folder I renamed still makes a mod", Find(b, "Boots mod")?.Meshes.Contains(0x0a1b2c97u) == true, LastBox);
            f.Go("Make a mod");
            File.WriteAllText(Path.Combine(s.Textures, "Boots", "0a1b2c97_t03.json"), "{oops");
            int un = unhandled.Count;
            Step(2);
            Sel("0a1b2c99");
            Sel("Boots");
            await Task.Delay(300);
            T("a damaged file in a set is skipped", unhandled.Count == un && gal.Controls.Count == 2, gal.Controls.Count + " pictures");
            Bot.Boxes.Clear();
            foreach (var t in new[] { "junk.glb", "none.glb" }) {
                if (t == "junk.glb")
                    File.WriteAllText(Path.Combine(b.Dir, t), "junk");
                Bot.Files.Enqueue(new[] { Path.Combine(b.Dir, t) });
                drop(Path.Combine(b.Dir, t));
                await Task.Delay(200);
            }
            void drop(string p) =>
            typeof(Control).GetMethod("OnDragDrop", All).Invoke(f,
                new object[] {
                    new DragEventArgs(new DataObject(DataFormats.FileDrop, new[] { p }), 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy) });
            T("a .glb for a set with no shape is explained",
                Bot.Boxes.Count == 2 && Bot.Boxes.All(x => x.Contains("shape")), string.Join(" | ", Bot.Boxes));
            // the set folder is deleted while it's open
            Directory.Delete(Path.Combine(s.Textures, "Boots"), true);
            await Task.Delay(1500);
            T("deleting the open set outside the tool causes no error", unhandled.Count == un);
            Bot.Boxes.Clear();
            await Press(f, "Remove these");
            T("Remove these on a set that's gone causes no raw error", !LastBox.Contains("Could not find"), LastBox);
            Step(2);
            Sel("0a1b2c99");
            await Press(f, "Remove these", 300);
            T("Remove these", !Directory.Exists(Path.Combine(s.Textures, "0a1b2c99")), LastBox);
            await Press(f, "Start over");
            T("Start over goes to step 1", Get<int>(f, "stepNow") == 1);
            // a fresh go: nothing of the last mod is left, and what was grabbed is still there to pick
            Set(b, "0a1b2c97");
            Set(b, "0a1b2c96");
            Step(2);
            Sel("0a1b2c97");
            await Task.Delay(300);
            Box(0).Checked = true;
            Get<AntdUI.Checkbox>(f, "allPics").Checked = true;
            Step(3);
            nm.Text = "Left behind";
            Get<AntdUI.Select>(f, "gp").Text = "Old group";
            Get<AntdUI.Checkbox>(f, "zip").Checked = true;
            Step(2);
            await Press(f, "Start over");
            T("Start over closes the set", Get<string>(f, "setDir") == null && gal.Controls.Count == 0 && !Get<AntdUI.Checkbox>(f, "allPics").Checked);
            Step(2);
            await Task.Delay(300);
            T("and step 2 opens no older one by itself", Get<string>(f, "setDir") == null && gal.Controls.Count == 0 && sets.SelectedIndex == -1, Get<string>(f, "setDir"));
            T("but the older ones are still listed", sets.Items.Count >= 2 && Directory.Exists(Path.Combine(s.Textures, "0a1b2c97")));
            Pic(f, "startedover");
            Step(3);
            T("Start over empties the name, the group and the zip", nm.Text == "" && Get<AntdUI.Select>(f, "gp").Text == "" && !Get<AntdUI.Checkbox>(f, "zip").Checked, nm.Text);
            T("and there's nothing to make", !Get<AntdUI.Button>(f, "build").Visible);
            Step(2);
            Sel("0a1b2c97");
            await Task.Delay(300);
            T("an older set still opens when it's picked", gal.Controls.Count > 0 && Get<string>(f, "setDir").EndsWith("0a1b2c97"));
            Box(0).Checked = true;
            Step(3);
            T("and gets a name of its own", nm.Text != "" && nm.Text != "Left behind", nm.Text);
            while (Directory.Exists(s.Textures) && Directory.GetDirectories(s.Textures).Length > 0)
                Directory.Delete(Directory.GetDirectories(s.Textures)[0], true);
            Step(2);
            await Task.Delay(100);
            Bot.Boxes.Clear();
            await Press(f, "Remove these");
            T("no sets: Remove these is explained", LastBox.Contains("no picture set"), LastBox);
            await Press(f, "Open folder");
            await Press(f, "Next");
            T("no sets: step 3 says so", Get<Label>(f, "fin").Text.Contains("Nothing"), Get<Label>(f, "fin").Text);
            Pic(f, "step3empty");
        });
    }

    // the .ini editor and the Presets window
    static void Run_windows() {
        var b = New("a");
        var s = b.S;
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => unhandled.Add(e.Exception.ToString());
        using var host = new Form();
        host.Shown += async (_, _) => {
            try {
                Task<bool> No() => Task.FromResult(false);
                async Task Do(Task t) {
                    while (!t.IsCompleted)
                        await Task.Delay(10);
                    await t;
                }
                var body = Find(b, "Body");
                var ini = body.Inis[0];
                using (var w = new IniEditor(s, body, No)) {
                    w.Show();
                    await Task.Delay(100);
                    T("editor opens unchanged", !w.Changed);
                    await Do(w.SaveNow());
                    w.Box.AppendText("; hi\r\n");
                    await Do(w.SaveNow());
                    T("editor saves, keeps line endings", File.ReadAllText(ini).EndsWith("; hi\n") && !File.ReadAllText(ini).Contains('\r'));
                    await Press(w, "Last version");
                    T("the last version comes back", w.Changed && !w.Box.Text.Contains("; hi"));
                    await Press(w, "Save");
                    T("and saves", !File.ReadAllText(ini).Contains("; hi"));
                    var fb = Tree(w).OfType<TextBox>().First(x => !x.Multiline);
                    fb.Text = "hash";
                    Call(w, "FindNext");
                    T("find", w.Box.SelectedText.Equals("hash", StringComparison.OrdinalIgnoreCase));
                    fb.Text = "[*(";
                    Call(w, "FindNext");
                    T("find with odd characters", true, Get<Label>(w, "info").Text);
                    File.AppendAllText(ini, "; outside\n");
                    w.Box.AppendText("; mine");
                    Bot.OnBox = (_, _) => DialogResult.No;
                    await Do(w.SaveNow());
                    T("a change made elsewhere isn't overwritten without asking", File.ReadAllText(ini).Contains("; outside"), LastBox);
                    w.Close();
                    T("closing with unsaved changes can be refused", w.Visible);
                    Bot.OnBox = (_, x) => x == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
                    Pic(w, "editor");
                    w.Close();
                }
                var lat = Mod(b, "Old", "");
                File.WriteAllBytes(lat + "\\Old.ini", Encoding.Latin1.GetBytes("; café\r\n"));
                using (var w = new IniEditor(s, Find(b, "Old"), No)) {
                    w.Show();
                    w.Box.AppendText("; 帽子\r\n");
                    Bot.Boxes.Clear();
                    await Do(w.SaveNow());
                    var t = File.ReadAllBytes(lat + "\\Old.ini");
                    bool lost = Encoding.Latin1.GetString(t).Contains("??");
                    T("letters an old file can't hold aren't turned into ??", !lost, Encoding.Latin1.GetString(t) + LastBox);
                    Bot.OnBox = (_, x) => DialogResult.Yes;
                    w.Close();
                }
                var mix = Mod(b, "Mix", "");
                File.WriteAllText(mix + "\\Mix.ini", "a = 1\r\nb = 2\nc = 3\r\n");
                using (var w = new IniEditor(s, Find(b, "Mix"), No)) {
                    w.Show();
                    T("mixed line endings open unchanged", !w.Changed);
                    w.Close();
                }
                var many = Mod(b, "Many", "a=1\n");
                Directory.CreateDirectory(many + "\\sub");
                File.WriteAllText(many + "\\sub\\two.ini", "b=2\n");
                using (var w = new IniEditor(s, Find(b, "Many"), No)) {
                    w.Show();
                    var cb = Tree(w).OfType<ComboBox>().First();
                    w.Box.AppendText("x");
                    Bot.OnBox = (_, _) => DialogResult.No;
                    cb.SelectedIndex = 1 - cb.SelectedIndex;
                    T("switching files with unsaved changes can be refused", w.Changed);
                    Bot.OnBox = (_, _) => DialogResult.Yes;
                    cb.SelectedIndex = 1 - cb.SelectedIndex;
                    T("and allowed", w.Box.Text.Contains("b=2") || w.Box.Text.Contains("a=1"));
                    File.Delete(many + "\\sub\\two.ini");
                    w.Box.AppendText("z");
                    Bot.Boxes.Clear();
                    await Do(w.SaveNow());
                    T("a file deleted while open is handled", unhandled.Count == 0, LastBox);
                    w.Close();
                }
                using (var w = new PresetWindow(s, Find(b, "Body"), No)) {
                    w.Show();
                    await Task.Delay(80);
                    foreach (var x in Buttons(w).ToList()) {
                        x.PerformClick();
                        await Task.Delay(60);
                    }
                    T("every preset button works",
                    Presets.Read(s, body).All(c => Presets.Current(s, c) == c.Values.OrderBy(double.Parse).Last()),
                    File.ReadAllText(Path.Combine(b.Mods, "d3dx_user.ini")));
                    Pic(w, "presets");
                    w.Close();
                }
                var lots = new StringBuilder("[Constants]\n");
                for (int i = 0; i < 14; i++)
                    lots.Append("global persist $v" + i + " = 0\n");
                for (int i = 0; i < 14; i++)
                    lots.Append("[KeyV" + i + "]\nkey = " + (char)('a' + i) + "\ntype = cycle\n$v" + i + " = "
                    + string.Join(",", Enumerable.Range(0, i == 3 ? 24 : 3)) + "\n");
                Mod(b, "Lots", lots.ToString());
                using (var w = new PresetWindow(s, Find(b, "Lots"), No)) {
                    w.Show();
                    await Task.Delay(150);
                    Pic(w, "presetslots");
                    w.Close();
                }
            } catch (Exception e) {
                T("test ran to the end", false, e.ToString());
            }
            host.Close();
        };
        Application.Run(host);
    }
}
