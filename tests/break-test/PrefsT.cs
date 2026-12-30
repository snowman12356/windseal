namespace WwmTool;

// Preferences: what's picked is used, kept and never breaks anything
public static partial class Drive {
    // their own screenshots: copied on Save, never touched, and easy to undo
    static async Task OwnOnes(Box b, MainForm f, Func<Action<PreferencesWindow>, string, Task> open, Func<int> behind) {
        var shots = Path.Combine(b.Dir, "my shots");
        Directory.CreateDirectory(shots);
        string big = Path.Combine(shots, "big.png"), tiny = Path.Combine(shots, "tiny.jpg"), rubbish = Path.Combine(shots, "rubbish.png");
        Png(big, 5120, 2880, Color.FromArgb(200, 120, 60));
        Png(tiny, 320, 180, Color.FromArgb(20, 160, 60));
        File.WriteAllText(rubbish, "not a picture");
        var was = File.ReadAllBytes(big);
        string Advice(PreferencesWindow w) => string.Join(" ", Tree(w).OfType<Label>().Select(l => l.Text));
        void Click(PictureTile t, string file) {
            Bot.Files.Enqueue(file == null ? null : new[] { file });
            Call(t, "OnKeyDown", new KeyEventArgs(Keys.Space));
        }
        f.Go("Play");
        await open(w => {
            w.Pictures.SelectedIndex = 0;
            T("the best size is there", System.Text.RegularExpressions.Regex.IsMatch(Advice(w), @"Best size: \d{4} × \d{4} or bigger"), Advice(w));
            Click(w.Tiles[0], null);
            Click(w.Tiles[0], big);
            T("a big one is fine", !Advice(w).Contains("blurry"));
            Pic(w, "own");
        }, "Cancel");
        T("Cancel copies nothing", !Directory.Exists(OwnPictures.Dir));
        await open(w => {
            w.Pictures.SelectedIndex = 0;
            Click(w.Tiles[0], big);
            Click(w.Tiles[1], rubbish);
            T("a file that's no picture is explained", Advice(w).Contains("can't be opened"), Advice(w));
            Click(w.Tiles[1], tiny);
            T("a small one is let through with a warning", Advice(w).Contains("only 320 × 180"), Advice(w));
            Pic(w, "own small");
        }, "Save");
        T("two are kept, the others are the usual ones", OwnPictures.For(0) == OwnPictures.Own(0) && OwnPictures.For(1) == OwnPictures.Own(1) && OwnPictures.For(2) == OwnPictures.UsualFor(2)
            && Directory.GetFiles(OwnPictures.Dir).Length == 2);
        using (var p = OwnPictures.Open(OwnPictures.Own(0)))
            T("a huge one is made smaller", p.Size == new Size(3840, 2160), p.Size + "");
        T("the original is as it was", File.ReadAllBytes(big).SequenceEqual(was));
        Color At() {
            using var x = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(x, new(0, 0, f.Width, f.Height));
            var body = Tree(f).OfType<Backdrop>().Single();
            return x.GetPixel(body.Left + 30, body.Top + 120);
        }
        var c = At();
        T("it shows at once", c.R > c.B, c + "");
        Pic(f, "own on Play");
        await open(w => Click(w.Tiles[0], tiny), "Save");
        c = At();
        T("another takes its place while it's on screen", c.G > c.R && c.G > c.B, c + "");
        await open(w => {
            Call(w.Tiles[0], "OnKeyDown", new KeyEventArgs(Keys.Delete));
            var t = w.Tiles[1];
            Call(t, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, t.Width - 14, 12, 0));
        }, "Save");
        T("the cross brings the usual ones back", !Directory.GetFiles(OwnPictures.Dir).Any() && behind() == 0);
        c = At();
        T("on screen too", c.B > c.R, c + "");
        OwnPictures.Use(3, big);
        var plan = Uninstall.Make(b.S, false, true, Array.Empty<string>());
        T("uninstalling with their things takes the copy", plan.Mine.Contains(OwnPictures.Own(3)) && !Uninstall.Make(b.S, false, false, Array.Empty<string>()).All.Contains(OwnPictures.Own(3)));
        File.WriteAllText(OwnPictures.Own(3), "broken");
        f.Go("Tools");
        await Task.Delay(150);
        T("a broken one is only a plain page", unhandled.Count == 0);
        await open(w => { }, "Cancel");
        OwnPictures.Reset(3);
        f.Go("Play");
    }

    static void Run_prefs() {
        var b = New("a");
        var t = new DateTime(2026, 3, 9, 18, 5, 0);
        T("a new setup shows dates as before", When.Full(new Settings(), t) == "09/03/26 18:05", When.Full(new Settings(), t));
        T("each form", string.Join(" | ", When.Dates.Select(f => When.Day(f, t))) == "09/03/26 | 09/03/2026 | 03/09/2026 | 2026-03-09 | 9 Mar 2026",
            string.Join(" | ", When.Dates.Select(f => When.Day(f, t))));
        T("twelve hours", When.Hour(true, t) == "6:05 PM" && When.Hour(true, t.AddHours(-18)) == "12:05 AM", When.Hour(true, t));
        T("a made-up form is ignored", When.Day("%%rubbish", t) == "09/03/26");
        var us = new Settings { DateForm = "MM/dd/yyyy", TwelveHours = true };
        T("a backup's name", When.Backup(us, @"C:\x\2026-03-09 18.05 before restore 2") == "03/09/2026 6:05 PM  before restore 2", When.Backup(us, @"C:\x\2026-03-09 18.05 before restore 2"));
        T("a backup someone renamed", When.Backup(us, @"C:\x\my good one") == "my good one" && When.Backup(us, @"C:\x\2026-99-09 18.05 manual") == "2026-99-09 18.05 manual");
        var file = Path.Combine(b.Home, "settings.json");
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"Pictures\": 0", "\"Pictures\": 77").Replace("\"FirstPage\": \"\"", "\"FirstPage\": \"Nowhere\"").Replace("\"DateForm\": \"\"", "\"DateForm\": null"));
        T("odd settings are taken as the usual ones", Settings.Load() is { Pictures: Settings.Backgrounds.Everywhere, DateForm: "" } && Settings.Trouble == null);
        Directory.CreateDirectory(Path.Combine(b.Home, "Backgrounds"));
        for (int i = 0; i < 4; i++)
            Png(Path.Combine(b.Home, "Backgrounds", i + ".png"), 80, 50, Color.FromArgb(60 * i + 40, 90, 200));
        Gui(async f => {
            var s = Get<Settings>(f, "s");
            int Behind() => Get<int>(Tree(f).OfType<Backdrop>().Single(), "current");
            string Seen() => Grid(f).Rows[0].Cells[8].Value + "";
            T("an unknown first page opens Play", f.On("Play") && Behind() == 0);
            foreach (var p in PreferencesWindow.Pages) {
                f.Go(p);
                await Task.Delay(120);
                T("the page is there: " + p, f.On(p) && Behind() >= 0);
            }
            f.Go("My mods");
            await Task.Delay(200);
            var day = Directory.GetCreationTime(((Mod)Grid(f).Rows[0].Tag).Dir);
            T("the list, before", Seen() == When.Day("dd/MM/yy", day), Seen());

            PreferencesWindow w = null;
            async Task Open(Action<PreferencesWindow> set, string end) {
                w = null;
                Bot.OnForm = x => { w = x as PreferencesWindow; };
                f.BeginInvoke(async () => await Press(f, "Preferences"));
                await Wait(() => w != null);
                await Task.Delay(150);
                Pic(w, "window");
                Pic(f, "mods before");
                set(w);
                B(w, end).PerformClick();
                await Wait(() => !w.Visible);
                await Task.Delay(200);
                Bot.OnForm = null;
            }
            var had = File.ReadAllText(file);
            await Open(x => x.Date.SelectedIndex = 3, "Cancel");
            T("Cancel changes nothing", s.DateForm == "" && Seen() == When.Day("dd/MM/yy", day) && File.ReadAllText(file) == had);
            await Open(x => {
                T("nothing is cut off", x.Controls.Cast<Control>().All(c => c.Right <= x.ClientSize.Width && c.Bottom <= x.ClientSize.Height));
                x.Date.SelectedIndex = 4;
                x.Time.SelectedIndex = 1;
                x.First.SelectedIndex = 1;
                x.Pictures.SelectedIndex = 1;
                x.Playing.SelectedIndex = 1;
            }, "Save");
            T("the list follows at once", Seen() == When.Day("d MMM yyyy", day), Seen());
            Pic(f, "mods after");
            T("no picture behind this page", Behind() == -1);
            f.Go("Play");
            T("but one on Play", Behind() == 0);
            T("all of it is saved", Settings.Load() is { DateForm: "d MMM yyyy", TwelveHours: true, FirstPage: "My mods", Pictures: Settings.Backgrounds.OnlyPlay, Minimise: true });

            f.Play.PlayTick(true);
            T("a game that was started elsewhere leaves the window", f.WindowState == FormWindowState.Normal);
            Put(f, "started", DateTime.Now);
            f.Play.PlayTick(true);
            T("one started here minimises it", f.WindowState == FormWindowState.Minimized);
            f.WindowState = FormWindowState.Normal;
            f.Play.PlayTick(true);
            T("only once", f.WindowState == FormWindowState.Normal);

            // the backup list shows the date their way and still finds the folder
            Backups.Make(s, "manual");
            string shown = null;
            Bot.OnForm = x => {
                shown = Tree(x).OfType<ComboBox>().FirstOrDefault()?.Text ?? shown;   // the risk of a ban is asked after the list
                x.DialogResult = DialogResult.OK;
            };
            await Press(f, "Restore a backup", 600);
            T("a backup is restored by its new name", shown != null && shown.EndsWith("M  manual") && Backups.List(s).Count == 2, shown + " " + LastBox);
            Bot.OnForm = null;

            await OwnOnes(b, f, Open, Behind);
            f.Size = f.MinimumSize;
            await Task.Delay(250);
            var link = Tree(f).OfType<LinkLabel>().Single(l => l.Text == "Preferences…");
            T("the link fits in a small window", link.Right <= link.Parent.Width && link.Bottom <= link.Parent.Height && link.Parent.Controls.Cast<Control>().All(c => c == link || !c.Bounds.IntersectsWith(link.Bounds)),
                string.Join(" ", link.Parent.Controls.Cast<Control>().Select(c => c.Bounds)));
            Pic(f, "small");
        });
        // every page has to work as the first one
        foreach (var p in PreferencesWindow.Pages) {
            var x = Settings.Load();
            x.FirstPage = p;
            x.Save();
            using var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new(0, 0) };
            f.Show();
            for (int i = 0; i < 20; i++) {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            T("opens on " + p, f.On(p) && (p != "My mods" || Grid(f).Rows.Count > 0));
            Pic(f, "first " + p);
            f.Close();
        }
    }
}
