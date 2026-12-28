using System.Reflection;
namespace WwmTool;

public static partial class Drive {
    static void Run_find() {
        var b = New("a");
        foreach (var m in new[] { "Body", "Hat", "HideUI" })
            Directory.Delete(b.M(m), true);
        Mod(b, "alpha",
        "[KeyOn]\nkey = no_modifiers VK_F6\ntype = cycle\n$x = 0,1\n");
        Mod(b, @"Dresses\Red dress", "[TextureOverride_x]\nhash = 00000001\nps-t0 = null\n");
        Mod(b,
        @"Dresses\Blue dress", "[TextureOverride_x]\nhash = 00000002\nps-t0 = null\n");
        Mod(b, @"Hair\모자 帽子",
        "[TextureOverride_x]\nhash = 00000001\nps-t0 = null\n");
        Mod(b, "Zebra", "[TextureOverride_x]\nhash = 00000004\nps-t0 = null\n");
        foreach (var (id, tri, n) in new[] { ("10000001", 50, 1), ("10000002", 900, 2),
            ("00000004", 300, 3) }) {
            var d = Path.Combine(b.S.Library, id);
            Directory.CreateDirectory(d);
            File.WriteAllText(d + "\\item.json",
                "{\"triangles\":" + tri + ",\"pictures\":1,\"added\":\"2026-12-2" + n + "T10:00:00\"}");
            Png(d + "\\thumb.png", 192, 192,
                Color.FromArgb(60 * n, 90, 120));
        }
        b.S.Names["10000001"] = "Sleeve";
        b.S.Save();
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            var g = Grid(f);
            var find = Get<TextBox>(f, "modFind");
            string V() =>
            string.Join(",", g.Rows.Cast<DataGridViewRow>().Select(r => ((Mod)r.Tag).Name));
            string Hint() =>
            Get<PartName>(f, "modPart").Hint;
            var col = new[] { 4, 1, 2, 0, 5 };
            void Head(int c) =>
            Call(g, "OnColumnHeaderMouseClick",
                new DataGridViewCellMouseEventArgs(c, -1, 5, 5, new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0)));
            void set(int i) =>
            Head(col[i]);
            string Title(int c) =>
            (string)g.Columns[c].HeaderCell.Value;
            f.Go("My mods");
            await Task.Delay(250);
            var order = V();
            Note("load order " + order);
            set(1);
            await Task.Delay(50);
            T("sort by name", V() == "alpha,Blue dress,Red dress,Zebra,모자 帽子", V());
            T("the arrow is on that column only",
                Title(1).EndsWith("▲") && Title(4) == "Load order"
                    && g.Columns.Cast<DataGridViewColumn>()
                    .Count(c => ((string)c.HeaderCell.Value).Contains("▲")) == 1);
            set(1);
            await Task.Delay(50);
            T("clicking it again turns it round",
                V() == "모자 帽子,Zebra,Red dress,Blue dress,alpha" && Title(1).EndsWith("▼"), V());
            set(1);
            await Task.Delay(50);
            T("and again turns it back",
                V().StartsWith("alpha") && Title(1).EndsWith("▲"), V());
            Head(3);
            await Task.Delay(50);
            T("sort by keys", V().StartsWith("alpha"),
                V());
            Head(4);
            Head(4);
            await Task.Delay(50);
            T("load order, last first", V() == string.Join(",", order.Split(',').Reverse()),
                V());
            set(1);
            await Task.Delay(50);
            T("the numbers stay the load order",
                g.Rows.Cast<DataGridViewRow>().All(r => (int)r.Cells[4].Value == Mods.List(s).FindIndex(m => m.Dir == ((Mod)r.Tag).Dir) + 1));
            Pic(f, "byname");
            Drag(g,
                0, RowY(g, 3, .9f));
            await Task.Delay(150);
            T("dragging is off while sorted by name, and says why",
                Names(s) == order && Hint().Contains("Click Load order"), Hint());
            Pick(f, m => m.Name == "Zebra");
            object[] up = {
            new Message(), Keys.Alt | Keys.Up };
            int z0 = Mods.List(s)
            .FindIndex(m => m.Name == "Zebra");
            typeof(OrderGrid).GetMethod("ProcessCmdKey", All | BindingFlags.DeclaredOnly)
            .Invoke(g, up);
            await Task.Delay(200);
            T("Alt+Up still moves it in the load order",
            Mods.List(s).FindIndex(m => m.Name == "Zebra") == z0 - 1 && Cur(f).Name == "Zebra", Names(s));
            set(2);
            await Task.Delay(50);
            T("sort by group, no group last", V().StartsWith("Blue dress,Red dress,모자 帽子"), V());
            Pick(f,
                m => m.Name == "Red dress");
            await Press(f, "Turn on / off");
            T("the right mod is switched while sorted",
                !Find(b, "Red dress").On && Mods.List(s).Count(m => !m.On) == 1 && Cur(f).Name == "Red dress");
            set(3);
            await Task.Delay(50);
            T("on first",
                V().EndsWith("Red dress"), V());
            await Press(f, "Turn on / off");
            set(4);
            await Task.Delay(50);
            T("conflicts first",
                V().Split(',').Take(2).Order(StringComparer.Ordinal).SequenceEqual(new[] { "Red dress", "모자 帽子" }), V());
            string mine = null;
            Bot.OnForm = w => { if (w is ConflictWindow) B(w, mine).PerformClick(); else w.Close(); };
            var low = Mods.List(s)
                .First(m => m.Name is "Red dress" or "모자 帽子").Name;
            mine = "Let "
                + low
                + " win";
            var row = g.Rows.Cast<DataGridViewRow>()
                .First(q => ((Mod)q.Tag).Name == low);
            Call(g, "OnCellClick",
                new DataGridViewCellEventArgs(5, row.Index));
            await Task.Delay(400);
            T("Let … win works while sorted",
                Mods.List(s).Last(m => m.Name is "Red dress" or "모자 帽子").Name == low, Names(s));
            Bot.OnForm = null;
            set(0);
            find.Text = "dress";
            await Task.Delay(50);
            T("search finds names and groups",
                V().Split(',').Order().SequenceEqual(new[] { "Blue dress", "Red dress" }) && Hint() == "2 of 5", V() + " | " + Hint());
            Pic(f,
                "search");
            find.Text = "f6";
            await Task.Delay(50);
            T("and keys", V() == "alpha", V());
            find.Text = "帽";
            await Task.Delay(50);
            T("and Chinese",
                V() == "모자 帽子", V());
            find.Text = "red dres";
            await Task.Delay(50);
            T("two words", V() == "Red dress", V());
            await Choose(f,
                "Check for mistakes");
            T("actions use the found mod", true, Bot.Log.LastOrDefault());
            answers.Enqueue(new[] { "Scarlet" });
            await Choose(f,
                "Rename");
            T("renaming out of the search shows it anyway", Cur(f)?.Name == "Scarlet" && find.Text == "", V() + " / " + find.Text);
            find.Text = "nothing like this";
            await Task.Delay(50);
            T("no match says so", g.RowCount == 0 && Hint().StartsWith("No mod matches"),
                Hint());
            Bot.Boxes.Clear();
            await Press(f, "Turn on / off");
            T("and buttons ask to pick a mod", LastBox.Contains("Pick a mod"),
                LastBox);
            Bot.Files.Enqueue(new[] { Zip(b, "New.zip", ("New/m.ini", "[TextureOverride_x]\nhash = 00000009\n")) });
            await Press(f, "+  Add a mod",
                300);
            T("a new mod shows even while searching", Cur(f)?.Name == "New" && find.Text == "", V());
            f.Go("Library");
            await Wait(() => Get<Tiles>(f, "wall").Items.Count == 3);
            var wall = Get<Tiles>(f, "wall");
            var ls = Get<AntdUI.Select>(f,
                "libSort");
            void Tap(int i) =>
                ls.SelectedIndex = i;
            string L() =>
                string.Join(",", wall.Items.Select(a => a.Id));
            T("library: newest first", L() == "00000004,10000002,10000001",
                    L());
            Tap(1);
            await Task.Delay(50);
            T("library: by name, named ones first", L() == "10000001,00000004,10000002",
                    L());
            Tap(2);
            await Task.Delay(50);
            T("library: biggest first", L() == "10000002,00000004,10000001",
                    L());
            Tap(3);
            await Task.Delay(50);
            T("library: changed by a mod first", L().StartsWith("00000004"), L());
            Pic(f, "library");
            Get<TextBox>(f,
                    "libFind").Text = "sle";
            await Task.Delay(50);
            T("library: search and sort together", L() == "10000001",
                    L());
            f.Size = f.MinimumSize;
            f.Go("My mods");
            await Task.Delay(200);
            T("room left for the list in the smallest window", g.Height > 220,
                    g.Height + "");
            Pic(f, "small");
        });
    }
}
