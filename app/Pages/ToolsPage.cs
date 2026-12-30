using System.Diagnostics;
using System.Text.RegularExpressions;
namespace WwmTool;

// Tools: checks, converters, folders, credits, uninstall
public sealed class ToolsPage : Page {
    public ToolsPage(MainForm m) : base(m) { }

    Label loaderCredit;

    // the number is read from the loader itself, so it changes when the loader is updated
    static string LoaderCredit(string v) =>
        "With its own mod loader" + (v == "" ? "" : " " + v)
            + ", based on 3DMigoto's mod format (Chiri, Bo3b, DarkStarSword). Uses MinHook (Tsuda Kageyu), AntdUI (Tom) and .NET (Microsoft).";

    void AddCredits(Control page) {
        Label Small(string t, Color c, int below) {
            var l = Ui.Txt(t, true, 8.5f);
            l.ForeColor = c;
            l.Margin = new(0, 0, 0, LogicalToDeviceUnits(below));
            page.Controls.Add(l);
            return l;
        }
        var grey = Color.FromArgb(146, 140, 126);
        Small("Windseal " + About.Version + " is made by " + About.Author + ". Source-available: free to use, change and share, not to sell.", Ui.Dim, 6);
        loaderCredit = Small(LoaderCredit(Game.LoaderVersion(s.Win64r)), grey, 4);
        Small("Where Winds Meet and its assets belong to Everstone Studio and NetEase Games.", grey, 8);
    }

    // one folder or program. Clear is there only when it isn't on its default
    record Place(string Name, string Where, string About, Func<Task> Change, Action Clear = null);

    readonly List<(ToolCard card, AntdUI.Button reset)> places = new();

