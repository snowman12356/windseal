using System.Runtime.InteropServices;
namespace WwmTool;

public static partial class Drive {
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint GetProp(nint h, string n);
    [DllImport("user32")] static extern nint GetWindow(nint h, uint c); [DllImport("user32")]
    static extern bool GetWindowRect(nint h,
        out R r); struct R {
        public int A,
        B, C, D;
    }

    static void Run_drop() {
        var b = New("a");
        Gui(async f => {
            var sign = Get<DropSign>(f, "sign");
            DragEventArgs A(params string[] p) =>
        new(new DataObject(DataFormats.FileDrop, p), 0, 0, 0, DragDropEffects.Copy, DragDropEffects.None);
            void On(string ev, EventArgs e) =>
        typeof(Control).GetMethod("On" + ev, All).Invoke(f, new object[] { e });
            string P(string n) => Path.Combine(b.Dir, n);
            int i = 0;
            foreach (var page in new[] { "Play", "My mods", "Library", "Make a mod",
            "Tools" }) {
                f.Go(page);
                await Task.Delay(150);
                if (page == "Make a mod")
                foreach (int n in new[] { 2, 3, 1 })
                    Call(f, "Step", n);
                var block = Tree(f)
            .Where(c => c.IsHandleCreated && GetProp(c.Handle, "OleDropTargetInterface") != 0).Select(c => c.GetType().Name + " " + c.Name)
            .ToList();
                T(page + ": nothing in the window catches the drop first", GetProp(f.Handle, "OleDropTargetInterface") != 0 && block.Count == 0,
            string.Join(", ", block));
                var z = Zip(b, "모자 " + ++i + ".zip",
            ("m.ini", "[TextureOverride_A]\nhash = 0000100" + i + "\n"));
                var e = A(z);
                On("DragEnter", e);
                await Task.Delay(60);
                T(page + ": the sign shows",
            sign.Visible && e.Effect == DragDropEffects.Copy && sign.Words == "Drop your mod here"
                && sign.Bounds == Get<Panel>(f, "body").Bounds);
                T(page + ": and it is on top of the page",
            GetWindow(f.Handle, 5) == sign.Handle && GetWindowRect(sign.Handle, out var q) && q.C - q.A > 500);
                if (i == 2)
                    Pic(sign, "sign");
                On("DragDrop",
            e);
                await Task.Delay(350);
                T(page + ": dropping adds the mod and shows it", !sign.Visible && Find(b, "모자 " + i) != null && Cur(f)?.Name == "모자 " + i,
            LastBox);
            }
            f.Go("My mods");
            await Task.Delay(100);
            var area = Tree(f).OfType<DropArea>()
                .Single();
            T("the drop area is always there on My mods",
                area.Visible && area.Width > 500 && area.Height > 60 && !area.Bounds.IntersectsWith(Grid(f).Bounds), area.Bounds + " list " + Grid(f).Bounds);
            Pic(f,
                "area");
            Bot.Files.Enqueue(new[] { Zip(b, "Clicked.zip", ("Clicked/m.ini", "[TextureOverride_A]\nhash = 00003001\n")) });
            Call(area, "OnClick",
                EventArgs.Empty);
            await Task.Delay(400);
            T("clicking it adds the file I pick", Find(b, "Clicked") != null && Cur(f)?.Name == "Clicked",
                LastBox);
            var keep = f.Size;
            f.Size = f.MinimumSize;
            await Task.Delay(150);
            T("the list still has room in the smallest window", Grid(f).Height > 250,
                Grid(f).Height + "");
            Pic(f, "areasmall");
            f.Size = keep;
            f.Go("Play");
            await Task.Delay(100);
            var ab = Get<Label>(f, "about");
            T("the corner shows just the version number",
                ab.Visible && System.Text.RegularExpressions.Regex.IsMatch(ab.Text, @"^\d+\.\d+(\.\d+)?$"), ab.Text);
            Pic(f,
                "play");
            f.Size = f.MinimumSize;
            await Task.Delay(150);
            T("it fits in the smallest window",
                ab.Left > Get<Label>(f, "foot").Left && ab.Right <= ab.Parent.Width
                    && ab.Width >= TextRenderer.MeasureText(ab.Text, ab.Font).Width - 8);
            f.Go("Tools");
            foreach (var pg in new[] { "My mods", "Library", "Make a mod",
                "Tools" }) {
                f.Go(pg);
                await Task.Delay(80);
                T("and on " + pg, ab.Visible);
            }
            f.Go("Play");
            var x = A(P("a.txt"));
            On("DragEnter",
            x);
            T("a file that isn't a mod is refused while dragging", x.Effect == DragDropEffects.None && sign.Words == "That isn't a mod");
            Pic(sign,
            "bad");
            On("DragLeave", EventArgs.Empty);
            T("the sign goes away when I drag out", !sign.Visible);
            x = A(P("p.png"));
            f.Go("Library");
            On("DragEnter",
            x);
            T("a picture over the Library keeps the page visible", !sign.Visible && x.Effect == DragDropEffects.Copy);
            x = new(new DataObject("some text"), 0,
            0, 0, DragDropEffects.Copy, DragDropEffects.None);
            On("DragEnter", x);
            T("dragged text is ignored", x.Effect == DragDropEffects.None && !sign.Visible);
            var d1 = P("Folder mod");
            Directory.CreateDirectory(d1);
            File.WriteAllText(d1 + "\\a.ini", "[TextureOverride_A]\nhash = 00002001\n");
            var z2 = Zip(b,
                "Second.zip", ("Second/m.ini", "[TextureOverride_A]\nhash = 00002002\n"));
            x = A(d1, z2, P("a.txt"));
            On("DragEnter", x);
            T("several at once",
                sign.Words == "Drop your 2 mods here", sign.Words);
            On("DragDrop", x);
            await Task.Delay(600);
            T("both are added",
                Find(b, "Folder mod") != null && Find(b, "Second") != null, LastBox);
        });
    }
}
