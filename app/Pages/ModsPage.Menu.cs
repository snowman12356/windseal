using System.Text.RegularExpressions;
namespace WwmTool;

public sealed partial class ModsPage {
    Task Flip() => Switch(mg.CurrentRow?.Tag as Mod ?? throw new UserError("Pick a mod in the list first."));

    readonly SemaphoreSlim switches = new(1);

    // Clicks that come while this is at work count too, on this mod or another: they're done one after the other. So each looks up again what the
    // mod is by then
    public async Task Switch(Mod m) {
        using var busy = main.Hold();   // from the first click to the last
        await switches.WaitAsync();
        try {
            bool live = hunter is { CanReload: true };
            string dir = null;
            try {
                await Quick(() => {
                    var l = Mods.List(s);
                    var now = l.FirstOrDefault(x => x.Dir.Equals(m.Dir, StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault(x => Order.Key(x).Equals(Order.Key(m), StringComparison.OrdinalIgnoreCase))
                        ?? throw new UserError("\"" + m.Name + "\" isn't there any more.");
                    if (!now.On) {
                        Mods.Ready();
                        IniText.Fix(now);
                    }
                    dir = Mods.Set(s, now, !now.On);
                    if (live)
                        Mods.Fix(s);
                    Order.Apply(s);
                });
            } finally {
                while (mg.Dragging)   // the list is made anew
                    await Task.Delay(30);
                LoadMods(dir);
            }
            if (live)
                await Tell();
        } finally { switches.Release(); }
    }

    async Task RenameMod() {
        var m = Sel();
        var a = AskFor(main, "Rename " + m.Name, "Rename", ("", m.Name, null));
        if (a == null || a[0] == m.Name)
            return;
        await Alter(() => Mods.Move(s, m, m.Group, a[0], m.On));
    }

    async Task AddKeyTo() {
        var m = Sel();
        var a = AskFor(main, "On/off key for " + m.Name, "Add it", ("F1 to F12, a letter or a number", "F6", null));
        if (a == null)
            return;
        await Alter(() => { Mods.AddKey(s, m, a[0].ToUpperInvariant()); return null; });
    }

    async Task ShowClashes(Mod m) {
        if (!clashes.TryGetValue(m.Dir, out var l)) {
            Say(m.On ? m.Name + " has no conflicts." : m.Name + " is off.");
            return;
        }
        Func<Task> then;
        using (var w = new ConflictWindow(m, l, mods,
            (who, p) => Try(() => { using var ed = new IniEditor(s, who, Reload); ed.GoTo(p.File, p.Line); ed.ShowDialog(main); }),
            (winner, over) => Reorder(winner, mods.FindIndex(x => x.Dir == over.Dir)), x => Alter(() => Mods.Set(s, x, false)))) {
            w.ShowDialog(main);
            then = w.Chosen;
        }
        if (then != null)
            await then();
        else
            LoadMods();
    }

    public void Edit(Mod m) {
        using var w = new IniEditor(s, m, Reload);
        w.ShowDialog(main);
        LoadMods();
    }

    async Task FixId() {
        var m = Sel();
        if (m.Meshes.Count == 0)
            throw new UserError("This mod doesn't change any mesh.");
        if (Live.Active)
            Live.Found(Find.Chosen());
        var seen = Live.Active ? hunter.Meshes(false).Select(x => x.Ib).ToHashSet() : null;
        var ids = m.Meshes.Distinct().ToList();
        bool Drawn(uint x) => seen != null && seen.Contains(x);
        var olds = ids.OrderBy(Drawn)
            .Select(x => x.ToString("x8") + (seen == null ? "" : seen.Contains(x) ? "   (in the game)" : "   (not seen)")).ToArray();
        var news = Live.found.Except(ids).Take(20).Select(x => x.ToString("x8") + (s.Names.TryGetValue(x.ToString("x8"), out var n) ? "   " + n : "")).ToArray();
        var a = AskFor(main, "Fix a mesh ID in " + m.Name, "Replace it", ("Old ID", olds[0], olds),
            (news.Length == 0 ? "New ID (find it in Make a mod first, or type it)"
                : "New ID (what you found last is at the top)", news.FirstOrDefault() ?? "", news.Length == 0 ? null : news),
            ("Where", Drawn(ids.OrderBy(Drawn).First()) ? MeshIds.OneMod : MeshIds.AllMods, new[] { MeshIds.AllMods, MeshIds.OneMod }));
        if (a == null)
            return;
        if (Id(a[0]) is not { } o || Id(a[1]) is not { } to)
            throw new UserError("An ID is 8 characters, 0-9 and a-f.");
        if (a[2] == MeshIds.AllMods && o != 0) {
            if (Drawn(o) && !Ask("The game still draws " + s.Label(o) + ", so its ID hasn't changed. Change it in all mods anyway?"))
                return;
            await Alter(() => { MeshIds.Change(s, o, to); return null; });
            var now = MeshIds.Read(s);
            var own = mods.Where(x => x.Meshes.Contains(to) && MeshIds.OwnShape(x, now, to)).Select(x => x.Name).ToList();
            Say("Changed in all mods. To undo it: More, Changed mesh IDs."
                + (own.Count > 0 ? "\n\nMade for the old shape, so check in the game if it still looks right: " + string.Join(", ", own.Take(8)) : ""));
            return;
        }
        int c = 0;
        await Alter(() => { c = Mods.SwapId(m, o, to, MeshIds.Read(s)); return null; });
        if (c == 0)
            Warn("That ID isn't in the mod.");
        else
            Say("Changed in " + c + " place" + (c == 1 ? "" : "s") + ". To undo it: Edit .ini, Last version.");
        static uint? Id(string t) => Regex.Match(t, @"^([0-9a-fA-F]{8})(\s|$)") is { Success: true } r ? Convert.ToUInt32(r.Groups[1].Value, 16) : null;
    }

    async Task ShowIds() {
        bool changed;
        using (var w = new MeshIdWindow(s)) {
            w.ShowDialog(main);
            changed = w.Changed;
        }
        if (changed)
            await Changed();
    }

    // what you can do with one mod, most used first. The right mouse button and the More button both open it
    ContextMenuStrip ModMenu() {
        int px = LogicalToDeviceUnits(18);
        var m = new ContextMenuStrip {
            Renderer = new InkMenu(), ShowImageMargin = true, ImageScalingSize = new(px, px), BackColor = Ui.Card, ForeColor = Ui.Fg,
            Font = new Font("Segoe UI", 10.5f), Padding = new(4, 6, 4, 6)
        };
        ToolStripMenuItem Item(ToolStripItemCollection to, string icon, string text, Func<Task> act, string keys = null, string name = null) {
            var i = new ToolStripMenuItem(text) {
                Image = icon == null ? InkMenu.Swords(px) : InkMenu.Icon(icon, px, name == "remove" ? Ui.Bad : Ui.Hot),
                Padding = new(0, LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(4)), ShortcutKeyDisplayString = keys, Name = name ?? ""
            };
            if (act != null)
                i.Click += (_, _) => TryAsync(act, "menu: " + text);
            to.Add(i);
            return i;
        }
        void Bar(ToolStripItemCollection to) => to.Add(new ToolStripSeparator());
        var title = new ToolStripMenuItem("") {
            Name = "title", Enabled = false, Font = new Font(Ui.Serif, 13f),
            Padding = new(0, LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(2))
        };
        m.Items.Add(title);
        Bar(m.Items);

        var flip = Item(m.Items, "\uE7E8", "Turn on or off", Flip);
        Item(m.Items, "\uE8AC", "Rename…", RenameMod, "F2");
        var presets = Item(m.Items, "\uE9E9", "Presets…", () => Now(OpenPresets));
        Item(m.Items, "\uE765", "Keys", () => Now(() => { Sel(); ShowKeys(true); }));
        Bar(m.Items);
        var clash = Item(m.Items, null, "Show conflicts", () => ShowClashes(Sel()));
        var up = Item(m.Items, "\uE74A", "Move up", () => Step1(-1), "Alt+Up");
        var down = Item(m.Items, "\uE74B", "Move down", () => Step1(1), "Alt+Down");
        Item(m.Items, "\uE8F4", "Group…", PutInGroup);
        Bar(m.Items);
        Item(m.Items, "\uEB9F", "Edit pictures", EditPictures);
        Item(m.Items, "\uE8A5", "Edit .ini", () => Now(() => Edit(Sel())));
        Item(m.Items, "\uE838", "Open folder", () => Now(() => Shell.Open(Sel().Dir)));
        var more = Item(m.Items, "\uE712", "More", null);
        var d = more.DropDown;
        d.Renderer = m.Renderer;
        d.BackColor = Ui.Card;
        d.Font = m.Font;
        ((ToolStripDropDownMenu)d).ImageScalingSize = m.ImageScalingSize;
        d.Padding = m.Padding;
        Item(more.DropDownItems, "\uE710", "Add an on/off key…", AddKeyTo);
        Item(more.DropDownItems, "\uE73E", "Check for mistakes", () => Now(CheckOne));
        Item(more.DropDownItems, "\uE8C8", "Make a copy…", CopyMod);
        Item(more.DropDownItems, "\uE72D", "Pack to share…", PackMod);
        Item(more.DropDownItems, "\uE90F", "Fix its mesh ID…", FixId);
        Item(more.DropDownItems, "\uE81C", "Changed mesh IDs…", ShowIds);
        Bar(m.Items);
        Item(m.Items, "\uE74D", "Remove", RemoveMod, null, "remove");

        m.Opening += (_, e) => {
            if (m.SourceControl == mg && missed) {
                missed = false;
                e.Cancel = true;
                return;
            }
            var x = mg.CurrentRow?.Tag as Mod;
            int at = x == null ? -1 : mods.IndexOf(x);
            title.Text = x == null ? "No mod selected" : x.Name.Length > 34 ? IniText.Cut(x.Name, 33) + "…" : x.Name;
            foreach (var i in m.Items.OfType<ToolStripMenuItem>())
                if (i != title)
                    i.Enabled = x != null;
            if (x == null)
                return;
            flip.Text = x.On ? "Turn off" : "Turn on";
            up.Enabled = at > 0;
            down.Enabled = at >= 0 && at < mods.Count - 1;
            var with = clashes.TryGetValue(x.Dir, out var c) ? c.Select(q => q.Other.Name).Distinct().ToList() : null;
            clash.Enabled = with != null;
            clash.Text = with == null ? "No conflicts" : with.Count == 1 && with[0].Length < 24 ? "Conflicts with " + with[0]
                : "Conflicts with " + with.Count + (with.Count == 1 ? " mod" : " mods");
            try {
                presets.Enabled = Presets.Read(s, x).Count > 0;
            } catch (Exception q) when (q is IOException or UnauthorizedAccessException) { presets.Enabled = false; }
        };
        return m;
    }

    bool missed;   // the last right click wasn't on a mod

    void OpenPresets() {
        using var w = new PresetWindow(s, Sel(), Reload);
        w.ShowDialog(main);
    }

    async Task EditPictures() {
        var m = Sel();
        string d = null;
        var left = new List<string>();
        await Work(() => d = ModMaker.OpenMod(s, m, left));
        Change.OpenSet(d);
        if (left.Count > 0)
            Warn("Can't be read:\n" + string.Join("\n", left.Take(12)));
    }

    void CheckOne() {
        var m = Sel();
        var r = Mods.Check(s, m);
        Say(r.Count == 0 ? "No mistakes found" : m.Name + ":\n\n• " + string.Join("\n• ", r.Take(25)));
    }

    async Task PutInGroup() {
        var m = Sel();
        var a = AskFor(main, "Group for " + m.Name, "Move it", ("", m.Group, Mods.Groups(s).ToArray()));
        if (a == null)
            return;
        await Alter(() => Mods.Move(s, m, a[0], m.Name, m.On));
    }

    async Task CopyMod() {
        var m = Sel();
        var a = AskFor(main, "Copy " + m.Name, "Copy", ("", m.Name + " copy", null));
        if (a == null)
            return;
        await Work(() => Mods.Duplicate(s, m, a[0]));
        LoadMods();
    }

    async Task PackMod() {
        if (await Pack(Sel()))
            Say("Packed");
    }

    public async Task<bool> Pack(Mod m) {
        using var d = new SaveFileDialog { FileName = m.Name + ".zip", Filter = "Zip|*.zip" };
        if (d.ShowDialog(main) != DialogResult.OK)
            return false;
        await Work(() => Mods.Pack(s, m, d.FileName));
        return true;
    }

    async Task RemoveMod() {
        var m = Sel();
        if (!Ask("Remove \"" + m.Name + "\"?"))
            return;
        await Alter(() => { Mods.Remove(s, m); return null; });
    }
}
