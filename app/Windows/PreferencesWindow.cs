namespace WwmTool;

// How Windseal itself looks and behaves. Nothing here touches Windows, the game or the mods
public class PreferencesWindow : FramedWindow {
    public static readonly string[] Pages = { "Play", "My mods", "Library", "Make a mod", "Tools" };
    public readonly ComboBox Date, Time, First, Pictures, Playing, Picks;
    public readonly KeyField Overlay, Mouse;
    public readonly PictureTile[] Tiles;
    readonly string[] picked = new string[OwnPictures.Places.Length];   // null: as it was, "": Windseal's own, else a file to use
    readonly Label advice;
    readonly Size best = OwnPictures.Best(Screen.PrimaryScreen.Bounds);

    public PreferencesWindow(Settings s) : base("Preferences", "Preferences", 640, seal: false) {
        int y = U(168) - Up;
        ComboBox Row(string name, int now, params string[] choices) {
            const int words = 220;
            var l = new Label {
                Text = name, ForeColor = Ui.Fg, BackColor = Color.Transparent, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10.5f), Bounds = new(left, y, U(words), U(32))
            };
            l.MouseDown += Grab;
            var c = new AskWindow.InkCombo {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, AccessibleName = name, Font = new Font("Segoe UI", 10.5f),
                ItemHeight = U(24), Bounds = new(left + U(words), y, inner - U(words), U(32))
            };
            c.Items.AddRange(choices);
            c.SelectedIndex = Math.Max(0, now);
            Controls.Add(l);
            Controls.Add(c);
            l.Height = c.Height;   // a drop-down picks its own height
            y += U(46);
            return c;
        }
        // the last day of the year, so the day and the month can't be mixed up
        var day = new DateTime(DateTime.Now.Year, 12, 31, 18, 45, 0);
        Date = Row("Date", Array.IndexOf(When.Dates, s.DateForm), When.Dates.Select(f => When.Day(f, day)).ToArray());
        Time = Row("Time", s.TwelveHours ? 1 : 0, When.Hour(false, day), When.Hour(true, day));
        First = Row("Open Windseal on", Array.IndexOf(Pages, s.FirstPage), Pages);
        Playing = Row("When the game starts", s.Minimise ? 1 : 0, "Stay open", "Minimise Windseal");
        Pictures = Row("Background pictures", (int)s.Pictures, "On every page", "Only on Play", "Off");
        Picks = Row("What you pick in the game", s.Blinking ? 1 : 0, "Yellow, or pink if modded", "Blinks");
        KeyField Press(string name, string raw) {
            const int words = 220;
            var l = new Label {
                Text = name, ForeColor = Ui.Fg, BackColor = Color.Transparent, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10.5f), Bounds = new(left, y, U(words), U(34))
            };
            l.MouseDown += Grab;
            var k = new KeyField(name, raw) { Bounds = new(left + U(words), y, inner - U(words), U(34)) };
            k.Said += t => Advise(t == "" ? null : t);
            Controls.Add(l);
            Controls.Add(k);
            y += U(46);
            return k;
        }
        Overlay = Press("Overlay in the game", s.OverlayKey);
        Mouse = Press("Hold for the mouse on it", s.MouseKey);
        int gap = U(10), w1 = (inner - 3 * gap) / 4, h1 = w1 * 9 / 16 + U(22);
        Tiles = OwnPictures.Places.Select((name, i) => {
            var t = new PictureTile(name) { Bounds = new(left + i * (w1 + gap), y + U(4), w1, h1) };
            t.Picked += () => Pick(i);
            t.Cleared += () => {
                picked[i] = "";
                t.Set(Look(OwnPictures.UsualFor(i)), false);
                Advise();
            };
            t.Set(Look(OwnPictures.For(i)), File.Exists(OwnPictures.Own(i)));
            Controls.Add(t);
            return t;
        }).ToArray();
        void Dimmed() {
            for (int i = 0; i < Tiles.Length; i++)
                Tiles[i].Unused = Pictures.SelectedIndex == 2 || Pictures.SelectedIndex == 1 && i > 0;
        }
        Pictures.SelectedIndexChanged += (_, _) => Dimmed();
        Dimmed();
        y += h1 + U(8);
        advice = Centred(new Font("Segoe UI", 9.5f), Ui.Dim, y, U(44));
        Advise();
        y += U(44);
        var save = Ui.InkBtn("Save", (_, _) => {
            if (Clash(s) is { } no) {
                Advise(no);
                return;
            }
            if (!Keep())
                return;
            s.OverlayKey = Overlay.Raw;
            s.MouseKey = Mouse.Raw;
            s.DateForm = When.Dates[Date.SelectedIndex];
            s.TwelveHours = Time.SelectedIndex == 1;
            s.FirstPage = Pages[First.SelectedIndex];
            s.Pictures = (Settings.Backgrounds)Pictures.SelectedIndex;
            s.Minimise = Playing.SelectedIndex == 1;
            s.Blinking = Picks.SelectedIndex == 1;
            DialogResult = DialogResult.OK;
        }, true);
        var cancel = Ui.Btn("Cancel", (_, _) => Close());
        y += U(14);
        foreach (var (b, w) in new[] { (cancel, 130), (save, 170) }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0);
            b.Size = new(U(w), U(44));
            Controls.Add(b);
        }
        cancel.Location = new((wide - cancel.Width - save.Width - U(14)) / 2, y);
        save.Location = new(cancel.Right + U(14), y);
        AcceptButton = save;
        ClientSize = new(wide, y + U(44) + U(30));
        Shown += (_, _) => Date.Focus();
    }

    // one key for one thing
    string Clash(Settings s) {
        if (Overlay.Raw != "" && Overlay.Raw == Mouse.Raw)
            return "Both keys of the overlay are " + KeyNames.Say(Mouse.Raw) + ". Pick another for one of them.";
        foreach (var k in new[] { (Overlay.Raw, s.OverlayKey), (Mouse.Raw, s.MouseKey) }.Where(k => k.Item1 != "" && k.Item1 != k.Item2).Select(k => KeyNames.Say(k.Item1)))
            if (Mods.List(s).FirstOrDefault(m => m.On && m.RawKeys.Contains(k, StringComparer.OrdinalIgnoreCase)) is { } m)
                return k + " is already used by your mod \"" + m.Name + "\". Pick another key.";
        return null;
    }

    void Advise(string trouble = null) {
        advice.ForeColor = trouble == null ? Ui.Dim : Ui.Bad;
        advice.Text = trouble ?? "Click a picture to use your own screenshot.\nBest size: " + best.Width + " × " + best.Height + " or bigger, .png or .jpg";
    }

    static Image Look(string file) {
        try {
            return file == null ? null : OwnPictures.Open(file);
        } catch (Exception e) when (OwnPictures.Unreadable(e)) { return null; }
    }

    void Pick(int i) {
        using var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp", Title = "Background for " + OwnPictures.Places[i] };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        if (Look(d.FileName) is not { } p) {
            Advise("That picture can't be opened. Pick a .png or .jpg.");
            return;
        }
        picked[i] = d.FileName;
        var size = p.Size;
        Tiles[i].Set(p, true);
        Advise(OwnPictures.Small(size, best) ? "That one is only " + size.Width + " × " + size.Height + ", so it may look blurry.\nBest size: "
            + best.Width + " × " + best.Height + " or bigger" : null);
    }

    // nothing is copied or removed before Save
    bool Keep() {
        for (int i = 0; i < picked.Length; i++)
            try {
                if (picked[i] == "")
                    OwnPictures.Reset(i);
                else if (picked[i] != null)
                    OwnPictures.Use(i, picked[i]);
                picked[i] = null;
            } catch (Exception e) when (OwnPictures.Unreadable(e)) {
                Log.Error("Couldn't change a background", e);
                Advise("The picture for " + OwnPictures.Places[i] + " couldn't be saved. " + Plain.Words(e));
                return false;
            }
        return true;
    }
}
