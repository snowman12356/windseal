using System.Reflection;
namespace WwmTool;

public static partial class Drive {
    static string Tex(string sec, string more = "", string slot = "ps-t0", string file = "c.dds") =>
        "[TextureOverride_" + sec + "]\r\nhash = b08e2121\r\n" + more + slot + " = Resource_" + sec + "\r\n\r\n[Resource_" + sec + "]\r\nfilename = " + file
            + "\r\n";
    static void Drag(DataGridView g, int from, int toY, int col = 1,
        Keys cancel = Keys.None) {
        var r = g.GetCellDisplayRectangle(col, from, false);
        void M(string n, MouseButtons b, int x, int y) =>
        typeof(OrderGrid).GetMethod(n, All | BindingFlags.DeclaredOnly).Invoke(g, new object[] { new MouseEventArgs(b, 1, x, y, 0) });
        int x0 = r.X + 20,
        y0 = r.Y
            + r.Height / 2;
        M("OnMouseDown", MouseButtons.Left, x0, y0);
        for (int i = 1; i <= 8; i++)
            M("OnMouseMove", MouseButtons.Left, x0,
            y0 + (toY - y0) * i / 8);
        if (cancel != Keys.None) {
            object[] a = { new Message(),
                cancel };
            typeof(OrderGrid).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                .Invoke(g, a);
        }
        M("OnMouseUp",
            MouseButtons.Left, x0, toY);
    }
    static void Hold(DataGridView g, int from, int toX, int toY) {
        var r = g.GetCellDisplayRectangle(1, from, false);
        void M(string n, int x, int y) =>
        typeof(OrderGrid).GetMethod(n, All | BindingFlags.DeclaredOnly)
            .Invoke(g, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
        M("OnMouseDown", r.X + 20, r.Y + r.Height / 2);
        M("OnMouseMove",
            r.X + 25, r.Y + r.Height + 5);
        M("OnMouseMove", toX, toY);
    }
    static int RowY(DataGridView g, int i, float part) {
        var r = g.GetRowDisplayRectangle(i, false);
        return (int)(r.Y + r.Height * part);
    }
    static string Names(Settings s) => string.Join(",", Mods.List(s).Select(m => m.Name));

    static void Run_order() {
        var b = New("a");
        foreach (var m in new[] { "Body", "Hat", "HideUI" })
            Directory.Delete(b.M(m),
        true);
        foreach (var n in new[] { "One", "Two", "Three", "Four" })
            Mod(b, n,
        "[TextureOverride_x]\nhash = 0000" + n.Length + "00" + (int)n[1] % 10 + "\n");
        Mod(b, @"G\Five",
        "[TextureOverride_x]\nhash = 0000ff01\n");
        Gui(async f => {
            var s = Get<Settings>(f,
            "s");
            var g = Grid(f);
            f.Go("My mods");
            await Task.Delay(200);
            T("starts in the loader's own order", Names(s) == "Four,Five,One,Three,Two",
            Names(s));
            T("numbers down the side",
            g.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Cells[4].Value).SequenceEqual(new[] { 1, 2, 3, 4, 5 }) && g.Columns[4].DisplayIndex == 0);
            Drag(g, 0, RowY(g, 2, .8f));
            await Task.Delay(200);
            T("dragging down past two", Names(s) == "Five,One,Four,Three,Two" && Cur(f).Name == "Four",
                Names(s));
            Drag(g, 4, RowY(g, 0, .2f));
            await Task.Delay(200);
            T("dragging to the top", Names(s) == "Two,Five,One,Four,Three", Names(s));
            Drag(g, 0,
                RowY(g, 4, .9f));
            await Task.Delay(200);
            T("dragging to the bottom", Names(s) == "Five,One,Four,Three,Two", Names(s));
            Drag(g, 1,
                RowY(g, 1, .9f));
            await Task.Delay(100);
            T("dropping it where it was changes nothing", Names(s) == "Five,One,Four,Three,Two");
            Drag(g, 1,
                RowY(g, 4, .9f), 1, Keys.Escape);
            await Task.Delay(100);
            T("Esc cancels a drag", Names(s) == "Five,One,Four,Three,Two");
            Drag(g, 1, RowY(g, 3, .9f),
                0);
            await Task.Delay(200);
            T("the on/off switch doesn't drag", Names(s) == "Five,One,Four,Three,Two", Names(s));
            T("the numbers follow",
                g.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Cells[4].Value)
                    .SequenceEqual(new[] { 1, 2, 3, 4, 5 }));
            var steady = Names(s);
            foreach (var (x, y) in new[] { (300, RowY(g, 3, .8f)), (-200, -300),
                (9000, 9000) }) {
                Hold(g, 0, x, y);
                g.Refresh();
                if (x == 300)
                    Pic(f, "holding");
                object[] a = { new Message(),
                Keys.Escape };
                typeof(OrderGrid).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
                .Invoke(g, a);
            }
            T("the bar can be held anywhere, even outside the list",
            unhandled.Count == 0 && Names(s) == steady);
            T("no .ini was touched, since nothing overlaps",
            !Mods.List(s).SelectMany(m => m.Inis).Any(x => File.ReadAllText(x).Contains("match_priority")));
            Pick(f, m => m.Name == "Four");
            object[] up = { new Message(),
            Keys.Alt | Keys.Up };
            typeof(OrderGrid).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
            .Invoke(g, up);
            await Task.Delay(200);
            T("Alt+Up", Names(s) == "Five,Four,One,Three,Two", Names(s));
            await Choose(f,
            "Move down");
            T("Move down in the menu", Names(s) == "Five,One,Four,Three,Two", Names(s));
            T("the order is saved",
            Mods.List(Settings.Load()).Select(m => m.Name).SequenceEqual(Mods.List(s).Select(m => m.Name)) && Settings.Load().Order.Count == 5);
            Pick(f, m => m.Name == "Four");
            await Press(f, "Turn on / off");
            T("turning a mod off keeps its place",
                Names(s) == "Five,One,Four,Three,Two");
            answers.Enqueue(new[] { "Renamed" });
            await Choose(f, "Rename");
            T("so does renaming",
                Names(s) == "Five,One,Renamed,Three,Two", Names(s));
            answers.Enqueue(new[] { "Group 2" });
            await Choose(f, "Group");
            T("and grouping",
                Names(s) == "Five,One,Renamed,Three,Two",
                Names(s));
            Bot.Files.Enqueue(new[] { Zip(b, "Aaa.zip", ("Aaa/m.ini", "[TextureOverride_x]\nhash = 0000ff02\n")) });
            await Press(f, "+  Add a mod",
                300);
            T("a new mod goes last", Names(s).EndsWith(",Aaa"), Names(s));
            await Choose(f, "Remove");
            T("removing one leaves the rest",
                Names(s) == "Five,One,Renamed,Three,Two", Names(s));
            // conflicts
            T("no marks when nothing clashes", g.Rows.Cast<DataGridViewRow>().All(r => (string)r.Cells[5].Value == ""));
            Mod(b, "Red", Tex("R"));
            Dds4(b.M("Red\\c.dds"),
                8, 8);
            Mod(b, "Blue", "\r\n\r\n" + Tex("B", file: "tex\\blue.dds"),
                "settings.ini");
            Directory.CreateDirectory(b.M("Blue\\tex"));
            Dds4(b.M("Blue\\tex\\blue.dds"), 8, 8);
            Mod(b, "Bumps",
                Tex("U", slot: "ps-t3"));
            f.Go("My mods");
            await Task.Delay(150);
            string Marked() =>
                string.Join(",",
                    g.Rows.Cast<DataGridViewRow>().Where(r => (string)r.Cells[5].Value == "!").Select(r => ((Mod)r.Tag).Name)
                        .Order());
            T("both clashing mods are marked, and one that only changes the bumps isn't",
                    Marked() == "Blue,Red", Marked());
            T("the mark says who with",
                    g.Rows.Cast<DataGridViewRow>().First(r => ((Mod)r.Tag).Name == "Red").Cells[5].ToolTipText.Contains("Blue"));
            string seen = "",
                press = null;
            Bot.OnForm = w => {
                if (w is ConflictWindow) {
                    seen = string.Join("\n", Tree(w).OfType<Label>().Select(l => l.Text));
                    Pic(w,
                    seen.Contains("wins")
                    ? "conflict" : seen.Contains("Two models") ? "conflict2"
                    : "conflict3");
                    if (press != null) {
                        B(w, press)
                    .PerformClick();
                        return;
                    }
                }
                w.Close();
            };
            void Click(string n) {
                var r = g.Rows.Cast<DataGridViewRow>()
                    .First(q => ((Mod)q.Tag).Name == n);
                Call(g, "OnCellClick", new DataGridViewCellEventArgs(5, r.Index));
            }
            Pic(f,
                    "marks");
            Click("Red");
            await Task.Delay(300);
            T("clicking the mark names both files, lines and pictures",
                    seen.Contains("Red.ini, line 2") && seen.Contains("settings.ini, line 4") && seen.Contains("c.dds") && seen.Contains("blue.dds")
                        && seen.Contains("b08e2121"),
                    seen);
            T("and who wins", seen.Contains("Red wins"),
                    Names(s));
            press = "Let Blue win";
            Click("Red");
            await Task.Delay(400);
            T("Let Blue win moves it below",
                    Names(s).IndexOf("Blue") > Names(s).IndexOf("Red"), Names(s));
            press = null;
            Click("Red");
            await Task.Delay(300);
            T("and it says so",
                    seen.Contains("Blue wins"), seen);
            press = "Turn off Blue";
            Click("Red");
            await Task.Delay(400);
            T("Turn off Blue clears the marks",
                    Marked() == "" && !Find(b, "Blue").On, Marked());
            press = null;
            Mod(b, "KeyA", "[KeyOne]\nkey = no_modifiers VK_F7\ntype = cycle\n$x = 0,1\n");
            Mod(b, "KeyB", "[KeyTwo]\nkey = VK_F7\ntype = cycle\n$y = 0,1\n");
            Mod(b,
                "ModelA", "[TextureOverride_m]\nhash = 0badcafe\nhandling = skip\nib = Resource_i\ndraw = from_caller\n[Resource_i]\nfilename = a.ib\n");
            Mod(b,
                "ModelB", "[TextureOverride_m]\nhash = 0badcafe\nhandling = skip\ndraw = from_caller\n");
            Mod(b, "PartA",
                "[TextureOverride_m]\nhash = 0badcaff\nmatch_first_index = 0\nps-t0 = null\n");
            Mod(b, "PartB",
                "[TextureOverride_m]\nhash = 0badcaff\nmatch_first_index = 600\nps-t0 = null\n");
            f.Go("My mods");
            await Task.Delay(150);
            T("same key and same model are marked, different parts aren't",
                Marked() == "KeyA,KeyB,ModelA,ModelB", Marked());
            Click("KeyA");
            await Task.Delay(300);
            T("a key clash names the key",
                seen.Contains("Same key: F7") && seen.Contains("KeyB.ini, line 2"),
                seen);
            Click("ModelA");
            await Task.Delay(300);
            T("two models on one mesh says to keep one", seen.Contains("Keep one on"), seen);
            Pick(f,
                m => m.Name == "Two");
            Bot.OnForm = null;
            await Choose(f, "Show conflicts");
            T("a mod with none says so", true, LastBox);
        });
    }

    // the real loader has to agree with the list
    static void Run_loadorder() {
        var wini = Path.Combine(TestFiles, "wwm_dx12.ini");
        File.WriteAllText(wini,
        System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(wini), @"(?m)^mods_dir = [^\r\n]*",
            _ => "mods_dir = " + Path.GetFullPath(TestFiles)
                + "\\mods"));
        var b = LiveBox();
        StartHeard();
        try {
            Gui(async f => {
                var s = Get<Settings>(f, "s");
                b.S = s;
                var hunter = Get<Hunter>(f,
                "hunter");
                var g = Grid(f);
                await Wait(() => hunter.Connected, 9000);
                await Task.Delay(1500);
                void Put(string p, int w,
                string ini) {
                    var d = Mod(b, p, ini, "m.ini");
                    Dds4(d + "\\c.dds", w, 8);
                }
                Put("A", 4096, Tex("Z"));
                Put("B", 2048, Tex("A", "match_priority = 3\r\n"));
                Put(@"套装\C", 6144,
                    "namespace = aaa\r\n" + Tex("M"));
                var orig = Mods.List(s)
                    .ToDictionary(m => m.Name, m => File.ReadAllText(m.Inis[0]));
                var wide = new Dictionary<string,
                    int> {
                    ["A"] = 4096, ["B"] = 2048,
                    ["C"] = 6144
                };
                f.Go("My mods");
                await Task.Delay(100);
                await (Task)Call(f, "Changed", (string)null);
                await Task.Delay(500);
                bool Right() =>
                Math.Abs(Drawn() - wide[Mods.List(s).Last(m => m.On).Name]) < 60;
                T("the last in the list is the one drawn", Right(),
                    Names(s) + " drawn " + Drawn());
                foreach (var (from, to) in new[] { (2, 0), (0, 2), (1, 2), (2, 0),
                (1, 2) }) {
                    Drag(g, from,
                    RowY(g, to, to > from ? .9f : .1f));
                    await Task.Delay(1500);
                    T("after dragging " + (from + 1) + " to " + (to + 1)
                        + " the game draws the last one",
                    Right(), Names(s) + " drawn " + Drawn() + " " + LastBox);
                }
                var last = Mods.List(s)
                    .Last().Name;
                Pick(f, m => m.Name == last);
                await Press(f, "Turn on / off", 1500);
                T("turning the winner off, the next one is drawn", Right(),
                    Names(s) + " drawn " + Drawn());
                await Press(f, "Turn on / off", 1500);
                T("and back", Right(),
                    Names(s) + " drawn " + Drawn());
                var zip = Path.Combine(b.Dir, "p.zip");
                Mods.Pack(Find(b, "B"),
                    zip);
                using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
                using (var r = new StreamReader(z.Entries.First(e => e.Name == "m.ini")
                        .Open()))
                    T("a packed mod doesn't carry the order along",
                    r.ReadToEnd() == orig["B"]);
                foreach (var n in new[] { "A", "C" })
                    Mods.Set(s, Find(b, n),
                    false);
                Order.Apply(s);
                T("with no overlap left, every .ini is back as its maker wrote it",
                    Mods.List(s).All(m => File.ReadAllText(m.Inis[0]) == orig[m.Name]),
                    string.Join(" | ", Mods.List(s).Where(m => File.ReadAllText(m.Inis[0]) != orig[m.Name]).Select(m => m.Name + ": " + File.ReadAllText(m.Inis[0]))));
            });
        } finally { StopGame(); }
    }

    // the person's own mods, only read
    static void Run_mine() {
        if (Mine("TEST_MODS") is not { } mine)
            return;
        var b = New("a");
        foreach (var m in new[] { "Body", "Hat",
        "HideUI" })
            Directory.Delete(b.M(m),
        true);
        foreach (var n in new[] { "Default_Nude",
            "HideUI" }) {
            Directory.CreateDirectory(b.M(n));
            File.Copy(Directory.GetFiles(mine + @"\Mods", n + ".ini", SearchOption.AllDirectories)[0],
                b.M(n + "\\" + n + ".ini"));
        }
        var was = Mods.List(b.S)
        .Select(m => File.ReadAllText(m.Inis[0]))
        .ToList();
        T("your two mods have no conflicts", Conflicts.Find(b.S, Mods.List(b.S)).Count == 0,
        string.Join("; ", Conflicts.Find(b.S, Mods.List(b.S)).SelectMany(x => x.Value).Select(c => c.Kind + " " + c.What)));
        Order.Move(b.S, Find(b, "HideUI"),
        0);
        T("reordering them leaves both files alone",
        Mods.List(b.S).AsEnumerable().Reverse().Select(m => File.ReadAllText(m.Inis[0])).SequenceEqual(was) && Names(b.S) == "HideUI,Default_Nude", Names(b.S));
    }
}
