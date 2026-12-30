namespace WwmTool;

// Getting what was found: its pictures and shape, a whole outfit or character, or hiding it
public sealed partial class FindStep {
    HashSet<uint> without;

    // what's drawn now, sampled for a while so nothing that flickers in and out is missed
    async Task<List<HashSet<uint>>> Watch(int ms) {
        var l = new List<HashSet<uint>>();
        main1.Enabled = false;
        try {
            using var busy = Live.Working();
            for (int t = 0; t < ms && Live.Active; t += 150) {
                l.Add(hunter.Meshes(true).Where(m => m.Known).Select(m => m.Ib).ToHashSet());
                Busy("Looking… Stand still.");
                await Task.Delay(150);
            }
        } finally { main1.Enabled = true; }
        return l;
    }

    async Task Outfit() {
        var saw = await Watch(2500);
        if (!Live.Active || fit == 0)
            return;
        if (fit == 1) {
            without = saw.SelectMany(x => x).ToHashSet();
            fit = 2;
            Tick();
            return;
        }
        var got = Grab.OutfitOf(without, saw);
        // a piece may still be loading when the button is pressed: go on looking until nothing more comes
        for (int i = 0; i < 4; i++) {
            saw = saw.TakeLast(10).Concat(await Watch(1000)).ToList();
            if (!Live.Active || fit == 0)
                return;
            var more = Grab.OutfitOf(without, saw).Except(got).ToList();
            if (more.Count == 0 && got.Count > 0)
                break;
            got.AddRange(more);
        }
        if (got.Count == 0)
            throw new UserError("Nothing new showed up. Make sure the outfit is on and your character is in view, then press It's on now again. If you wore the same one before, press Cancel and start over.");
        fit = 0;
        baseline = null;
        order.Clear();
        // the same view as for a whole character. Without it, or when it's closed, there's the list
        if (hunter.CanPeople && await Character(false, got) || !Live.Active)
            return;
        full.Checked = true;
        Fill();
        Mark(got);
        if (hg.SelectedRows.Count > 0)
            hg.FirstDisplayedScrollingRowIndex = hg.SelectedRows.Cast<DataGridViewRow>().Min(r => r.Index);
        justFit = true;
        Tick();
    }

    static string Tidy(string n) {
        n = string.Concat(n.Split(Path.GetInvalidFileNameChars()));
        return IniText.Halves(IniText.Cut(n, 60)).Trim().TrimEnd('.', ' ');
    }

    public string SetDir(List<uint> l, string under = null) {
        var first = s.Label(l[0]);
        return Mods.Unique(Path.Combine(under ?? s.Textures,
            l[0].ToString("x8") + (l.Count > 1 ? " + " + (l.Count - 1) + " more" : first != l[0].ToString("x8") ? " " + Tidy(first) : "")));
    }

    public const int Most = 40;   // at once. More than one character ever has on

    // along: not read, but they get the colour picture of the one that looks the same
    // to: a folder of the person's own, for files to keep. Step 2 works only on what's in Windseal's pictures folder, so this step stays
    async Task Export(List<uint> l, List<uint> along = null, string to = null) {
        if (l.Count == 0)
            throw new UserError("Pick something in the list first.");
        if (l.Count > Most)
            throw new UserError("That's a lot at once. Pick up to " + Most + " things.");
        Live.Found(l);
        var d = SetDir(l, to);
        main1.Enabled = ex.Enabled = false;
        Live.Blink.Clear();
        hunter.Blink(_ => false);
        List<uint> miss = null;
        try {
            using (Live.Working())
                miss = await Live.Grab.ToSet(l, d, Work, k => Busy("Reading its pictures and shape. Keep it on screen…", k, l.Count > 1 ? l.Count : 0));
        } finally {
            main1.Enabled = true;
            if (miss == null || Grab.Empty(d))
                SafeFile.Remove(d);
            Tick();
        }
        if (miss == null)
            return;
        var groups = Grab.Groups(d, l, miss, twins, along ?? new(), Previews.SameLook);
        if (groups.Count > 0) {
            Sets.SaveSame(d, groups.Select(g => g.Select(i => i.ToString("x8")).ToList()).ToList());
            var off = miss.Where(i => groups.Any(g => g.Contains(i))).ToList();
            miss.RemoveAll(off.Contains);
            if (off.Count > 0)
                Warn("Not on screen, so it only gets the colour picture: " + string.Join(", ", off.Select(s.Label)) + ".");
        }
        string bad = null;
        using (Live.Working()) {
            Busy("Getting it ready…");
            await Work(() => Sets.Sort(s, d));   // close and LOD each in a folder, when there are both
            try {
                await Work(() => { Shapes.Write(s, d); Shapes.WriteFar(s, d); });
            } catch (Exception e) { bad = Plain.Words(e); }
        }
        Tick();
        if (bad != null)
            Warn("No shape: " + bad);
        if (miss.Count == l.Count)
            throw new UserError("No pictures were found. Keep it on screen and try again. Some things, like effects, don't have any that can be read.");
        if (miss.Count > 0)
            Warn("No pictures were found for " + string.Join(", ", miss.Select(s.Label)) + ".");
        if (to != null) {
            if (main.Over.Open)   // over the game, a folder window would be in the way
                Say("Exported to " + Path.GetFileName(d) + ".");
            else
                Shell.Open(d);
            return;
        }
        finder = null;
        Live.Blink.Clear();
        hunter.Blink(_ => false);
        hunter.Frozen = false;   // its button is on this step only
        Change.OpenSet(d);
    }

