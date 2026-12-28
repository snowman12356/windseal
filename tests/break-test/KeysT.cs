using System.Reflection;
namespace WwmTool;

public static partial class Drive {
    static void Run_picture() {
        var b = New("a");
        var body = b.M("Body");
        Directory.CreateDirectory(body + "\\deeper");
        File.WriteAllText(body + "\\a broken.png",
        "not a picture");
        Png(body + "\\aa_alpha.png", 8, 8, Color.White);
        Png(body + "\\deeper\\0 deep.png", 40, 40, Color.Blue);
        Png(body + "\\shot.jpg", 1600,
        900, Color.Teal);
        Gui(async f => {
            var g = Grid(f);
            var pane = Get<KeyPane>(f, "pane");
            f.Go("My mods");
            await Task.Delay(250);
            List<PictureBox> Boxes() =>
            Tree(pane).OfType<PictureBox>().ToList();
            async Task Click(string n) {
                var row = g.Rows.Cast<DataGridViewRow>()
                .First(q => ((Mod)q.Tag).Name == n).Index;
                g.CurrentCell = g.Rows[row].Cells[1];
                Call(g, "OnCellClick",
                new DataGridViewCellEventArgs(1, row));
                await Task.Delay(250);
            }
            await Click("Body");
            T("the first picture that opens is shown, not the broken, see-through or deeper one",
                Boxes().Count == 1 && ((Bitmap)Boxes()[0].Image).GetPixel(5, 5).G > 100 && Boxes()[0].Width > Boxes()[0].Height,
                Boxes().Count + " pictures");
            T("it fits inside the panel", Boxes().Count == 1 && Boxes()[0].Right <= pane.Width,
                Boxes().FirstOrDefault()?.Bounds.ToString());
            Pic(f, "picture");
            Boxes()[0].GetType().GetMethod("OnClick", All)
                .Invoke(Boxes()[0], new object[] { EventArgs.Empty });
            T("clicking it opens the file", Bot.Started.LastOrDefault()?.Contains("shot.jpg") == true,
                Bot.Started.LastOrDefault());
            var moved = Err(() => File.Move(body + "\\shot.jpg", body + "\\shot2.jpg"));
            T("the file isn't held open", moved == null, moved);
            await Click("Hat");
            T("a mod with no picture shows none", Boxes().Count == 0, Boxes().Count + " pictures");
        });
    }

