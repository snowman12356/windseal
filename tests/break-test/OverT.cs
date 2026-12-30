namespace WwmTool;

// The overlay, over a window of our own that plays the game. The tests' desktop has no window in front, so the test says which one is
public static partial class Drive {
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint GetDesktopWindow();
    [System.Runtime.InteropServices.DllImport("user32")] static extern nint SendMessage(nint h, int m, nint w, nint l);

    static void Run_overlay() {
        var b = New("a");
        using var loader = new FakeLoader();
        nint front = 0;
        GameWindow.Front = () => front;
        loader.Version = 10;
        Gui(async f => {
            using var game = new Form { Text = "not the game", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new(0, 0, 1600, 1000), BackColor = Color.DarkSlateGray, ShowInTaskbar = false };
            var own = game.Handle;
            GameWindow.Is = h => h == own;
            var s = Get<Settings>(f, "s");
            var hunter = Get<Hunter>(f, "hunter");
            var o = f.Over;
            await Wait(() => hunter.Connected);
            game.Show();
            front = own;
            T("closed at first", !o.Open && !o.Visible);
            T("the keys are Insert and Caps Lock", KeyNames.Code(s.OverlayKey) == Keys.Insert && KeyNames.Code(s.MouseKey) == Keys.Capital);
            var find = Get<FindStep>(f, "Find");
            var grab = Get<AntdUI.Button>(f, "grab");

            f.KeyPressed(1, f.Handle);
            T("the key does nothing over another window", !o.Open);
            await Wait(() => loader.Watched.app != 0, 2000);
            T("the loader is told which keys to watch", loader.Watched == ((uint)Environment.ProcessId, (uint)Keys.Insert, (uint)Keys.Capital), loader.Watched + "");
            loader.Press(0);
            await Wait(() => o.Open, 2000);
            T("it asks the loader to bring it to the front", loader.Front == (int)o.Handle);
            front = o.Handle;
            await Task.Delay(300);
            T("the key opens it, with the mouse on it", o.Open && o.Visible && o.Mouse && o.TopMost);
            T("it's on the game, at the right", game.Bounds.Contains(o.Bounds) && o.Left > game.Width / 2, o.Bounds + "");
            T("step 1 is in it, and it has started", grab.FindForm() == o && grab.Visible && f.Live.Active);
            var tip = Get<Label>(find, "overlayTip");
            T("the overlay doesn't tell about itself", !tip.Visible);
            string Row() => string.Join(",", Tree(grab.FindForm()).OfType<AntdUI.Button>().Where(x => x.Parent == grab.Parent && x.Visible).OrderBy(x => x.Top).ThenBy(x => x.Left).Select(x => x.Text));
            T("the buttons keep their order", Row() == "Get my character,Grab NPC,Grab my outfit,Grab mesh,All meshes,Something else…,Freeze frame", Row());
            T("nothing is cut off", Tree(o).OfType<AntdUI.Button>().Where(x => x.Visible).All(x => x.Right <= x.Parent.Width + 1), string.Join(", ", Tree(o).OfType<AntdUI.Button>().Where(x => x.Visible && x.Right > x.Parent.Width).Select(x => x.Text)));
            Pic(o, "find");

            // playing beside it
            front = own;
            await Wait(() => !o.Mouse, 2000);
            int Ex() => typeof(Control).GetProperty("CreateParams", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(o) is System.Windows.Forms.CreateParams p ? p.ExStyle : 0;
            T("clicking the game: it stays, see-through, and clicks go to the game", o.Open && o.Visible && !o.Mouse && (Ex() & 0x20) != 0 && o.Opacity < .9);
            Pic(o, "playing");
            loader.Down = 2;
            loader.Press(1);
            await Wait(() => o.Mouse, 2000);
            front = o.Handle;
            await Task.Delay(400);
            T("holding the mouse key brings the mouse", o.Mouse && (Ex() & 0x20) == 0);
            loader.Down = 0;
            await Wait(() => !o.Mouse, 2000);
            front = own;
            await Task.Delay(300);
            T("letting go gives it back to the game, and it stays", !o.Mouse && o.Open && o.Visible);
            front = GetDesktopWindow();
            await Task.Delay(500);
            T("it goes away over another program", !o.Visible && o.Open);
            front = own;
            await Wait(() => o.Visible, 2000);
            T("and is back with the game", o.Visible);
            loader.Press(0);
            await Wait(() => o.Mouse, 2000);
            front = o.Handle;
            await Task.Delay(100);
            T("the first key brings the mouse", o.Mouse && o.Open);

            // the list, and hiding
            front = o.Handle;
            await Press(o, "All meshes", 400);
            var hg = Get<DataGridView>(f, "hg");
            T("the list of meshes is in it", hg.FindForm() == o && hg.Visible && hg.Rows.Count == loader.Meshes, hg.Rows.Count + "");
            Call(f, "Mark", new List<uint> { 0x10000002 });
            await Task.Delay(200);
            uint Look() => loader.Look;
            uint Flag(uint id) => hunter.Rows().First(r => r.Ib == id).Flag & 57;   // 2 and 4: asking for its picture
            T("what's picked is yellow, steady", hunter.Rows().Count(r => (r.Flag & 1) != 0) == 1 && Flag(0x10000002) == 1 && Look() == 1, Flag(0x10000002) + " " + Look());
            hunter.Want(new() { 0x10000002 });
            hunter.Together(new() { 0x10000003 });
            hunter.Want(new());
            hunter.Together(new());
            T("reading its picture doesn't change that", Flag(0x10000002) == 1);
            Pic(o, "list");
            await Press(o, "Hide for now", 200);
            Pic(o, "hidden");
            T("Hide for now works from here", loader.Hidden.SequenceEqual(new[] { 0x10000002u }));
            await Press(o, "Show all hidden", 200);
            await Press(o, "Back", 200);

            // your mods
            Call(f, "Mark", new List<uint>());
            await Press(o, "My mods", 200);
            var mg = Tree(o).OfType<DataGridView>().First(x => x != hg);
            T("the mods are in it", mg.Visible && !hg.Visible && mg.Rows.Count == Mods.List(s).Count && mg.Rows.Count > 1, mg.Rows.Count + "");
            AntdUI.Checkbox full_() => Get<AntdUI.Checkbox>(f, "full");
            uint[] Lit() => hunter.Rows().Where(r => (r.Flag & 1) != 0).Select(r => r.Ib).Order().ToArray();
            ModMaker.MakeMod(s, "Two things", "", 0x10000002, new[] { Set(b, "10000002") + "\\10000002_t00.png" });
            var click = typeof(DataGridView).GetMethod("OnCellClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            void Click(string mod, int col) => click.Invoke(mg, new object[] { new DataGridViewCellEventArgs(col, mg.Rows.Cast<DataGridViewRow>().First(r => ((Mod)r.Tag).Name == mod).Index) });
            await Wait(() => mg.Rows.Cast<DataGridViewRow>().Any(r => ((Mod)r.Tag).Name == "Two things"), 3000);
            string There(string mod) => mg.Rows.Cast<DataGridViewRow>().First(r => ((Mod)r.Tag).Name == mod).Cells[2].Value + "";
            T("a new mod turns up, and it says what's on screen", There("Two things") == "on screen" && There("HideUI") == "", There("Two things") + "/" + There("HideUI"));
            Click("Two things", 1);
            T("clicking a mod: what it changes is pink", Flag(0x10000002) == 9 && Look() == 1 && Lit().SequenceEqual(new[] { 0x10000002u }) && mg.SelectedRows.Count == 1, Lit().Length + "");
            Pic(o, "mods");
            await Task.Delay(1000);
            T("and goes on blinking", Lit().Length == 1 && mg.SelectedRows.Count == 1);
            Click("HideUI", 1);
            T("a mod without a mesh says so, and the other stops", Lit().Length == 0 && Tree(o).OfType<Label>().Any(x => x.Text.Contains("nothing to show")));
            Click("Two things", 1);
            Click("Two things", 1);
            T("clicked twice: it stops", Lit().Length == 0 && mg.SelectedRows.Count == 0);
            Click("Two things", 1);
            int boxes = Bot.Boxes.Count;
            Click("Two things", 0);
            await Wait(() => Mods.List(s).Any(x => x.Name == "Two things" && !x.On) && !Get<bool>(o, "busy"), 5000);
            T("and stays pink, though it's off", Flag(0x10000002) == 9, Flag(0x10000002) + "");
            T("its switch turns it off, and it stays picked", Mods.List(s).Any(x => x.Name == "Two things" && !x.On) && mg.SelectedRows.Count == 1 && (string)mg.SelectedRows[0].Cells[0].Value == "Off");
            int loads = loader.Reloads;
            await Press(o, "Refresh mods", 100);
            await Wait(() => !Get<bool>(o, "busy"), 5000);
            T("Refresh mods loads them again", loader.Reloads == loads + 1 && Tree(o).OfType<Label>().Any(x => x.Text == "Your mods are loaded again."), loads + " " + loader.Reloads);
            Call(f, "Mark", new List<uint>());
            await Press(o, "Make a mod", 200);
            Call(f, "Mark", new List<uint> { 0x10000002 });
            T("picked in the list while the mod is off: yellow", Flag(0x10000002) == 1);
            await (Task)f.ModList.GetType().GetMethod("Switch").Invoke(f.ModList, new object[] { Mods.List(s).First(x => x.Name == "Two things") });
            Call(f, "Mark", new List<uint> { 0x10000002 });
            T("and with the mod on: pink", Flag(0x10000002) == 9);
            s.Blinking = true;
            f.Tick();
            T("Blinks in Preferences: it blinks", Look() == 0 && (Flag(0x10000002) & 1) == 1);
            s.Blinking = false;
            loader.Version = 8;
            Call(f, "Mark", new List<uint> { 0x10000003 });
            T("an older loader isn't asked for colours", !hunter.InColour && Lit().Length == 1);
            loader.Version = 10;
            Call(f, "Mark", new List<uint>());
            await Press(o, "Something else", 300);
            T("the questions blink, since a colour can't show on everything", Look() == 0 && Lit().Length > 0, Look() + " " + Lit().Length);
            await Press(o, "Cancel", 200);
            await Press(o, "Start", 500);
            await Press(o, "My mods", 100);
            await Press(o, "Make a mod", 200);
            T("back in step 1 nothing of the mod is shown", Lit().Length == 0 && grab.Parent.Visible);
            f.Bad(new UserError("Something to say."));
            T("messages are a line in it, not a box over the game", Bot.Boxes.Count == boxes && Tree(o).OfType<Label>().Any(x => x.Text == "Something to say."));

            // one mesh: a list with what's clicked in 3D
            MeshWindow g = null;
            Bot.OnForm = x => { if (x is MeshWindow q) g = q; };
            await Press(o, "Grab mesh", 100);
            await Wait(() => g is { Visible: true } && g.List.Rows.Count > 0, 9000);
            uint Id(int row) => (uint)g.List.Rows[row].Tag;
            T("Grab mesh opens beside the overlay, with a list", g != null && g.Owner == o && !g.Bounds.IntersectsWith(o.Bounds) && g.List.Rows.Count == loader.Meshes, g?.List.Rows.Count + "");
            T("the nearest first: the other person's, then what has no place, then your own", Id(0) == 0x10000003 && Id(1) == 0x10000004 && Id(g.List.Rows.Count - 1) == 0x10000002,
                string.Join(",", g.List.Rows.Cast<DataGridViewRow>().Select(r => ((uint)r.Tag & 15) + "")));
            T("it says how far, and what's yours", (g.List.Rows[0].Cells[2].Value + "") == "3.0 m" && (g.List.Rows[g.List.Rows.Count - 1].Cells[2].Value + "") == "On you", g.List.Rows[0].Cells[2].Value + "");
            await Wait(() => g.View != null, 5000);
            T("the nearest is there at once, in 3D and in the game", g.View is { LookOnly: true } && g.Picked.SequenceEqual(new[] { 0x10000003u }) && Lit().SequenceEqual(new[] { 0x10000003u }));
            Pic(g, "mesh");
            g.List.CurrentCell = g.List.Rows[2].Cells[1];
            await Wait(() => g.View != null && Lit().SequenceEqual(new[] { Id(2) }), 5000);
            T("clicking another shows that one", Lit().SequenceEqual(new[] { Id(2) }) && g.View != null);
            loader.Meshes = 4;   // two of them went off screen
            await Wait(() => hunter.Meshes(true).Count == 4, 5000);
            T("two went off screen", hunter.Meshes(true).Count == 4, hunter.Meshes(true).Count + "");
            var had = g.View;
            await Press(g, "Refresh", 100);
            await Wait(() => g.List.Rows.Count == 4 && g.View != null && g.View != had && Get<AntdUI.Button>(g, "refresh").Enabled, 6000);
            T("Refresh reads the shapes again too", g.View != null && g.View != had && had.IsDisposed);
            T("Refresh starts over with the nearest", Id(0) == 0x10000003 && g.List.Rows.Count == loader.Meshes && g.Picked.SequenceEqual(new[] { 0x10000003u }));
            loader.Meshes = 6;
            g.LeaveOut(0);
            T("right-clicked: red, and not picked", g.Picked.Count == 0 && g.List.Rows[0].DefaultCellStyle.BackColor.R > 90 && Lit().Length == 0);
            g.List.SelectAll();
            T("picking everything leaves it out", g.Picked.Count == g.List.Rows.Count - 1 && !g.Picked.Contains(0x10000003), g.Picked.Count + "");
            Pic(g, "left out");
            await Press(g, "Refresh", 100);
            await Wait(() => g.List.Rows.Count == loader.Meshes && Get<AntdUI.Button>(g, "refresh").Enabled, 6000);
            T("still left out after Refresh", !g.Picked.Contains(0x10000003) && g.List.Rows[0].DefaultCellStyle.BackColor.R > 90);
            g.LeaveOut(0);
            g.List.ClearSelection();
            g.List.CurrentCell = g.List.Rows[0].Cells[1];
            g.List.Rows[0].Selected = true;
            T("right-clicked again: it can be picked", g.Picked.SequenceEqual(new[] { 0x10000003u }));
            await Press(g, "Hide for now", 200);
            T("Hide for now from there", loader.Hidden.SequenceEqual(new[] { 0x10000003u }));
            await Press(g, "Show again", 200);
            await Press(g, "Pick nothing", 200);
            T("Pick nothing", g.Picked.Count == 0 && g.View == null && Lit().Length == 0 && !Get<AntdUI.Button>(g, "get").Enabled);
            B(g, "All meshes").PerformClick();
            await Wait(() => hg.Visible, 4000);
            T("All meshes goes to the full list", hg.Visible && full_().Checked && hg.Rows.Count == loader.Meshes);
            await Press(o, "Back", 200);
            g = null;
            await Press(o, "Grab mesh", 100);
            await Wait(() => g is { Visible: true } && g.List.Rows.Count > 0, 9000);
            g.Close();
            await Wait(() => !Get<bool>(f, "Busy"), 4000);
            var rest = Path.Combine(s.Textures, ".meshes");
            bool atOnce = !Directory.Exists(rest);
            await Wait(() => !Directory.Exists(rest), 3000);
            T("closed: nothing lights up, and nothing is left behind", Lit().Length == 0 && !Directory.Exists(rest),
                "lit " + Lit().Length + ", gone at once " + atOnce + ", left: " + (Directory.Exists(rest) ? string.Join(",", Directory.GetFileSystemEntries(rest, "*", SearchOption.AllDirectories).Select(Path.GetFileName)) : "") + " " + Log.Tail(Log.At, 400));

            // Export to folder from Grab mesh
            var ask0 = CharacterWindow.AskFolder;
            var mine = Path.Combine(s.Textures, "..", "from grab mesh");
            CharacterWindow.AskFolder = _ => Directory.CreateDirectory(mine).FullName;
            g = null;
            await Press(o, "Grab mesh", 100);
            await Wait(() => g is { Visible: true } && g.List.Rows.Count > 0, 9000);
            await Press(g, "Export to folder", 100);
            bool Said() => Tree(o).OfType<Label>().Any(x => x.Text.StartsWith("Exported to "));
            await Wait(() => !Get<bool>(f, "Busy") && Said(), 9000);
            T("Grab mesh exports to a folder, and over the game says so in a line",
                Said() && Directory.GetDirectories(mine) is { Length: 1 } made && Directory.GetFiles(made[0], "*_t00.png").Length == 1 && o.Open);
            CharacterWindow.AskFolder = ask0;

            // a question is open on it, and the person goes to the big window with Alt+Tab (2026-12-30: it was left out of sight, and nothing could be clicked)
            var raised = new List<nint>();
            var real = GameWindow.ToFront;
            GameWindow.ToFront = h => { raised.Add(h); return true; };
            AskWindow ask = null;
            Bot.OnForm = x => ask = x as AskWindow;
            f.BeginInvoke(() => f.NameThing("10000001"));
            await Wait(() => ask != null, 3000);
            front = f.Handle;
            Call(f, "OnActivated", EventArgs.Empty);
            await Task.Delay(300);
            T("a question on it: the overlay stays under it", ask is { Visible: true } && ask.Owner == o && o.Open && o.Visible);
            T("and the question comes to the front", ask != null && raised.LastOrDefault() == ask.Handle);
            ask.DialogResult = DialogResult.Cancel;
            await Wait(() => !ask.Visible, 3000);
            await Task.Delay(100);
            raised.Clear();
            Call(f, "OnActivated", EventArgs.Empty);
            await Task.Delay(100);
            T("answered: the big window has step 1 again", !o.Open && !o.Visible && grab.FindForm() == f && raised.Count == 0);
            GameWindow.ToFront = real;
            f.KeyPressed(1, own);
            await Wait(() => o.Open, 2000);
            front = o.Handle;
            await Task.Delay(300);

            // someone's window opens beside it, and the big window takes over for step 2
            CharacterWindow w = null;
            Bot.OnForm = x => w = x as CharacterWindow;
            Directory.CreateDirectory(s.Previews);
            await Press(o, "Grab NPC", 100);
            await Wait(() => w != null, 9000);
            await Task.Delay(200);
            T("Grab NPC opens beside it, on top of the game", w != null && w.TopMost && !w.Bounds.IntersectsWith(o.Bounds) && w.Owner == o, w?.Bounds + " " + o.Bounds);
            f.KeyPressed(1, front);
            T("the key doesn't close it with that open", o.Open);
            B(w, "Grab all").PerformClick();
            await Wait(() => !o.Open && f.Change.setDir != null, 9000);
            await Task.Delay(200);
            T("then step 2 is in the big window", !o.Open && !o.Visible && f.On("Make a mod") && Get<int>(f, "stepNow") == 2);
            f.Make.Step(1);
            T("and step 1 is back in it", grab.FindForm() == f && f.Live.Active);
            await Task.Delay(100);
            T("in the same order", Row() == "Get my character,Grab NPC,Grab my outfit,Grab mesh,All meshes,Something else…,Freeze frame,Cancel", Row());
            Pic(f, "back");
            Bot.OnForm = null;

            // often, in every order
            for (int i = 0; i < 20; i++) {
                f.KeyPressed(1 + i % 3 / 2, own);
                front = i % 2 == 0 ? own : o.Handle;
                await Task.Delay(15);
            }
            o.Shut();
            await Task.Delay(100);
            T("20 presses: closed, step 1 in its place, nothing blinks", !o.Open && !o.Visible && grab.FindForm() == f && hunter.Rows().All(r => (r.Flag & 1) == 0));

            // its size: dragged by an edge or a corner
            front = own;
            f.KeyPressed(1, own);
            await Wait(() => o.Open, 2000);
            front = o.Handle;
            await Task.Delay(300);
            var usual = o.Size;
            int Hit(int x, int y) {
                var p = o.PointToScreen(new Point(x, y));
                return (int)SendMessage(o.Handle, 0x84, 0, p.Y << 16 | p.X & 0xFFFF);
            }
            var (wd, ht) = (o.ClientSize.Width, o.ClientSize.Height);
            var at = new[] { new Point(2, ht / 2), new(wd - 3, ht / 2), new(wd / 2, 2), new(2, 2), new(wd - 3, 2), new(wd / 2, ht - 3), new(2, ht - 3), new(wd - 3, ht - 3) };
            var hits = string.Join(",", at.Select(p => Hit(p.X, p.Y)));
            T("Windows is told where the edges and corners are", hits == "10,11,12,13,14,15,16,17" && Hit(wd / 2, ht / 2) == 1, hits);
            T("and nothing of the overlay lies over them", at.All(p => o.GetChildAtPoint(p) == null));
            bool Whole() => Tree(o).OfType<AntdUI.Button>().Where(x => x.Visible).All(x => x.Right <= x.Parent.Width + 1
                && o.RectangleToClient(x.RectangleToScreen(x.ClientRectangle)).Bottom <= o.ClientSize.Height - o.LogicalToDeviceUnits(62));
            async Task Drag(int width, int height) {
                SendMessage(o.Handle, 0x231, 0, 0);
                o.Size = new(width, height);
                SendMessage(o.Handle, 0x232, 0, 0);
                await Task.Delay(300);
            }
            await Drag(o.MinimumSize.Width, o.MinimumSize.Height);
            T("as small as it goes: no button is cut off", o.Size == o.MinimumSize && Whole(), o.Size + "");
            Pic(o, "small");
            await Drag(720, 900);
            T("larger: it stays on the game, and no button is cut off", o.Size == new Size(720, 900) && game.Bounds.Contains(o.Bounds) && Whole(), o.Bounds + "");
            T("the size is saved", Settings.Load() is { OverlayWide: > 0, OverlayHigh: > 0 } k && Math.Abs(o.LogicalToDeviceUnits(k.OverlayWide) - 720) <= 1);
            Pic(o, "large");
            var there = o.Location;
            await Task.Delay(300);
            T("and it stays where it was put", o.Location == there, there + " " + o.Location);
            o.Shut();
            await Task.Delay(100);
            f.KeyPressed(1, own);
            await Wait(() => o.Open, 2000);
            T("it's as large the next time", Math.Abs(o.Width - 720) <= 1 && Math.Abs(o.Height - 900) <= 1, o.Size + " usual " + usual);
            o.Shut();
            await Task.Delay(100);
            f.KeyPressed(1, own);
            game.Close();
            await Wait(() => !o.Open, 2000);
            T("the game ends: it's gone", !o.Open && !o.Visible && grab.FindForm() == f);

            // the keys, in Preferences
            PreferencesWindow p = null;
            Bot.OnForm = x => p = x as PreferencesWindow;
            f.BeginInvoke(async () => await Press(f, "Preferences"));
            await Wait(() => p != null);
            await Task.Delay(150);
            Pic(p, "keys");
            string Says() => string.Join(" ", Tree(p).OfType<Label>().Select(x => x.Text));
            p.Overlay.PerformClick();
            T("it waits for a key", p.Overlay.Text.StartsWith("Press a key"));
            p.Overlay.Take(Keys.W);
            T("a key for playing isn't taken", p.Overlay.Raw == "VK_INSERT" && Says().Contains("W is for playing"));
            p.Overlay.Take(Keys.F10);
            T("nor F10", p.Overlay.Raw == "VK_INSERT" && Says().Contains("F10"));
            p.Overlay.Take(Keys.Capital);
            B(p, "Save").PerformClick();
            T("not both the same", p.Visible && Says().Contains("Both keys"));
            p.Overlay.Take(Keys.F8);
            p.Mouse.Take(Keys.Delete);
            T("Delete leaves none", p.Mouse.Raw == "" && p.Mouse.Text == "None");
            B(p, "Save").PerformClick();
            await Wait(() => !p.Visible);
            T("saved", Settings.Load() is { OverlayKey: "VK_F8", MouseKey: "" });
            f.Go("Make a mod");
            f.Make.Step(1);
            await Task.Delay(400);
            T("Make a mod tells about the overlay, with the key that's set", tip.Visible && tip.Text.Contains("press F8 "), tip.Visible + " " + tip.Text);
            Pic(f, "tip");
            Bot.OnForm = null;
            Quiet("Overlay");
        });
    }
}