    public override Control View() {
        const int Across = 3;
        int U(int n) => LogicalToDeviceUnits(n);
        var t = new TableLayoutPanel { ColumnCount = Across, RowCount = 0 };
        for (int i = 0; i < Across; i++)
            t.ColumnStyles.Add(new(SizeType.Percent, 100f / Across));
        var rows = new List<RowStyle>();
        void Part(PartName title, params Control[] cards) {
            int row = t.RowCount++;
            t.RowStyles.Add(new(SizeType.Absolute, U(34)));
            t.Controls.Add(title, 0, row);
            t.SetColumnSpan(title, Across);
            for (int i = 0; i < cards.Length; i++) {
                if (i % Across == 0) {
                    row = t.RowCount++;
                    var r = new RowStyle(SizeType.Absolute, U(62));
                    rows.Add(r);
                    t.RowStyles.Add(r);
                }
                cards[i].Margin = new(0, 0, i % Across == Across - 1 ? 0 : U(8), U(8));
                t.Controls.Add(cards[i], i % Across, row);
            }
        }
        ToolCard Do(string name, string art, string line, Func<Task> act) => new(name, art, line, () => TryAsync(act, "Tools: " + name));
        ToolCard Spot(string name, string art) {
            int i = places.Count;
            var c = new ToolCard(name, art, "", () => UsePlace(i, false));
            var b = Ui.Btn("Reset", (_, _) => UsePlace(i, true));
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Font = new Font("Segoe UI Semibold", 8.5f);
            b.Size = new(U(52), U(24));
            b.Padding = new(0);
            b.Margin = new(0);
            b.AccessibleName = "Reset " + name;
            b.Visible = false;
            c.Controls.Add(b);
            c.Layout += (_, _) => b.Location = new(c.Width - b.Width - U(8), U(8));
            places.Add((c, b));
            return c;
        }
        Part(new("Mods and pictures"), Do("Check all mods", "check", "Missing files, clashes, typos", CheckAll),
            Do("New empty mod…", "new", "A blank mod to fill in", NewEmpty), Do("Logs and report…", "log", "If something is wrong", Logs),
            Do("PNG → DDS…", "todds", "Pictures for a mod", ToDds), Do("DDS → PNG…", "topng", "Pictures you can edit", ToPng),
                Do("When you play…", "play", "ReShade, DLLs, commands", WhenPlaying));
        // in the same order as Places()
        Part(new("Folders and programs", "Click one to change it"), Spot("Mods", "mods"), Spot("Pictures", "pictures"), Spot("Library", "library"),
            Spot("Backups", "backups"), Spot("Removed mods", "removed"), Spot("Game", "game"), Spot("Paint program", "paint"), Spot("Blender", "blender"),
            Spot("Logs", "log"));
        t.RowCount++;
        t.RowStyles.Add(new(SizeType.Percent, 100));
        // taller cards when there's room; everything still fits in the smallest window
        t.SizeChanged += (_, _) => {
            int h = Math.Clamp((t.Height - 2 * U(34)) / rows.Count, U(56), U(80));
            if (rows[0].Height == h)
                return;
            t.SuspendLayout();
            foreach (var r in rows)
                r.Height = h;
            t.ResumeLayout();
        };

        LinkLabel Link(string text, Action act) {
            var l = new LinkLabel {
                Text = text, AutoSize = true, Font = new Font("Segoe UI", 9.5f), LinkColor = Ui.Hot, ActiveLinkColor = Ui.Fg,
                LinkBehavior = LinkBehavior.HoverUnderline, Margin = new(0, 0, U(20), 0), UseMnemonic = false
            };
            l.LinkClicked += (_, _) => act();
            return l;
        }
        var links = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new(0) };
        links.Controls.Add(Link("Licence and credits…", () => Try(() => { using var w = new LegalWindow(); w.ShowDialog(main); })));
        links.Controls.Add(Link("Uninstall…", () => TryAsync(RemoveWindseal)));
        var about = new FlowLayoutPanel {
            Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(0, U(4), 0, U(4))
        };
        AddCredits(about);
        about.Controls.Add(links);
        t.Dock = DockStyle.Fill;
        var whole = new Panel();
        whole.Controls.Add(t);
        whole.Controls.Add(about);
        return whole;
    }

    void UsePlace(int i, bool reset) => TryAsync(async () => {
        var p = Places()[i];
        if (!reset)
            await p.Change();
        else if (p.Clear != null) {
            p.Clear();
            s.Save();
        } else
            return;
        LoadFolders();
    });

    public override void Open() => LoadFolders();

    void LoadFolders() {
        var v = Game.LoaderVersion(s.Win64r);
        loaderCredit.Text = LoaderCredit(v);
        var list = Places();
        for (int i = 0; i < list.Count; i++) {
            var (card, reset) = places[i];
            var p = list[i];
            card.Line = p.Where;
            reset.Visible = p.Clear != null;
            tip.SetToolTip(card, p.Where + (p.About == "" ? "" : "\n" + p.About));
        }
    }

    List<Place> Places() {
        string Dir(string t) {
            using var d = new FolderBrowserDialog { Description = t, UseDescriptionForTitle = true, ShowNewFolderButton = true };
            return d.ShowDialog(main) == DialogResult.OK ? d.SelectedPath : null;
        }
        // the ones on this PC to choose from, and picking wwm.exe by hand
        void PickGame() {
            const string hand = "Pick it myself…";
            var l = Versions.All();
            var other = l.Where(p => !p.Folder.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase)).ToList();
            string w = null;
            if (other.Count > 0) {
                var a = AskFor(main, "Which game?", "Use this one", ("", Versions.Label(other[0]), l.Select(Versions.Label).Append(hand).ToArray()));
                if (a == null)
                    return;
                w = l.FirstOrDefault(p => Versions.Label(p) == a[0])?.Folder;
                if (w == null && a[0] != hand)
                    throw new UserError("Pick one from the list.");
            }
            w ??= Exe("Find wwm.exe in Engine\\Binaries\\Win64r", "wwm.exe") is { } f ? Path.GetDirectoryName(f) : null;
            if (w != null && !w.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase))
                Play.UseGame(w);
        }
        string Exe(string t, string filter) {
            using var d = new OpenFileDialog { Filter = filter + "|" + filter, Title = t };
            return d.ShowDialog(main) == DialogResult.OK ? d.FileName : null;
        }
        async Task PickMods() {
            var d = Dir("Pick your mods folder, or an empty folder to copy your setup into");
            if (d == null)
                return;
            await Work(() => Folders.UseMods(s, d));
            Say("Mods folder changed");
        }
        Task Own(string t, Action<string> put) => Now(() => {
            var d = Dir(t);
            if (d == null)
                return;
            if (Folders.Within(d, s.ModsDir))
                throw new UserError("Pick a folder outside the mods folder, or the game would try to load what's in it.");
            put(d);
            s.Save();
        });
        Task Program(string t, string filter, Action<string> put) => Now(() => {
            if (Exe(t, filter) is not { } f)
                return;
            put(f);
            Trust.AddProgram(f);
            s.Save();
        });
        return new() {
            new("Mods", s.ModsDir, "An empty folder gets a copy of your current setup. The old folder stays where it is.", PickMods),
            new("Pictures", s.Textures, "", () => Own("Where should pictures go?", d => s.TexturesDir = d), s.TexturesDir == "" ? null : () => s.TexturesDir = ""),
            new("Library", s.Library, "Things you collected from the game. What's already there stays in the old folder.",
                () => Own("Where should the library go?", d => s.LibraryDir = d), s.LibraryDir == "" ? null : () => s.LibraryDir = ""),
            new("Backups", s.Backup, "", () => Own("Where should backups go?", d => s.BackupsDir = d), s.BackupsDir == "" ? null : () => s.BackupsDir = ""),
            new("Removed mods", s.Removed, "", () => Own("Where should removed mods go?", d => s.RemovedDir = d),
                s.RemovedDir == "" ? null : () => s.RemovedDir = ""),
            new("Game", s.Win64r == "" ? "Not found" : s.Win64r, "", () => Now(PickGame)),
            new("Paint program", s.Paint == "" ? "Windows default" : s.Paint, "", () => Program("Pick your paint program", "*.exe", f => s.Paint = f),
                s.Paint == "" ? null : () => s.Paint = ""),
            new("Blender", Shapes.FindBlender(s) ?? "Not found", "", () => Program("Find blender.exe", "blender.exe", f => s.Blender = f),
                s.Blender == "" ? null : () => s.Blender = ""),
            new("Logs", s.Logs, "What's there moves along. How many are kept: Logs and report.", () => Own("Where should the logs go?", d => LogFolder.Use(s, d)),
                s.LogsDir == "" ? null : () => LogFolder.Use(s, "")),
        };
    }

    async Task NewEmpty() {
        var a = AskFor(main, "New empty mod", "Create", ("Name", "", null), ("Group (optional)", "", Mods.Groups(s).ToArray()), ("Mesh ID (optional)", "", null));
        if (a == null)
            return;
        if (a[2] != "" && !Regex.IsMatch(a[2], "^[0-9a-fA-F]{8}$"))
            throw new UserError("A mesh ID is 8 characters, 0-9 and a-f.");
        var d = Mods.Blank(s, a[0], a[1], a[2].ToLowerInvariant());
        Go("My mods");
        ModList.LoadMods(d);
        ModList.Edit(mods.First(x => x.Dir.Equals(d, StringComparison.OrdinalIgnoreCase)));
        await Task.CompletedTask;
    }

    async Task ToDds() {
        using var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.bmp", Multiselect = true };
        if (d.ShowDialog(main) != DialogResult.OK)
            return;
        await Work(() => {
            if (d.FileNames.All(f => f.EndsWith("_alpha.png")))
                throw new UserError("An _alpha picture is the see-through part of another one. Pick the main picture, and this is used with it.");
            foreach (var f in d.FileNames) {
                if (f.EndsWith("_alpha.png"))
                    continue;
                var o = Path.ChangeExtension(f, ".dds");
                if (File.Exists(o))
                    throw new UserError(Path.GetFileName(o) + " already exists. Move it away first.");
                var al = Path.ChangeExtension(f, null) + "_alpha.png";
                TextureFile.ToDds(f, File.Exists(al) ? al : null, false, o, true);
            }
        });
        Say("Done");
    }

    async Task ToPng() {
        using var d = new OpenFileDialog { Filter = "DDS|*.dds", Multiselect = true };
        if (d.ShowDialog(main) != DialogResult.OK)
            return;
        await Work(() => {
            foreach (var f in d.FileNames) {
                var o = Path.ChangeExtension(f, ".png");
                if (File.Exists(o))
                    throw new UserError(Path.GetFileName(o) + " already exists. Move it away first.");
                TextureFile.DdsToPng(f, o, null);
            }
        });
        Say("Done");
    }

    async Task CheckAll() {
        var sb = new System.Text.StringBuilder();
        await Work(() => {
            foreach (var m in Mods.List(s)) {
                var r = Mods.Check(s, m);
                if (r.Count > 0)
                    sb.Append(m.Name + ":\n• " + string.Join("\n• ", r.Take(8)) + "\n\n");
            }
        });
        Say(sb.Length == 0 ? "No mistakes found" : sb.ToString().Trim());
    }

    Task Logs() {
        using var w = new LogWindow(s);
        w.ShowDialog(main);
        return Task.CompletedTask;
    }

    async Task RemoveWindseal() {
        Game.NeedClosed();
        if (Lib.collecting || Live.Busy)
            throw new UserError("Windseal is still reading from the game. Wait a moment, then try again.");
        bool mods, own;
        using (var w = new UninstallWindow()) {
            if (w.ShowDialog(main) != DialogResult.OK)
                return;
            mods = w.RemoveMods;
            own = w.RemoveMine;
        }
        Uninstall.Plan plan = null;
        await Work(() => plan = Uninstall.Make(s, mods, own));
        // the things that hurt to lose are named before anything happens
        if (mods || own) {
            var l = new List<string>();
            if (mods) {
                var n = Mods.List(s).Select(m => m.Name).ToList();
                l.Add(n.Count == 0 ? "• mod settings"
                    : "• " + n.Count + (n.Count == 1 ? " mod: " : " mods: ") + string.Join(", ", n.Take(8))
                    + (n.Count > 8 ? " and " + (n.Count - 8) + " more" : ""));
                if (plan.Loader.Count > 0)
                    l.Add("• the mod loader");
            }
            if (own)
                l.Add("• " + plan.Mine.Count + " pictures, library things and backups");
            if (!Ask("Move these to the Recycle Bin?\n\n" + string.Join("\n", l) + "\n\nAnything too big for it is deleted for good."))
                return;
        }
        main.tick.Stop();
        try {
            hunter?.Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        Log.Off = true;
        List<string> left = null;
        try {
            await Work(() => left = Uninstall.Run(plan));
        } catch {   // Windseal stays, so it goes on as before
            Log.Off = false;
            main.tick.Start();
            throw;
        }
        var home = Settings.Home.TrimEnd('\\');
        var exe = Environment.ProcessPath;
        var rest = Directory.EnumerateFileSystemEntries(home).Where(x => !x.Equals(exe, StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToList();
        var back = plan.Other != "" ? "\n\nWindseal didn't put this in the game folder, so it was left there: " + Path.GetFileName(plan.Other) : plan.Back == "" ? "" : !File.Exists(plan.Back) ? "\n\nThe dxgi.dll you had before Windseal is back in the game folder."
            : "\n\nThe dxgi.dll you had before Windseal couldn't be put back. It's here:\n" + plan.Back;
        MessageBox.Show(main,
            "Windseal is uninstalled." + (mods ? "" : "\n\nYour mods: " + s.ModsDir)
                + back
                + (rest.Count > 0 ? "\n\nStill in its folder: " + string.Join(", ", rest.Take(10)) + (rest.Count > 10 ? " and more" : "") : "")
                + (left.Count > 0 ? "\n\nCouldn't be removed:\n" + string.Join("\n", left.Take(6)) : ""),
            main.Text);
        Process.Start(Uninstall.Last(exe, home));
        main.Close();
    }

    // what's new is named once more before it's used: a DLL or a command can do anything, unlike a mod
    bool Trusted(string[] a, List<string> dlls) {
        var l = dlls.Except(LoaderIni.Dlls(s.Win64r), StringComparer.OrdinalIgnoreCase).Select(x => "• Loaded into the game, as administrator:\n" + x).ToList();
        foreach (var (now, was, when) in new[] { (a[0], s.RunBefore, "before the game starts"), (a[1], s.RunAfter, "once the game is running") })
            if (now != "" && (now != was || !Trust.Command(now)))
                l.Add("• Run " + when + ":\n" + now);
        return l.Count == 0 || Ask("Do you trust " + (l.Count == 1 ? "this" : "these") + "?\n\n" + string.Join("\n\n", l) + "\n\nUnlike a mod, " + (l.Count == 1 ? "it" : "they") + " can change anything on this PC.");
    }

    Task WhenPlaying() {
        var a = new[] { s.RunBefore, s.RunAfter, string.Join("\r\n", LoaderIni.Dlls(s.Win64r)) };
        while (true) {
            a = AskFor(main, "When you play", "Save", ("Run before the game starts", a[0], AskWindow.Program),
                ("Run once the game is running", a[1], AskWindow.Program),
                ("DLLs to load with your mods, such as ReShade. Only add ones you trust", a[2], AskWindow.Dlls));
            if (a == null)
                return Task.CompletedTask;
            try {
                var l = Extras.Read(a[2]);
                if (!Trusted(a, l))
                    continue;   // back to the window, with everything still filled in
                if (!l.SequenceEqual(LoaderIni.Dlls(s.Win64r)))
                    LoaderIni.SetDlls(s.Win64r, l);
                Extras.Ready(s.Win64r);
                s.RunBefore = a[0];
                s.RunAfter = a[1];
                Trust.AddCommand(a[0]);
                Trust.AddCommand(a[1]);
                s.Save();
                Play.LoadHealth();
                Say(Game.Running ? "Saved. It counts from the next start" : "Saved");
                return Task.CompletedTask;
            } catch (Exception e) { Bad(e); }   // back to the window, with everything still filled in
        }
    }
}