    static void Run_keys() {
        if (Mine("TEST_MODS") is not { } mine)
            return;
        var b = New("a");
        foreach (var n in new[] { "Default_Nude",
        "HideUI" }) {
            Directory.CreateDirectory(b.M(n));
            File.Copy(Directory.GetFiles(mine + @"\Mods", n + ".ini", SearchOption.AllDirectories)[0],
            b.M(n + "\\" + n + ".ini"),
            true);
        }
        var many = new System.Text.StringBuilder("[Constants]\n");
        for (int i = 0; i < 18; i++)
            many.Append("[KeyThing_with_a_long_name_"
        + i + "]\nkey = ctrl alt no_shift VK_F" + (i % 12 + 1) + "\nkey = " + (char)('a' + i) + "\ntype = "
        + (i % 3 == 0 ? "hold" : i % 3 == 1 ? "toggle" : "cycle") + "\n$v" + i + " = 1, 2, 3, 4, 5\n");
        Mod(b,
        "모자 Many", many.ToString());
        Mod(b, "Broken", "[Key]\nkey\n[KeyA]\nkey =\n[KeyB]\nkey = b\ntype\n$ =\n=\n");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var g = Grid(f);
            var pane = Get<KeyPane>(f, "pane");
            string Said() =>
            string.Join(" | ",
                Tree(pane).Select(c => c is KeyRow r ? r.AccessibleName : c is Label l ? l.Text : null).Where(x => x != null));
            async Task Click(string n,
                int col = 1) {
                var r = g.Rows.Cast<DataGridViewRow>()
                    .First(q => ((Mod)q.Tag).Name == n);
                g.CurrentCell = r.Cells[1];
                Call(g, "OnCellClick",
                    new DataGridViewCellEventArgs(col,
                        r.Index));
                await Task.Delay(120);
            }
            f.Go("My mods");
            await Task.Delay(250);
            int wide = g.Width;
            T("no keys column, and nothing beside the list at first",
                !g.Columns[3].Visible && !pane.Visible);
            await Click("Default_Nude");
            T("clicking a mod opens its keys",
                pane.Visible && Said().Contains("Alt+5: Breasts") && Said().Contains("\\: Toggle") && g.Width < wide, Said());
            Pic(f,
                "pane");
            await Click("HideUI");
            T("clicking another one shows its keys", Said().Contains("5: ") && !Said().Contains("Alt+5"),
                Said());
            await Click("Hat");
            T("a mod with none says so", Said().Contains("No keys"), Said());
            await Click("Broken");
            T("a broken .ini causes no error",
                unhandled.Count == 0, Said());
            await Click("모자 Many");
            T("many keys scroll",
                Tree(pane).OfType<KeyRow>().Count() == 36 && Tree(pane).OfType<FlowLayoutPanel>().First().VerticalScroll.Visible);
            Pic(f, "many");
            g.CurrentCell = g.Rows.Cast<DataGridViewRow>()
                .First(q => ((Mod)q.Tag).Name == "Default_Nude").Cells[1];
            await Task.Delay(150);
            T("it follows the arrow keys",
                Said().StartsWith("✕ | Default_Nude") || Said().Contains("Default_Nude"), Said()[..Math.Min(80, Said().Length)]);
            await Press(f,
                "Turn on / off");
            T("turning the mod off is shown", Said().Contains("Mod is off"), Said());
            await Press(f, "Turn on / off");
            var c = Presets.Read(s,
                Find(b, "Default_Nude"))
                .First(x => x.Title == "Breasts");
            Presets.Set(s, c, "2");
            await Click("Default_Nude");
            T("it shows the setting it's on", Said().Contains("(now 2)"),
                Said());
            // changing keys by pressing them
            KeyRow Row(string title) =>
                Tree(pane).OfType<KeyRow>()
                    .First(r => r.AccessibleName.Contains(": " + title));
            async Task Tap(string title, Keys k,
                    bool up = false) {
                var r = Row(title);
                Call(r, "Begin");
                object[] a = { new Message(),
                    k };
                typeof(KeyRow).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                    .Invoke(r, a);
                if (up)
                    Call(r, "OnKeyUp",
                    new KeyEventArgs(k & Keys.KeyCode));
                await Task.Delay(350);
                while (f.UseWaitCursor)
                    await Task.Delay(20);
            }
            var ini = b.M("Default_Nude\\Default_Nude.ini");
            var orig = File.ReadAllText(ini);
            Call(Row("Breasts"),
                "Begin");
            await Task.Delay(60);
            Pic(f, "press");
            object[] no = {
                new Message(), Keys.Escape };
            typeof(KeyRow).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                .Invoke(Row("Breasts"), no);
            await Task.Delay(60);
            T("Esc while waiting changes nothing and keeps the section open",
                File.ReadAllText(ini) == orig && pane.Visible);
            await Tap("Breasts", Keys.Control | Keys.F9);
            var now = File.ReadAllText(ini);
            T("pressing Ctrl+F9 changes that key",
                Said().Contains("Ctrl+F9: Breasts") && Said().Contains("Saved"), Said());
            T("only that one line of the .ini changed",
                now.Split('\n').Zip(orig.Split('\n')).Count(x => x.First != x.Second) == 1 && now.Contains("key = ctrl no_alt no_shift VK_F9"),
                string.Join(" / ", now.Split('\n').Except(orig.Split('\n'))));
            T("the old file is kept",
                Directory.GetFiles(b.Home + "\\Ini history", "*.ini", SearchOption.AllDirectories).Any(x => File.ReadAllText(x) == orig));
            Pic(f, "changed");
            await Tap("Toggle", Keys.OemPeriod);
            T("a key that ignored Ctrl and Alt still does",
                File.ReadAllText(ini).Contains("key = VK_OEM_PERIOD") && Said().Contains(".: Toggle"), Said());
            await Tap("Hip Phys", Keys.Menu,
                true);
            T("Alt by itself", File.ReadAllText(ini).Contains("key = VK_MENU"), Said());
            await Tap("Hip Phys", Keys.Alt | Keys.F4);
            T("Alt+F4 is ignored",
                File.ReadAllText(ini).Contains("key = VK_MENU"));
            typeof(KeyRow).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                .Invoke(Row("Hip"), new object[] { new Message(), Keys.Escape });
            await Tap("Hip Phys", Keys.J);
            T("a plain letter warns the game may use it", Said().Contains("The game may use J too"),
                Said());
            Bot.Boxes.Clear();
            Bot.OnBox = (_, _) => DialogResult.No;
            await Tap("Hip Phys",
                Keys.Control | Keys.F9);
            T("a key already used here is asked about, No keeps the old one",
                LastBox.Contains("another setting of this mod") && !File.ReadAllText(ini).Split('\n').Skip(20).Any(x => x.Contains("zz")) && Said().Contains("J: Hip"),
                LastBox);
            await Tap("Hip Phys", Keys.D5);
            T("so is one another mod uses", LastBox.Contains("HideUI"), LastBox);
            Bot.OnBox = (_,
                x) => x == MessageBoxButtons.YesNo
                ? DialogResult.Yes
                : DialogResult.OK;
            await Tap("Hip Phys", Keys.D5);
            T("Yes uses it", Said().Contains("5: Hip"), Said());
            T("and both are marked as clashing",
                g.Rows.Cast<DataGridViewRow>().Count(r => (string)r.Cells[5].Value == "!") >= 2);
            T("the presets still work with the new keys",
                Presets.Read(s, Find(b, "Default_Nude")).Count == 4 && Mods.Check(s, Find(b, "Default_Nude")).All(x => x.Contains("is missing") || !x.Contains("line")),
                string.Join("; ", Mods.Check(s, Find(b, "Default_Nude")).Take(3)));
            File.AppendAllText(ini, "\n; edited elsewhere\n");
            File.WriteAllText(ini,
                "; new first line\n" + File.ReadAllText(ini));
            Bot.Boxes.Clear();
            await Tap("Breasts", Keys.F2);
            T("a file changed meanwhile isn't damaged",
                LastBox.Contains("has changed since"), LastBox);
            await Click("Hat");
            answers.Enqueue(new[] { "F3" });
            await Press(f, "Add an on/off key",
                400);
            T("Add an on/off key from the section", Said().Contains("F3: "), Said() + LastBox);
            await Click("Default_Nude");
            object[] esc = { new Message(), Keys.Escape };
            typeof(MainForm).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                .Invoke(f, esc);
            await Task.Delay(80);
            T("Esc closes it and the list is wide again", !pane.Visible && g.Width == wide);
            await Click("HideUI",
                0);
            T("the on/off switch doesn't open it", !pane.Visible && !Find(b, "HideUI").On);
            await Click("Hat");
            Call(Get<Label>(pane, "shut"), "OnClick",
                EventArgs.Empty);
            T("so does the ✕", !pane.Visible);
            Get<TextBox>(f, "modFind").Text = "ctrl+f9";
            await Task.Delay(60);
            T("search still finds keys",
                g.RowCount == 1 && ((Mod)g.Rows[0].Tag).Name == "Default_Nude");
            await Click("Default_Nude");
            Get<TextBox>(f,
                "modFind").Text = "zzz";
            await Task.Delay(60);
            T("no result closes it", !pane.Visible);
            Get<TextBox>(f,
                "modFind").Text = "";
            f.Size = f.MinimumSize;
            await Click("Default_Nude");
            await Task.Delay(150);
            T("the mod names still have room in the smallest window",
                g.Columns[1].Width > 120, g.Columns[1].Width + "");
            Pic(f, "small");
            f.Size = new(f.Width + 260,
                f.Height + 90);
            await Task.Delay(200);
            var fl = Tree(pane)
                .OfType<FlowLayoutPanel>()
                .First();
            T("resizing with it open keeps the words inside", fl.Controls.Cast<Control>().All(c => c.Right <= fl.ClientSize.Width),
                string.Join(",", fl.Controls.Cast<Control>().Select(c => c.Right)) + " in " + fl.ClientSize.Width);
        });
    }

    static void Run_rename() {
        var b = New("a");
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var g = Grid(f);
            var pane = Get<KeyPane>(f,
        "pane");
            f.Go("My mods");
            await Task.Delay(200);
            Order.Move(s, Find(b, "Hat"), 0);
            f.Go("My mods");
            await Task.Delay(100);
            var c = Presets.Read(s,
        Find(b, "Body"))
        .First(x => x.Values.Length == 3);
            Presets.Set(s, c, "2");
            Pick(f, m => m.Name == "Body");
            var row = g.CurrentRow.Index;
            Call(g, "OnCellClick",
        new DataGridViewCellEventArgs(1, row));
            await Task.Delay(150);
            Pic(f, "pane");
            var order = Mods.List(s)
        .FindIndex(m => m.Name == "Body");
            answers.Enqueue(new[] { "My body 帽子" });
            Call(Tree(pane).First(x => x.Name == "pencil"), "OnClick", EventArgs.Empty);
            await Task.Delay(400);
            var m2 = Find(b,
                "My body 帽子");
            T("the pencil renames it", m2 != null && Find(b, "Body") == null, LastBox);
            T("it stays selected, and the section shows the new name",
                Cur(f)?.Name == "My body 帽子" && Tree(pane).OfType<Label>().Any(l => l.Text == "My body 帽子"));
            T("its place, keys and presets stay",
                Mods.List(s).FindIndex(m => m.Name == "My body 帽子") == order && m2.RawKeys.Contains("Alt+6")
                    && Presets.Current(s, Presets.Read(s, m2).First(x => x.Values.Length == 3)) == "2",
                Names(s));
            object[] F2() =>
                new object[] { new Message(),
                Keys.F2 };
            async Task Key(string answer) {
                answers.Enqueue(answer == null ? null
                    : new[] { answer });
                typeof(MainForm).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                    .Invoke(f, F2());
                await Task.Delay(350);
            }
            await Key("Body again");
            T("F2 renames it",
                    Find(b, "Body again") != null, LastBox);
            await Key(null);
            T("closing the question changes nothing",
                    Find(b, "Body again") != null);
            await Key("BODY AGAIN");
            T("only capitals changed", Mods.List(s).Any(m => m.Name == "BODY AGAIN"),
                    Names(s));
            Bot.Boxes.Clear();
            await Key("Hat");
            T("a name that's taken is refused",
                    LastBox.Contains("already exists") && Mods.List(s).Any(m => m.Name == "BODY AGAIN"), LastBox);
            await Key("");
            T("an empty one too",
                    LastBox.Contains("can't be used"), LastBox);
            await Choose(f, "Rename");
            T("it's still in the menu",
                    Menu(f, "Rename") != null);
            f.Go("Tools");
            int n = forms.Count;
            typeof(MainForm).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                .Invoke(f, F2());
            await Task.Delay(150);
            T("F2 does nothing on other pages", forms.Count == n);
        });
    }

    static void Run_menu() {
        var b = New("a");
        Mod(b, "Red", Tex("R"));
        Dds4(b.M("Red\\c.dds"), 8,
        8);
        Gui(async f => {
            var g = Grid(f);
            var m = g.ContextMenuStrip;
            ToolStripMenuItem I(string t) =>
            AllItems(f)
                .FirstOrDefault(i => i.Text.StartsWith(t));
            f.Go("My mods");
            await Task.Delay(250);
            async Task<bool> Right(int row, int y = -1) {
                var r = row < 0
                ? new Rectangle(0, y, 400, 4)
                : g.GetCellDisplayRectangle(1, row, false);
                var e = new MouseEventArgs(MouseButtons.Right, 1, r.X + 30, r.Y + r.Height / 2, 0);
                Call(g,
                "OnMouseDown", e);
                if (row >= 0)
                    Call(g, "OnCellMouseDown", new DataGridViewCellMouseEventArgs(1, row, 5, 5, e));
                m.Show(g,
                e.Location);
                await Task.Delay(120);
                return m.Visible;
            }
            int R(string n) =>
            g.Rows.Cast<DataGridViewRow>().First(q => ((Mod)q.Tag).Name == n).Index;
            string Top() => m.Items.OfType<ToolStripMenuItem>().First().Text;
            T("a right click opens the menu on that mod", await Right(R("Body")) && Top() == "Body" && Cur(f).Name == "Body");
            T("it says which mod it clashes with",
                I("Conflicts with Red")?.Enabled == true && I("Turn off") != null && I("Presets").Enabled);
            m.Items.OfType<ToolStripMenuItem>()
                .First(i => i.Text == "Rename…").Select();
            await Task.Delay(60);
            Pic(m, "menu");
            var more = m.Items.OfType<ToolStripMenuItem>()
                .First(i => i.Text == "More");
            more.ShowDropDown();
            await Task.Delay(120);
            Pic(more.DropDown,
                "more");
            more.HideDropDown();
            m.Close();
            await Task.Delay(60);
            await Right(R("Hat"));
            T("a mod with no conflicts or presets greys those out",
                !I("No conflicts").Enabled && !I("Presets").Enabled);
            m.Close();
            await Right(0);
            T("the first can't move up",
                !I("Move up").Enabled && I("Move down").Enabled);
            m.Close();
            await Right(g.RowCount - 1);
            T("the last can't move down",
                I("Move up").Enabled && !I("Move down").Enabled);
            m.Close();
            T("a right click beside the mods opens nothing",
                !await Right(-1, g.Height - 20));
            await Right(R("Hat"));
            I("Turn off")
                .PerformClick();
            await Task.Delay(250);
            T("Turn off", !Find(b, "Hat").On);
            await Right(R("Hat"));
            T("then it says Turn on",
                I("Turn on") != null);
            I("Turn on")
                .PerformClick();
            await Task.Delay(250);
            T("Turn on", Find(b, "Hat").On);
            m.Close();
            Pick(f, x => x.Name == "Body");
            await Choose(f,
                "Keys");
            T("the keys open from the menu", Get<KeyPane>(f, "pane").Visible);
            B(f, "More")
                .PerformClick();
            await Task.Delay(120);
            T("the More button opens the same menu",
                m.Visible && Top() == "Body");
            m.Close();
            T("everything from the old menu is still there",
                new[] { "Rename", "Group", "Edit pictures", "Edit .ini", "Open folder", "Add an on/off", "Check for", "Make a copy", "Pack to", "Fix its mesh ID",
                "Remove", "Move up", "Move down" }.All(x => I(x) != null));
            Mods.Remove(b.S,
            Find(b, "Hat"));
        });
    }

    static void Run_ask() {
        var b = New("a");
        Mod(b, @"Hair\\Long",
        "[TextureOverride_x]\nhash = 00000001\n");
        Gui(async f => {
            T("Windows takes the dark title bar", Ui.DarkBar(f) == 0,
            Ui.DarkBar(f).ToString("x"));
            f.Go("My mods");
            await Task.Delay(200);
            string shot = null;
            Func<AskWindow,
            string> check = null;
            string wrong = null;
            int seen = 0;
            Bot.OnForm = w => {
                if (w is not AskWindow q) {
                    w.Close();
                    return;
                }
                seen++;
                wrong = check?.Invoke(q);
                Pic(q,
                shot);
                (q.CancelButton ?? null)?.PerformClick();
                B(q, "Cancel")
                .PerformClick();
            };
            check = q => {
                var bad = new List<string>();
                foreach (var l in q.Controls.OfType<Label>()) {
                    if (Math.Abs(l.Left + l.Right - q.Width) > 2
                || l.TextAlign != ContentAlignment.MiddleCenter)
                        bad.Add("off centre: "
                + l.Text);
                    if (TextRenderer.MeasureText(l.Text, l.Font, new Size(l.Width, 9999), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height > l.Height
                + 1)
                        bad.Add("cut: " + l.Text);
                }
                var bs = q.Controls.OfType<AntdUI.Button>()
                .OrderBy(x => x.Left)
                .ToList();
                if (Math.Abs(bs[0].Left + bs[^1].Right - q.Width) > 2)
                    bad.Add("buttons off centre");
                var all = q.Controls.Cast<Control>()
                .ToList();
                foreach (var x in all) {
                    if (!q.ClientRectangle.Contains(x.Bounds))
                        bad.Add("outside: " + x.Text);
                    foreach (var y in all)
                    if (x != y
                && x.Bounds.IntersectsWith(y.Bounds))
                        bad.Add("overlap: " + x.Text + "/" + y.Text);
                }
                return string.Join("; ",
                bad.Distinct());
            };
            foreach (var (n, go) in new (string, Func<Task>)[] { ("rename", () => Choose(f, "Rename")), ("group", () => Choose(f, "Group")),
            ("copy", () => Choose(f, "Make a copy")), ("key", () => Choose(f, "Add an on/off")),
            ("fix", () => { Pick(f, m => m.Name == "Hat"); return Choose(f, "Fix its mesh ID"); }),
            ("fixfound",
                () => { Call(f, "Found", new List<uint> { 0xcafe0001, 0xcafe0002 }); Get<Settings>(f, "s").Names["cafe0001"] = "Straw hat"; Pick(f,
                    m => m.Name == "Hat"); return Choose(f, "Fix its mesh ID"); }),
            ("new", async () => { f.Go("Tools"); await Task.Delay(100); await Press(f, "New empty mod"); }),
            ("long", async () => { f.Go("My mods"); await Task.Delay(100); Mods.Move(b.S, Find(b, "Hat"), "", new string('W', 90), true); f.Go("My mods"); Pick(f,
                m => m.Name.StartsWith("WWW")); await Choose(f, "Rename"); }) }) {
                shot = n;
                wrong = "didn't open";
                await go();
                await Task.Delay(120);
                T("the "
                + n + " window: centred, nothing cut or overlapping",
                wrong == "", wrong);
            }
            Bot.OnForm = null;
            answers.Enqueue(new[] { "New name" });
            await Choose(f, "Rename");
            T("it still renames", Find(b, "New name") != null, LastBox);
        });
    }
}
