namespace WwmTool;

// The guided Set up: the game, the mods folder and the mod loader, all filled in already, and one button
public class SetupWindow : InkWindow {
    readonly Settings s;
    readonly Func<Action, Task> work;
    readonly List<(Label mark, Label line)> rows = new();
    readonly AntdUI.Button go, no;
    readonly Label title, tell;
    readonly List<AntdUI.Button> change = new();
    string game, mods;
    bool done;
    public bool Finished => done;

    public SetupWindow(Settings s, Func<Action, Task> work) : base("Set up Windseal", sized: false) {
        this.s = s;
        this.work = work;
        game = s.Win64r;
        mods = Setup.SuggestMods(s);
        int wide = U(600);
        var p = new FlowLayoutPanel {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new(U(24), U(18), U(24), U(14))
        };
        title = Ui.Txt("Set up Windseal");
        title.Font = new Font(Ui.Serif, 18f);
        title.ForeColor = Ui.Hot;
        title.Margin = new(0, 0, 0, U(6));
        tell = Ui.Txt("", true, 10f);
        tell.MaximumSize = new(wide, 0);
        tell.Margin = new(0, 0, 0, U(14));
        p.Controls.Add(title);
        p.Controls.Add(tell);
        void Row(string name, Action pick) {
            var row = new TableLayoutPanel { ColumnCount = 3, RowCount = 2, Size = new(wide, U(58)), Margin = new(0, 0, 0, U(8)) };
            row.ColumnStyles.Add(new(SizeType.Absolute, U(38)));
            row.ColumnStyles.Add(new(SizeType.Percent, 100));
            row.ColumnStyles.Add(new(SizeType.Absolute, U(112)));
            row.RowStyles.Add(new(SizeType.Percent, 50));
            row.RowStyles.Add(new(SizeType.Percent, 50));
            Label L(string t, Font f, Color c, ContentAlignment a) => new() {
                Text = t, Font = f, ForeColor = c, Dock = DockStyle.Fill, TextAlign = a, AutoEllipsis = true, UseMnemonic = false, Margin = new(0)
            };
            var mark = L("", new Font(Ui.Serif, 17f), Ui.Hot, ContentAlignment.MiddleLeft);
            var line = L("", new Font("Segoe UI", 9.5f), Ui.Dim, ContentAlignment.TopLeft);
            row.Controls.Add(mark, 0, 0);
            row.SetRowSpan(mark, 2);
            row.Controls.Add(L(name, new Font("Segoe UI Semibold", 11f), Ui.Fg, ContentAlignment.BottomLeft), 1, 0);
            row.Controls.Add(line, 1, 1);
            if (pick != null) {
                var b = Ui.Btn("Change…", (_, _) => { pick(); Show_(); });
                b.AccessibleName = "Change: " + name;
                b.Anchor = AnchorStyles.Right;
                b.Margin = new(0);
                row.Controls.Add(b, 2, 0);
                row.SetRowSpan(b, 2);
                change.Add(b);
            }
            p.Controls.Add(row);
            rows.Add((mark, line));
        }
        Row("Your game", PickGame);
        Row("Your mods folder", PickMods);
        Row("Mod loader", null);
        go = Ui.Btn("Set up", async (_, _) => await Go(), true);
        no = Ui.Btn("Not now", (_, _) => Close());
        var bar = Ui.Bar(no, go);
        bar.Dock = DockStyle.None;
        bar.Margin = new(0, U(8), 0, 0);
        p.Controls.Add(bar);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(p);
        AcceptButton = go;
        FormClosing += (_, e) => e.Cancel = !go.Enabled && !done && busy;
        Show_();
    }

    bool busy;

    void Show_() {
        bool found = game != "" && File.Exists(Path.Combine(game, "wwm.exe"));
        tell.Text = done ? "Go to My mods and drop a mod there. Then press Play with mods, and pick DirectX 12 if Steam asks."
            : found ? "Everything is filled in. Press Set up." : "Your game wasn't found. Press Change and pick its wwm.exe.";
        string have = found ? Game.LoaderVersion(game) : "", mine = Setup.BundledVersion;
        rows[0].line.Text = found ? game : "Not found";
        rows[1].line.Text = mods;
        rows[2].line.Text = done ? have + ", in the game folder" : mine == "" ? "dxgi.dll isn't in Windseal's Loader folder"
            : have == "" ? mine + ", goes in the game folder" : have == mine || !Setup.Old(game) ? have + ", already there" : have + "  →  " + mine;
        for (int i = 0; i < rows.Count; i++) {
            rows[i].mark.Text = done ? "✓" : (i + 1).ToString();
            rows[i].mark.ForeColor = done ? Ui.Good : Ui.Hot;
        }
        rows[0].line.ForeColor = found ? Ui.Dim : Ui.Bad;
        go.Enabled = found && !busy;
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
        if (Setup.Others(game).Count > 0 && MessageBox.Show(this,
            "The game folder already has a dxgi.dll from something else, such as ReShade or another mod loader.\n\nKeep it there under another name, and put Windseal's in its place?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        busy = true;
        go.Enabled = no.Enabled = false;
        change.ForEach(b => b.Enabled = false);
        List<string> kept = null;
        try {
            await work(() => kept = Setup.Run(s, game, mods));
            done = true;
            title.Text = "Ready to go";
            no.Visible = false;
            go.Text = "Done";
        } catch (Exception e) {
            if (e.GetType() != typeof(Exception) || e.InnerException != null)
                Log.Error("Set up", e);
            MessageBox.Show(this, Plain.Words(e), Text);
        } finally {
            busy = false;
            go.Enabled = no.Enabled = true;
            change.ForEach(b => { b.Enabled = true; b.Visible = !done; });
            Show_();
        }
        if (kept?.Count > 0)
            MessageBox.Show(this, "The old one is kept as " + string.Join(" and ", kept.Select(Path.GetFileName))
                + ".\n\nWas it ReShade? You can still use it with your mods: Tools, When you play, and pick its ReShade64.dll.", Text);
    }
}
