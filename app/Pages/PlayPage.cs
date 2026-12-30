using Button = AntdUI.Button;
namespace WwmTool;

// The first page: start the game, and what needs a look
public sealed class PlayPage : Page {
    public PlayPage(MainForm m) : base(m) { }

    readonly FlowLayoutPanel health = new() {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
        Padding = new(0, 2, 0, 6)
    };

    readonly Label big = Ui.Txt("", false, 13f, true), dx = Ui.Txt("", true);
    PlayButton play, plain;
    DateTime started;
    Button pickDx, setUp;

    // the game was found while it runs: from then on it's known, whatever shop it came from
    void Spot() {
        if (File.Exists(Path.Combine(s.Win64r, "wwm.exe")) || Versions.Running() is not { } w)
            return;
        UseGame(w);
        LoadHealth();
        Say("Found your game");
    }

    public void UseGame(string w) {
        s.Win64r = w;
        s.ModsDir = LoaderIni.ModsDir(w) ?? s.ModsDir;
        s.LastBuild = "";
        s.Save();
    }

    // the guided Set up; also opens by itself the first time Windseal is started
    public void SetUp() {
        using var w = new SetupWindow(s, Work);
        w.ShowDialog(main);
        LoadHealth();
    }

    public override Control View() {
        play = new PlayButton("Play with mods", () => TryAsync(() => Launch(true))) { Size = LogicalToDeviceUnits(new Size(360, 82)), Margin = new(0) };
        plain = new PlayButton("Play without mods", () => TryAsync(() => Launch(false))) { Quiet = true, Size = LogicalToDeviceUnits(new Size(250, 46)) };
        var pick = pickDx = Ui.Btn("Change DirectX version…",
            (_, _) => Try(() => { Game.NeedClosed(); Say("Steam will open the game's properties.\nUnder General, change Selected Launch Option."); Game.PickDirectX(); }));
        pick.Margin = new(0, 0, 8, 8);
        Panel Gap(int h) => new() { Height = LogicalToDeviceUnits(h) };
        Panel Middle(Control c) {
            c.Margin = new(0);
            var row = new Panel { Height = c.PreferredSize.Height };
            row.Controls.Add(c);
            void Place(object o, EventArgs e) {
                row.Height = c.Height;
                c.Left = Math.Max(0, (row.Width - c.Width) / 2);
            }
            row.Layout += (_, e) => Place(null, e);
            c.SizeChanged += Place;
            return row;
        }
        Label Centred(Label l, int h) {
            l.MaximumSize = Size.Empty;
            l.AutoSize = false;
            l.Height = LogicalToDeviceUnits(h);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Margin = new(0);
            return l;
        }
        var title = Centred(Ui.Txt("Where Winds Meet", false, 30f, true), 62);
        title.Font = TitleFont.At(33f);
        Centred(dx, 30);
        dx.ForeColor = Ui.Fg;
        setUp = Ui.Btn("Set up…", (_, _) => Try(SetUp), true);
        var actions = Ui.Bar(setUp, Ui.Btn("Mods look right", (_, _) => Try(() => { s.LastBuild = Game.Build(s.Win64r); s.Save(); LoadHealth(); })),
            Ui.Btn("Back up now", (_, _) => TryAsync(async () => { await Work(() => Backups.Make(s, "manual")); Say("Backed up"); })),
            Ui.Btn("Restore a backup…", (_, _) => TryAsync(Restore)), pick);
        var bottom = new FlowLayoutPanel {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        big.Margin = new(0);
        actions.Dock = DockStyle.None;
        actions.Margin = new(0);
        bottom.Controls.AddRange(new Control[] { big, health, actions });
        var lead = Gap(30);
        var top = Ui.Stack(lead, title, dx, Gap(26), Middle(play), Gap(12), Middle(plain), new Panel());
        var whole = new Panel();
        top.Dock = DockStyle.Fill;
        whole.Controls.Add(top);
        whole.Controls.Add(bottom);
        void Widest() => actions.MaximumSize = new(Math.Max(1, whole.Width), 0);
        // in a tall window the name and the Play buttons grow and move down with it
        float grown = 1;
        whole.SizeChanged += (_, _) => {
            float g = Math.Clamp(whole.Height / (float)LogicalToDeviceUnits(760), 1f, 1.45f);
            if (Math.Abs(g - grown) < .02f)
                return;
            grown = g;
            Size Big(int w, int h) => new((int)(LogicalToDeviceUnits(w) * g), (int)(LogicalToDeviceUnits(h) * g));
            play.Size = Big(360, 82);
            plain.Size = Big(250, 46);
            title.Font = TitleFont.At(33f * g);
            title.Height = (int)(LogicalToDeviceUnits(62) * g);
            lead.Height = LogicalToDeviceUnits(30) + (int)((g - 1) * LogicalToDeviceUnits(200));
        };
        whole.SizeChanged += (_, _) => Widest();
        return whole;
    }

    public async Task Launch(bool mods) {
        if (mods && !AskWindow.Risk(main, s))
            return;
        if (mods && Game.Strange(s.Win64r)) {
            if (!AskWindow.Say(main, "Not the usual mod loader", "The dxgi.dll in the game folder says it's Windseal's, but it isn't one that came with Windseal. It runs inside the game, as administrator.\n\nOnly go on if you built it yourself. Otherwise press Set up, which puts the right one in.",
                "I built it, go on", "Cancel"))
                return;
            Game.TrustLoader(s.Win64r);
        }
        bool run = MayRun();
        var l = new List<string>();
        await Work(() => {
            if (mods && !Game.Running) {
                l = Mods.Fix(s);
                Order.Apply(s);
            }
            Game.SetLoader(s.Win64r, mods);
            if (mods)
                Extras.Ready(s.Win64r);
        });
        if (l.Count > 0)
            Say("Fixed so the game can load " + (l.Count == 1 ? "it" : "them") + ":\n" + string.Join("\n", l));
        var now = started = DateTime.Now;
        Tick();
        try {
            if (run)
                await RunBefore();
            Game.Launch(s.Win64r);
            started = DateTime.Now;
            after = run ? (now, mods) : null;
        } catch { started = default; throw; } finally { Tick(); LoadHealth(); }
    }

    // the commands are kept beside Windseal, where a mod pack that's unzipped over it could bring its own. So one that wasn't confirmed here is named first
    bool MayRun() {
        var l = new[] { s.RunBefore, s.RunAfter }.Where(x => !Trust.Command(x)).ToList();
        if (l.Count == 0)
            return true;
        if (!AskWindow.Say(main, l.Count == 1 ? "Run this command?" : "Run these commands?", string.Join("\n\n", l) + "\n\n" + (l.Count == 1 ? "It" : "They") + " can change anything on this PC. If you didn't add "
            + (l.Count == 1 ? "it" : "them") + " in Tools, When you play, a mod may have.", "Run and play", "Play without"))
            return false;
        l.ForEach(Trust.AddCommand);
        return true;
    }

    async Task Restore() {
        var l = Backups.List(s);
        if (l.Count == 0)
            throw new UserError("There are no backups yet. Use Back up now first.");
        var a = AskFor(main, "Restore a backup", "Restore this one",
            ("Your current setup is saved first", When.Backup(s, l[0]), l.Select(x => When.Backup(s, x)).ToArray()));
        if (a == null)
            return;
        var b = l.FirstOrDefault(x => When.Backup(s, x) == a[0]) ?? throw new UserError("Pick one from the list.");
        if (!AskWindow.Risk(main, s))
            return;
        var dlls = Backups.NewDlls(s, b);
        bool too = dlls.Count > 0 && Ask("This backup also loads " + (dlls.Count == 1 ? "a DLL" : "DLLs") + " into the game that you don't use now:\n\n• " + string.Join("\n• ", dlls)
            + "\n\nA DLL can do anything the game can, as administrator. Load " + (dlls.Count == 1 ? "it" : "them") + " again? No restores everything else.");
        await Work(() => Backups.Restore(s, b, too));
        LoadHealth();
        Say("Restored");
    }

    string healthShown;

    public override void Open() => LoadHealth();

    public void LoadHealth() {
        var h = Game.Health(s);
        int bad = h.Count(x => !x.ok);
        big.Text = bad == 0 ? "Ready" : bad == 1 ? "1 thing needs a look" : bad + " things need a look";
        big.ForeColor = bad == 0 ? Ui.Good : Ui.Bad;
        setUp.Visible = Setup.Needed(s);
        int? d = Game.SavedDirectX();
        pickDx.Visible = s.Win64r == "" || Versions.InSteam(s.Win64r);
        dx.Text = !pickDx.Visible ? Versions.Shop(s.Win64r) == "Epic" ? "If you're asked, pick DirectX 12." : "DirectX 12" : d == null
            ? "Steam will ask. Pick DirectX 12." : "DirectX " + (d == 1 ? "12" : "11. The Library needs 12.");
        var now = string.Join("\n", h.Select(x => x.ok + x.text));
        if (now == healthShown)
            return;
        healthShown = now;
        health.SuspendLayout();
        Ui.Drop(health);
        tip.SetToolTip(big, string.Join("\n", h.Where(x => x.ok).Select(x => "✓  " + x.text)));
        foreach (var (_, t) in h.Where(x => !x.ok)) {
            var l = Ui.Txt("!  " + t, false, 10f);
            l.ForeColor = Ui.Bad;
            health.Controls.Add(l);
        }
        health.ResumeLayout();
    }

    // true while the game is on its way
    public bool PlayTick(bool run) {
        if (run) {
            if (started != default && s.Minimise)
                main.WindowState = FormWindowState.Minimized;
            started = default;
            Spot();
        }
        RunAfter(run);
        bool wait = !run && (DateTime.Now - started).TotalSeconds < 60;
        play.Enabled = plain.Enabled = !run && !wait && s.Win64r != "";
        return wait;
    }

    (DateTime from, bool mods)? after;

    // gives a quick command, such as copying files, time to finish; a program that stays open doesn't hold the game up for long
    async Task RunBefore() {
        if (s.RunBefore == "")
            return;
        using var p = Extras.Run(s.RunBefore, s.Win64r);
        if (p == null)
            return;
        try {
            await p.WaitForExitAsync(new CancellationTokenSource(3000).Token);
        } catch (OperationCanceledException) { return; }
        if (p.ExitCode != 0)
            Warn("The command before the game reported a problem (" + p.ExitCode + ")");
    }

    // with mods: once the loader has written its log, so it's in the game by then
    void RunAfter(bool running) {
        if (after is not { } t)
            return;
        if (!running) {
            if (DateTime.Now - t.from > TimeSpan.FromMinutes(10))
                after = null;
            return;
        }
        if (t.mods && File.GetLastWriteTime(Game.LoaderLog(s.Win64r)) < t.from)
            return;
        after = null;
        if (s.RunAfter != "")
            Try(() => Follow(Extras.Run(s.RunAfter, s.Win64r)));
    }

    const int Soon = 15;   // seconds. A command that ends later than this did its work, or was a program the person closed

    // it has no window, so nobody else would say that it failed
    async void Follow(System.Diagnostics.Process p) {
        if (p == null)
            return;
        using (p)
            try {
                var from = DateTime.Now;
                await p.WaitForExitAsync();
                if (p.ExitCode == 0)
                    return;
                Log.Problem("The command after the game started ended with " + p.ExitCode + ", after " + (int)(DateTime.Now - from).TotalSeconds + " s");
                if ((DateTime.Now - from).TotalSeconds <= Soon && !main.IsDisposed)
                    Warn("The command after the game started reported a problem (" + p.ExitCode + ")");
            } catch (Exception e) { Log.Error("Couldn't follow the command after the game started", e); }
    }
}
