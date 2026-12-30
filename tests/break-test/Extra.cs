namespace WwmTool;

public static partial class Drive {
    static void Run_extra() {
        var b = New("a");
        var s = b.S;
        string e;
        // removing to another drive (a \\?\ path counts as another drive, so this takes the copying route)
        var far = @"\\?\" + Path.Combine(b.Dir, "far away");
        s.RemovedDir = far;
        File.SetAttributes(b.M(@"Hat\hat.dds"), FileAttributes.ReadOnly);
        e = Err(() => Mods.Remove(s, Find(b, "Hat")));
        T("removing to another drive", e == null && !Directory.Exists(b.M("Hat")) && File.Exists(far + @"\Hat\hat.dds"), e);
        // a mod in use can't be half removed
        s.RemovedDir = "";
        using (new FileStream(b.M(@"Body\body.dds"), FileMode.Open, FileAccess.Read, FileShare.None))
            e = Err(() => Mods.Remove(s, Find(b, "Body")));
        T("a mod in use is refused and stays whole", e != null && Directory.GetFiles(b.M("Body")).Length == 2 && Mods.Gone(s).Count == 0, e);
        s.RemovedDir = far;
        using (new FileStream(b.M(@"Body\body.dds"), FileMode.Open, FileAccess.Read, FileShare.None))
            e = Err(() => Mods.Remove(s, Find(b, "Body")));
        T("the same on another drive, with no half copy",
            e != null && Directory.GetFiles(b.M("Body")).Length == 2 && !Directory.Exists(far + @"\Body"), e);
        s.RemovedDir = "";
        Mods.Delete(far);
        // pictures opened before the mods folder moved go back into the folder the game uses now
        var set = ModMaker.OpenMod(s, Find(b, "Body"));
        Png(set + "\\body.png", 8, 8, Color.Red);
        var old = File.ReadAllBytes(b.M(@"Body\body.dds"));
        Folders.UseMods(s, b.Mods + " new");
        ModMaker.SaveBack(s, new[] { set + "\\body.png" });
        T("pictures go into the mods folder in use, not the old one",
            File.ReadAllBytes(b.M(@"Body\body.dds")).SequenceEqual(old) && !File.ReadAllBytes(Path.Combine(s.ModsDir, @"Mods\Body\body.dds")).SequenceEqual(old));
        // the settings from the real mod: every preset reads, and the choice is found under the loader's own name for it
        if (Mine("TEST_MODS") is { } real) {
            Directory.CreateDirectory(Path.Combine(s.ModsDir, @"Mods\Nude_PC"));
            File.Copy(real + @"\Mods\Nude_PC\Default_Nude.ini", Path.Combine(s.ModsDir, @"Mods\Nude_PC\Default_Nude.ini"));
            File.Copy(real + @"\d3dx_user.ini", Path.Combine(s.ModsDir, "d3dx_user.ini"));
            var names = File.ReadAllLines(real + @"\d3dx_user.ini").Where(l => l.StartsWith('$')).Select(l => l.Split('=')[0].Trim()).ToList();
            var ch = Presets.Read(s, Find2(s, "Nude_PC"));
            T("the real mod's presets use the names the loader wrote",
            ch.Count == 4 && ch.All(c => names.Contains(c.UserName, StringComparer.OrdinalIgnoreCase)),
            string.Join(" ", ch.Select(c => c.UserName + "=" + Presets.Current(s, c))));
            var was = File.ReadAllText(Path.Combine(s.ModsDir, "d3dx_user.ini"));
            Mods.Set(s, Find2(s, "Nude_PC"), false);
            Mods.Set(s, Find2(s, "Nude_PC"), true);
            T("turning it off and on leaves the saved presets alone", File.ReadAllText(Path.Combine(s.ModsDir, "d3dx_user.ini")) == was);
        }
        // install that fails halfway: a file sits where the second mod's folder has to go
        var z = Zip(b, "pair.zip", ("First/a.ini", "[TextureOverride_1]\nhash = 00000021\n"),
            ("Second/a.ini", "[TextureOverride_2]\nhash = 00000022\n"));
        File.WriteAllText(Path.Combine(s.ModsDir, @"Mods\Second"), "in the way");
        e = Err(() => Mods.Install(s, z));
        T("an install that fails halfway takes back what it added",
            e != null && Find2(s, "First") == null && File.Exists(Path.Combine(s.ModsDir, @"Mods\Second")), e);
        foreach (var l in new[] { "7z", "zip" }) {
            Seven("a -m0=LZMA lz." + l + " pair.zip", b.Dir);
        }
        File.Delete(Path.Combine(s.ModsDir, @"Mods\Second"));
        Directory.CreateDirectory(Path.Combine(b.Dir, "Lz"));
        File.WriteAllText(Path.Combine(b.Dir, @"Lz\l.ini"), "[TextureOverride_L]\nhash = 00000023\n");
        Seven("a -tzip -mm=LZMA lzma.zip Lz", b.Dir);
        e = Err(() => Mods.Install(s, Path.Combine(b.Dir, "lzma.zip")));
        T("a .zip with 7-Zip's own compression installs",
            e == null && Find2(s, "Lz") != null, e);
    }

