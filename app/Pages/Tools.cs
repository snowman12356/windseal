using System.Text.RegularExpressions;
namespace WwmTool;

public partial class MainForm {
    // one folder or program. Clear is there only when it isn't on its default
    record Place(string Name, string Where, string About, Func<Task> Change, Action Clear = null);
    readonly List<(ToolCard card, AntdUI.Button reset)> places = new();

    ToolCard loaderCard;

    Control ToolsPage() {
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
        ToolCard Do(string name, string art, string line, Func<Task> act) => new(name, art, line, () => TryAsync(act));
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
            Do("New empty mod…", "new", "A blank mod to fill in", NewEmpty), loaderCard = Do("Loader log", "log", "From the last time you played", LoaderLog),
            Do("PNG → DDS…", "todds", "Pictures for a mod", ToDds), Do("DDS → PNG…", "topng", "Pictures you can edit", ToPng),
                Do("When you play…", "play", "ReShade, DLLs, commands", WhenPlaying));
        // in the same order as Places()
        Part(new("Folders and programs", "Click one to change it"), Spot("Mods", "mods"), Spot("Pictures", "pictures"), Spot("Library", "library"),
            Spot("Backups", "backups"), Spot("Removed mods", "removed"), Spot("Game", "game"), Spot("Paint program", "paint"), Spot("Blender", "blender"));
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
        links.Controls.Add(Link("Licence and credits…", () => Try(() => { using var w = new LegalWindow(); w.ShowDialog(this); })));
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

    void LoadFolders() {
        var v = Game.LoaderVersion(s.Win64r);
        loaderCredit.Text = LoaderCredit(v);
        loaderCard.Line = v == "" ? "From the last time you played" : "Version " + v + ", from your last game";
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
            return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
        }
        // the ones on this PC to choose from, and picking wwm.exe by hand
        void PickGame() {
            const string hand = "Pick it myself…";
            var l = Versions.All();
            var other = l.Where(p => !p.Folder.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase)).ToList();
            string w = null;
            if (other.Count > 0) {
                var a = AskFor(this, "Which game?", "Use this one", ("", Versions.Label(other[0]), l.Select(Versions.Label).Append(hand).ToArray()));
                if (a == null)
                    return;
                w = l.FirstOrDefault(p => Versions.Label(p) == a[0])?.Folder;
                if (w == null && a[0] != hand)
                    throw new Exception("Pick one from the list.");
            }
            w ??= Exe("Find wwm.exe in Engine\\Binaries\\Win64r", "wwm.exe") is { } f ? Path.GetDirectoryName(f) : null;
            if (w != null && !w.Equals(s.Win64r, StringComparison.OrdinalIgnoreCase))
                UseGame(w);
        }
        string Exe(string t, string filter) {
            using var d = new OpenFileDialog { Filter = filter + "|" + filter, Title = t };
            return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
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
            if (d.StartsWith(s.ModsDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || d.Equals(s.ModsDir, StringComparison.OrdinalIgnoreCase))
                throw new Exception("Pick a folder outside the mods folder, or the game would try to load what's in it.");
            put(d);
            s.Save();
        });
        Task Program(string t, string filter, Action<string> put) => Now(() => {
            if (Exe(t, filter) is not { } f)
                return;
            put(f);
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
        };
    }

    async Task NewEmpty() {
        var a = AskFor(this, "New empty mod", "Create", ("Name", "", null), ("Group (optional)", "", Mods.Groups(s).ToArray()), ("Mesh ID (optional)", "", null));
        if (a == null)
            return;
        if (a[2] != "" && !Regex.IsMatch(a[2], "^[0-9a-fA-F]{8}$"))
            throw new Exception("A mesh ID is 8 characters, 0-9 and a-f.");
        var d = Mods.Blank(s, a[0], a[1], a[2].ToLowerInvariant());
        Go("My mods");
        LoadMods(d);
        Edit(mods.First(x => x.Dir.Equals(d, StringComparison.OrdinalIgnoreCase)));
        await Task.CompletedTask;
    }

    async Task ToDds() {
        using var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.bmp", Multiselect = true };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        await Work(() => {
            if (d.FileNames.All(f => f.EndsWith("_alpha.png")))
                throw new Exception("An _alpha picture is the see-through part of another one. Pick the main picture, and this is used with it.");
            foreach (var f in d.FileNames) {
                if (f.EndsWith("_alpha.png"))
                    continue;
                var o = Path.ChangeExtension(f, ".dds");
                if (File.Exists(o))
                    throw new Exception(Path.GetFileName(o) + " already exists. Move it away first.");
                var al = Path.ChangeExtension(f, null) + "_alpha.png";
                TextureFile.ToDds(f, File.Exists(al) ? al : null, false, o, true);
            }
        });
        Say("Done");
    }

    async Task ToPng() {
        using var d = new OpenFileDialog { Filter = "DDS|*.dds", Multiselect = true };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        await Work(() => {
            foreach (var f in d.FileNames) {
                var o = Path.ChangeExtension(f, ".png");
                if (File.Exists(o))
                    throw new Exception(Path.GetFileName(o) + " already exists. Move it away first.");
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

    Task LoaderLog() {
        var log = Game.LoaderLog(s.Win64r);
        if (!File.Exists(log))
            throw new Exception("There's no loader log yet. It's written when you play with mods.");
        Shell.Open(log);
        return Task.CompletedTask;
    }
}
