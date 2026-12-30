using System.Drawing.Drawing2D;
namespace WwmTool;

// The guided Set up: the game, the mods folder and the mod loader, all filled in already, and one button
public class SetupWindow : FramedWindow {
    readonly Settings s;
    readonly Func<Action, Task> work;
    readonly List<Step> rows = new();
    readonly AntdUI.Button go, no;
    readonly Label tell;
    readonly List<AntdUI.Button> change = new();
    readonly ToolTip tip = new();
    int buttons;
    string game, mods;
    bool done;

    public SetupWindow(Settings s, Func<Action, Task> work) : base("Set up Windseal", "Set up Windseal", 730) {
        this.s = s;
        this.work = work;
        game = s.Win64r;
        mods = Setup.SuggestMods(s);
        tell = Centred(new Font("Segoe UI", 10.5f), Ui.Dim, U(156), U(46));
        int y = U(212);
        void Row(string name, Action pick) {
            var row = new Step { Bounds = new(left, y, inner, U(68)), Number = (rows.Count + 1).ToString(), Name_ = name };
            var line = row.Line;
            line.Bounds = new(U(68), U(40), inner - U(pick == null ? 84 : 200), U(22));
            if (pick != null) {
                var b = Ui.Btn("Change…", (_, _) => { pick(); Show_(); });
                b.AccessibleName = "Change: " + name;
                b.AutoSizeMode = AntdUI.TAutoSize.None;
                b.Margin = new(0);
                b.Bounds = new(inner - U(118), U(17), U(100), U(34)); b.Radius = U(17);
                row.Controls.Add(b);
                change.Add(b);
            }
            Controls.Add(row);
            rows.Add(row);
            y += U(80);
        }
        Row("Your game", PickGame);
        Row("Your mods folder", PickMods);
        Row("Mod loader", null);
        go = Ui.InkBtn("Set up", async (_, _) => await Go(), true);
        no = Ui.Btn("Not now", (_, _) => Close());
        AddButtons(no, go);
        AcceptButton = go;
        FormClosing += (_, e) => e.Cancel = !go.Enabled && !done && busy;
        Show_();
    }

    bool busy;

    // the buttons sit under the last row that shows, and the window ends under them
    void Place() {
        var last = rows[rows[2].Visible_ ? 2 : 1];
        buttons = last.Bounds.Bottom + U(22);
        ClientSize = new(wide, buttons + U(44) + U(30));
        int both = go.Width + (done ? 0 : no.Width + U(14));
        no.Location = new((wide - both) / 2, buttons);
        go.Location = new((wide - both) / 2 + both - go.Width, buttons);
    }

    void Show_() {
        bool found = game != "" && File.Exists(Path.Combine(game, "wwm.exe"));
        tell.Text = done ? "Go to My mods and drop a mod there.\nThen press Play with mods, and pick DirectX 12 if Steam asks."
            : found ? "Everything is filled in. Press Set up." : "Your game wasn't found. Press Change and pick its wwm.exe.";
        string have = found ? Game.LoaderVersion(game) : "", mine = Setup.BundledVersion;
        rows[0].Line.Text = found ? game : "Not found";
        rows[1].Line.Text = mods;
        rows[2].Line.Text = done ? have + ", in the game folder" : mine == "" ? "dxgi.dll isn't in Windseal's Loader folder"
            : have == "" ? mine + ", goes in the game folder" : have == mine || !Setup.Old(game) ? have + ", already there" : have + "  →  " + mine;
        // the loader comes with Windseal, so its row is only there when there's something to say about it
        rows[2].Visible = rows[2].Visible_ = !done && (mine == "" || found && Setup.Old(game));
        Place();
        foreach (var r in rows) {
            r.Done = done;
            tip.SetToolTip(r.Line, r.Line.Text);
            r.Invalidate();
        }
        rows[0].Line.ForeColor = found ? Ui.Dim : Ui.Bad;
        go.Enabled = found && !busy;
    }

    // one of the three things it sets up: a gold-edged plate with its number stamped on the left, a tick once done
    sealed class Step : Panel {
        public string Number, Name_;
        public bool Done, Visible_ = true;
        public readonly Label Line = new() { Font = new Font("Segoe UI", 9.5f), ForeColor = Ui.Dim, BackColor = Ui.Card, AutoEllipsis = true, UseMnemonic = false };