    // hidden until it's shown again here, or the game restarts. No mod is made
    void HideNow(List<uint> l, bool hide) {
        if (l.Count == 0)
            throw new UserError("Pick something in the list first.");
        if (!hunter.Hide(l, hide))
            throw new UserError(hunter.CanHide ? "That's too many hidden at once. Show some again first." : "The game isn't connected any more.");
        if (Live.Active && full.Checked && finder == null)
            Fill();
        Tick();
    }

    // blinks in the game, until something else is or nothing
    public void PointOut(List<uint> l) {
        if (!Live.Active)
            return;
        Live.Blink = l.ToHashSet();
        hunter.Blink(Live.Blink.Contains);
    }

    // what this step had blinking, after something else did
    public void Again() {
        if (!Live.Active)
            return;
        if (finder != null)
            PointOut((finder.Done ? finder.Left : finder.Half).ToList());
        else
            Picked();
    }

    bool AllHidden(List<uint> l) => l.Count > 0 && hunter.Hidden is var h && l.All(h.Contains);

    readonly HashSet<uint> mine = new();   // what your own character had on, so that Grab NPC can leave you out

    // one mesh, or some: a list of what's on screen with the one you click in 3D
    async Task OneMesh() {
        if (!Live.Active)
            return;
        var tmp = Path.Combine(s.Textures, ".meshes");
        if (Directory.Exists(tmp))
            Mods.Delete(tmp);
        List<uint> want;
        string to;
        CharacterWindow.Wish wish;
        Mark(new());
        async Task<(Dictionary<uint, float>, HashSet<uint>)> Around() {
            using var busy = Live.Working();
            Busy("Looking at what's around you…");
            return await Live.Grab.Around(Path.Combine(tmp, "around"), mine);
        }
        int k = 0;
        async Task<Dictionary<uint, (Hiding.Thing, string)>> Read(List<uint> l) {
            using var busy = Live.Working();
            return await Live.Grab.ShapesOf(l, Path.Combine(tmp, (k++).ToString()));
        }
        try {
            var near = await Around();
            Tick();
            if (!Live.Active)
                return;
            using var win = new MeshWindow(new() {
                Now = () => Live.Active ? hunter.Meshes(true) : new(), Picture = Previews.thumbs.GetValueOrDefault, Pictures = l => { if (Live.Active) Previews.Pictures(l); }, Label = s.Label,
                Mod = i => mods.FirstOrDefault(m => m.On && m.Meshes.Contains(i))?.Name, Read = Read,
                Show = PointOut, Hidden = i => hunter.Hidden.Contains(i), HideNow = hunter.CanHide ? (l, on) => Try(() => HideNow(l, on)) : null, Colour = hunter.InColour, Around = Around
            }, near);
            main.Over.Beside(win);
            try {
                if (win.ShowDialog(main.Front) != DialogResult.OK)
                    return;
            } finally { PointOut(new()); }
            wish = win.Want;
            want = win.Picked;
            to = win.To;
        } finally {
            await Live.Grab.Quiet();   // a shape may still be on its way into that folder
            SafeFile.Remove(tmp);
        }
        if (!Live.Active)
            return;
        if (wish == CharacterWindow.Wish.Other)
            full.Checked = true;
        else if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want);
        else
            await Export(want, to: to);
    }

    // only: your outfit, so nothing else you have on is shown. False when nothing came of it: closed, or nobody wears it
    async Task<bool> Character(bool npc, List<uint> only = null) {
        if (!Live.Active)
            return false;
        var tmp = Path.Combine(s.Textures, ".character");
        me.Enabled = grab.Enabled = false;
        CharacterWindow.Wish wish;
        List<uint> want, far;
        string to;
        try {
            (wish, want, far, to) = await Dressed(npc, only, tmp);
        } finally {
            worn = new();
            me.Enabled = grab.Enabled = true;
            SafeFile.Remove(tmp);
            Tick();
        }
        if (wish == CharacterWindow.Wish.Nothing || !Live.Active)
            return false;
        if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want.Concat(far).ToList());
        else
            await Export(want, far, to);
        return true;
    }

    // shows one person after the other until something is picked. Nothing: it was closed, or there was nobody to show
    async Task<(CharacterWindow.Wish wish, List<uint> want, List<uint> far, string to)> Dressed(bool npc, List<uint> only, string tmp) {
        const string nobody = "Nobody found. Stand near them, keep them on screen and try again.";
        List<People.Person> who;
        Task earlier;
        using (Live.Working()) {
            if (Directory.Exists(tmp))
                Mods.Delete(tmp);
            Busy("Looking at who's there…");
            earlier = Previews.Earlier();
            who = await Live.Grab.Who(tmp, !npc);
        }
        if (only != null) {
            who = People.Wearing(who, only) is { } you ? new() { you } : new();
            if (who.Count == 0) {
                Log.Write("nobody seen wears the new things: " + only.Count);
                return default;
            }
        }
        if (only != null && only.Except(who[0].Wears.Select(x => x.Ib)).ToList() is { Count: > 0 } not)
            Log.Write("new on screen, but not worn: " + string.Join(" ", not.Select(x => x.ToString("x8"))));
        if (who.Count == 0)
            throw new UserError(npc ? nobody : "Nobody found. Open your character screen, or stand where you can see yourself, and try again.");
        if (npc)
            who = People.Others(who, mine);
        var dirs = who.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => Path.Combine(tmp, x.i.ToString()));
        for (int k = 0; ; k = (k + 1) % who.Count) {
            var p = who[k];
            var show = only == null ? p.Wears : p.Wears.Where(x => only.Contains(x.Ib)).ToList();
            Grab.Look look = null;
            using (Live.Working()) {
                if (!Directory.Exists(dirs[p])) {
                    Busy("Reading " + show.Count + (show.Count == 1 ? " piece" : " pieces") + ". Keep it on screen…");
                    await Live.Grab.Clothes(show, dirs[p]);
                }
                await Work(() => look = Grab.Dress(p, show, dirs[p]));
                if (!Live.Active)
                    return default;
                if (look.Things.Count > 0 && (!npc || look.Human))
                    await earlier;
            }
            if (look.Things.Count == 0 || npc && !look.Human) {
                who.Remove(p);
                if (who.Count == 0 && only != null)
                    return default;
                if (who.Count == 0)
                    throw new UserError(npc ? nobody : "That character couldn't be read. Stand still, keep it on screen and try again.");
                k--;
                continue;
            }
            worn = p.Wears.Select(x => x.Ib).ToList();
            Tick();   // nothing is read while the window is open
            using var win = new CharacterWindow(look.Things, look.Places, who.Count > 1, x => s.Names.GetValueOrDefault(x.ToString("x8")),
                npc ? "Grab NPC" : only != null ? "Grab my outfit" : "Get my character", x => hunter.Hidden.Contains(x), hunter.CanHide ? (l, hide) => Try(() => HideNow(l, hide)) : null, PointOut, Far, hunter.InColour);
            try {
                main.Over.Beside(win);
                if (win.ShowDialog(main.Front) != DialogResult.OK)
                    return default;
            } finally { PointOut(new()); }
            if (win.Want == CharacterWindow.Wish.Other)
                continue;
            if (!npc) {
                mine.Clear();
                mine.UnionWith(p.Wears.Select(x => x.Ib));
            }
            return (win.Want, win.Picked, win.Along, win.To);
        }
    }

    // whole things, straight from step 1
    async Task HideIt(List<uint> l) {
        if (l.Count == 0)
            throw new UserError("Pick something in the list first.");
        Live.Found(l);
        Hiding.Free(s, l);
        var named = l.Count == 1 && s.Names.TryGetValue(l[0].ToString("x8"), out var n) ? n : l.Count == 1 ? l[0].ToString("x8") : l.Count + " things";
        var a = AskFor(main.Front, "Hide " + named, "Hide it", ("Name for the mod", "Hide " + named, null));
        if (a == null)
            return;
        string got = null;
        await Work(() => got = Hiding.Make(s, a[0], l));
        finder = null;
        Live.Blink.Clear();
        if (Live.Active)
            hunter.Blink(_ => false);
        Mark(new());
        await ModList.Changed();
        Tick();
        Say("Hidden. To get it back, turn off \"" + (got.Length > 30 ? IniText.Cut(got, 29) + "…" : got) + "\".");
    }
}