    static Mod Find2(Settings s, string n) => Mods.List(s).FirstOrDefault(m => m.Name == n);
    // cramped and stretched windows
    static void Run_sizes() {
        var b = New("a");
        Set(b, "0a1b2c98 Cape with a really long name that goes on");
        for (int i = 0; i < 9; i++)
            Mod(b, "Mod number " + i, "[TextureOverride_1]\nhash = 7777000" + i + "\n");
        foreach (var f0 in Directory.GetFiles(Path.Combine(Root, "..", "pub", "Backgrounds"))) {
            Directory.CreateDirectory(b.Home + "\\Backgrounds");
            File.Copy(f0, Path.Combine(b.Home, "Backgrounds", Path.GetFileName(f0)), true);
        }
        Gui(async f => {
            var big = f.Size;
            foreach (var (n, w, h) in new[] { ("small", 100, 100), ("normal", big.Width, big.Height) }) {
                f.Size = new(w, h);
                await Task.Delay(250);
                var sp = Tree(f).OfType<SmallPrint>().Single();
                var tools = Tree(f).OfType<NavItem>().Last();
                using (var gr = sp.CreateGraphics())
                    T(n + " window: the small print fits whole, under the menu",
                sp.Height >= sp.Needed(gr)
                    && f.RectangleToClient(tools.RectangleToScreen(tools.ClientRectangle)).Bottom < f.RectangleToClient(sp.RectangleToScreen(sp.ClientRectangle)).Top,
                sp.Height + " tall");
                foreach (var p in new[] { "Play", "My mods", "Make a mod", "Tools" }) {
                    f.Go(p);
                    await Task.Delay(250);
                    Pic(f, n + "-" + p);
                    if (p == "Make a mod") {
                        Call(f, "Step", 2);
                        await Task.Delay(400);
                        Pic(f, n + "-step2");
                        Call(f, "Step", 1);
                    }
                    var body = Get<Panel>(f, "body");
                    foreach (var x in Buttons(body)) {
                        var r = f.RectangleToClient(x.RectangleToScreen(x.ClientRectangle));
                        bool scroll = Parents(x).OfType<ScrollableControl>().Any(q => q.AutoScroll);
                        if (!scroll && !f.ClientRectangle.Contains(r))
                            T(n + " window, " + p + ": \"" + x.Text + "\" fits", false, r + " in " + f.ClientSize);
                    }
                }
            }
            T("looked at " + big + " and " + f.MinimumSize, true);
        });
    }
    static IEnumerable<Control> Parents(Control c) {
        for (var p = c.Parent; p != null; p = p.Parent)
            yield return p;
    }

    // what our own controls look like under the mouse and with the keyboard, and what Enter and Space do. The pictures are for comparing two versions
    static void Run_hover() {
        int clicks = 0;
        using var f = new Form { StartPosition = FormStartPosition.Manual, Location = new(0, 0), Size = new(700, 700), BackColor = Ui.Bg };
        var tile = new PictureTile("Play");
        tile.Picked += () => clicks++;
        var l = new (string name, Control c, bool clickable)[] {
            ("menu", new NavItem("My mods", "\uE8F1", () => clicks++), true), ("drop", new DropArea(() => clicks++), true), ("play", new PlayButton("Play with mods", () => clicks++), true),
            ("quiet", new PlayButton("Play without", () => clicks++) { Quiet = true }, true), ("card", new ToolCard("Check", "check", "Looks at every mod", () => clicks++), true),
            ("plain card", new ToolCard("Check", "check", "Looks at every mod"), false), ("tile", tile, true)
        };
        var other = new TextBox { Location = new(400, 10) };
        f.Controls.Add(other);
        int y = 10;
        foreach (var (_, c, _) in l) {
            c.Dock = DockStyle.None;
            c.Bounds = new(10, y, 300, 80);
            f.Controls.Add(c);
            y += 90;
        }
        f.Show();
        foreach (var (name, c, clickable) in l) {
            byte[] Look(string n) {
                Application.DoEvents();
                using var b = new Bitmap(c.Width, c.Height);
                c.DrawToBitmap(b, new(0, 0, c.Width, c.Height));
                Directory.CreateDirectory(Path.Combine(Root, "pics"));
                var to = Path.Combine(Root, "pics", "hover-" + name + "-" + n + ".png");
                b.Save(to);
                return File.ReadAllBytes(to);
            }
            int drawn = 0;
            c.Invalidated += (_, _) => drawn++;
            bool Redrawn(Action a) {
                drawn = 0;
                a();
                return drawn > 0;
            }
            other.Focus();
            var plain = Look("plain");
            T(name + ": the mouse on it is seen", Redrawn(() => Call(c, "OnMouseEnter", EventArgs.Empty)) && Look("mouse").SequenceEqual(plain) != clickable);
            T(name + ": and gone again", Redrawn(() => Call(c, "OnMouseLeave", EventArgs.Empty)) && Look("left").SequenceEqual(plain));
            T(name + ": redrawn with the keyboard on it", Redrawn(() => Call(c, "OnGotFocus", EventArgs.Empty)) && Redrawn(() => Call(c, "OnLostFocus", EventArgs.Empty)));
            c.Focus();
            Look("keyboard");
            if (c is PlayButton) {
                Call(c, "OnMouseEnter", EventArgs.Empty);
                Call(c, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0));
                Look("pressed");
                Call(c, "OnMouseLeave", EventArgs.Empty);
                other.Focus();
                T(name + ": pressed and dragged off is let go", Look("dragged off").SequenceEqual(plain));
            }
            clicks = 0;
            foreach (var k in new[] { Keys.Enter, Keys.Space, Keys.A, Keys.Delete })
                Call(c, "OnKeyDown", new KeyEventArgs(k));
            T(name + ": Enter and Space press it, other keys don't", clicks == (clickable ? 2 : 0), clicks + "");
        }
    }
}