        public Step() {
            DoubleBuffered = true;
            BackColor = Ui.Card;
            Controls.Add(Line);
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            var g = e.Graphics;
            float k = DeviceDpi / 96f;
            using (var pen = new Pen(Ui.Line, 1.4f * k))
                g.DrawRectangle(pen, .7f * k, .7f * k, Width - 1.4f * k - 1, Height - 1.4f * k - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new RectangleF(16 * k, Height / 2f - 19 * k, 38 * k, 38 * k);
            using (var path = PlayButton.Frame(box, 6 * k))
            using (var fill = new SolidBrush(Done ? Ui.Bg : Ui.Cinnabar))
            using (var rim = new Pen(Done ? Ui.Good : Ui.Hot, 1.3f * k)) {
                g.FillPath(fill, path);
                g.DrawPath(rim, path);
            }
            using var big = new Font(Ui.Serif, 15f);
            TextRenderer.DrawText(g, Done ? "✓" : Number, big, Rectangle.Round(box), Done ? Ui.Good : Ui.Fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            using var bold = new Font("Segoe UI Semibold", 11f);
            TextRenderer.DrawText(g, Name_, bold, new Point((int)(68 * k), (int)(11 * k)), Ui.Fg, TextFormatFlags.NoPadding);
        }
    }

    void PickGame() {
        using var d = new OpenFileDialog { Filter = "wwm.exe|wwm.exe", Title = "Find wwm.exe in Engine\\Binaries\\Win64r" };
        if (d.ShowDialog(this) == DialogResult.OK)
            game = Path.GetDirectoryName(d.FileName);
    }

    void PickMods() {
        using var d = new FolderBrowserDialog { Description = "Pick your mods folder, or an empty one", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (d.ShowDialog(this) == DialogResult.OK)
            mods = d.SelectedPath;
    }

    async Task Go() {
        if (done) {
            Close();
            return;
        }
        if (busy)
            return;
        // from here on mods are in the game, also when it's started from Steam
        if (!AskWindow.Risk(this, s))
            return;
        if (Game.IsLoader(Setup.Bundled) && !Game.Genuine(Setup.Bundled) && !Say("Not the usual mod loader",
            "The dxgi.dll in Windseal's Loader folder isn't one that came with Windseal. It runs inside the game, as administrator.\n\nOnly go on if you built it yourself. Otherwise download Windseal again.",
            "I built it, go on", "Cancel"))
            return;
        bool own = Game.IsLoader(Setup.Bundled) && !Game.Genuine(Setup.Bundled);
        if (Setup.Others(game).Count > 0 && !Say("Another file is in the way",
            "The game folder already has a dxgi.dll from something else, such as ReShade or another mod loader.\n\nKeep it there under another name, and put Windseal's in its place?",
            "Keep it and go on", "Cancel"))
            return;
        busy = true;
        go.Enabled = no.Enabled = false;
        change.ForEach(b => b.Enabled = false);
        List<string> kept = null;
        try {
            await work(() => {
                if (own)
                    Trust.AddFile("loader", Setup.Bundled);
                kept = Setup.Run(s, game, mods);
            });
            done = true;
            title.Text = "Ready to go";
            no.Visible = false;
            go.Text = "Done";
            Place();
        } catch (Exception e) {
            Log.Told(e);
            Say("Set up didn't finish", Plain.Words(e), "OK", null);
        } finally {
            busy = false;
            go.Enabled = no.Enabled = true;
            change.ForEach(b => { b.Enabled = true; b.Visible = !done; });
            Show_();
        }
        if (kept?.Count > 0)
            Say("Your old file is kept", "It's now called " + string.Join(" and ", kept.Select(Path.GetFileName))
                + ".\n\nWas it ReShade? You can still use it with your mods: Tools, When you play, and pick its ReShade64.dll.", "OK", null);
        if (done && Setup.Elevated())
            Say("Open Windseal again", "Windseal is running as administrator, and so is everything you open from it.\n\nClose it now, then open it the normal way.", "OK", null);
    }

    bool Say(string head, string words, string ok, string cancel) => AskWindow.Say(this, head, words, ok, cancel);
}
