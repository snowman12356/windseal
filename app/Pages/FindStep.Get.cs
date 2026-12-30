using System.Numerics;
namespace WwmTool;

// Getting what was found: its pictures and shape, a whole outfit or character, or hiding it
public sealed partial class FindStep {
    HashSet<uint> without;

    // what's drawn now, sampled for a while so nothing that flickers in and out is missed
    async Task<List<HashSet<uint>>> Watch(int ms) {
        var l = new List<HashSet<uint>>();
        Live.Busy = true;
        main1.Enabled = false;
        try {
            for (int t = 0; t < ms && Live.Active; t += 150) {
                l.Add(hunter.Meshes(true).Where(m => m.Known).Select(m => m.Ib).ToHashSet());
                hint.Text = "Looking… stand still";
                await Task.Delay(150);
            }
        } finally { Live.Busy = false; main1.Enabled = true; }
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
        var got = OutfitOf(without, saw);
        if (got.Count == 0)
            throw new Exception("Nothing new showed up. Make sure the outfit is on and your character is in view, then press It's on now again. If you wore the same one before, press Cancel and start over.");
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

    public static List<uint> OutfitOf(HashSet<uint> off, List<HashSet<uint>> on) =>
        on.SelectMany(x => x).GroupBy(x => x).Where(g => !off.Contains(g.Key) && g.Count() * 4 >= on.Count * 3).Select(g => g.Key).ToList();

    static string Tidy(string n) {
        n = string.Concat(n.Split(Path.GetInvalidFileNameChars()));
        return IniText.Halves(IniText.Cut(n, 60)).Trim().TrimEnd('.', ' ');
    }

    public string SetDir(List<uint> l) {
        var first = s.Label(l[0]);
        return Mods.Unique(Path.Combine(s.Textures,
            l[0].ToString("x8") + (l.Count > 1 ? " + " + (l.Count - 1) + " more" : first != l[0].ToString("x8") ? " " + Tidy(first) : "")));
    }

    public const int Most = 40;   // at once. More than one character ever has on

    // along: not read, but they get the colour picture of the one that looks the same
    async Task Export(List<uint> l, List<uint> along = null) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        if (l.Count > Most)
            throw new Exception("That's a lot at once. Pick up to " + Most + " things.");
        Live.Found(l);
        var d = SetDir(l);
        main1.Enabled = ex.Enabled = false;
        Live.Busy = true;
        var miss = new List<uint>();
        Live.Blink.Clear();
        hunter.Blink(_ => false);
        bool whole = false;
        try {
            for (int k = 0; k < l.Count; k++) {
                hint.Text = "Reading pictures" + (l.Count > 1 ? ", " + (k + 1) + " of " + l.Count : "") + ". Keep it on screen…";
                var tmp = Path.Combine(d, ".part");
                await Live.Reading.WaitAsync();
                int n;
                try {
                    n = Live.Active ? await hunter.Export(l[k], tmp) : -1;
                } finally { Live.Reading.Release(); }
                if (!Live.Active)
                    return;
                if (n < 0)
                    throw new Exception("The game stopped answering.");
                if (n == 0 && !File.Exists(Path.Combine(tmp, "mesh.wwmmesh")))
                    miss.Add(l[k]);
                else {
                    var m = l[k].ToString("x8");
                    await Work(() => TextureFile.Convert(tmp, m, d));
                }
                if (n >= 0)
                    Shapes.Keep(d, tmp, l[k].ToString("x8"));
                if (Directory.Exists(tmp))
                    Directory.Delete(tmp, true);
            }
            whole = Live.Active;
        } finally {
            Live.Busy = false;
            main1.Enabled = true;
            bool empty = Directory.Exists(d) && !Directory.EnumerateFiles(d).Any() && !Directory.Exists(Path.Combine(d, "shape"));
            if (!whole || empty)
                SafeFile.Remove(d);
            Tick();
        }
        if (!whole)
            return;
        // a thing that's off screen now can't be read, but goes along with the one that has the same picture
        var groups = new List<List<uint>>();
        foreach (var i in l.Where(i => !miss.Contains(i) && !twins.Contains(i) && File.Exists(Path.Combine(d, i.ToString("x8") + "_t00.png"))))
            if (!groups.Any(g => g.Contains(i)) && l.Where(q => q != i && (twins.Contains(q) || miss.Contains(q))).Concat(along ?? new()).Where(q => Previews.SameLook(i, q)).Distinct().ToList() is { Count: > 0 } go)
                groups.Add(go.Prepend(i).ToList());
        if (groups.Count > 0) {
            Sets.SaveSame(d, groups.Select(g => g.Select(i => i.ToString("x8")).ToList()).ToList());
            var off = miss.Where(i => groups.Any(g => g.Contains(i))).ToList();
            miss.RemoveAll(off.Contains);
            if (off.Count > 0)
                Say("Not on screen, so it only gets the colour picture: " + string.Join(", ", off.Select(s.Label)) + ".");
        }
        try {
            await Work(() => { Shapes.Write(s, d); Shapes.WriteFar(s, d); });
        } catch (Exception e) { Say("No shape: " + Plain.Words(e)); }
        if (miss.Count == l.Count)
            throw new Exception("No pictures were found. Keep it on screen and try again. Some things, like effects, don't have any that can be read.");
        if (miss.Count > 0)
            Say("No pictures were found for " + string.Join(", ", miss.Select(s.Label)) + ".");
        finder = null;
        Live.Blink.Clear();
        hunter.Blink(_ => false);
        hunter.Frozen = false;   // its button is on this step only
        Change.OpenSet(d);
    }

    // hidden until it's shown again here, or the game restarts. No mod is made
    void HideNow(List<uint> l, bool hide) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        if (!hunter.Hide(l, hide))
            throw new Exception(hunter.CanHide ? "That's too many hidden at once. Show some again first." : "The game isn't connected any more.");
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

    async Task<int> Ask(uint what, string dir) {
        await Live.Reading.WaitAsync();
        try {
            return Live.Active ? await hunter.Export(what, dir) : -1;
        } finally { Live.Reading.Release(); }
    }

    // the shapes of these, all at once, each with one small picture. What isn't drawn right now is left out
    async Task<Dictionary<uint, (Hiding.Thing, string)>> Shapes_(List<uint> l, string dir) {
        var r = new Dictionary<uint, (Hiding.Thing, string)>();
        Live.Busy = true;
        try {
            hunter.Together(l.ToHashSet());
            try {
                if (await Ask(Hunter.Many, dir) < 0)
                    return r;
            } finally { hunter.Together(new()); }
            await Task.Run(() => {
                foreach (var i in l)
                    try {
                        var f = Path.Combine(dir, i.ToString("x8"));
                        if (!File.Exists(f + ".wwmmesh"))
                            continue;
                        var m = GameMesh.Load(f + ".wwmmesh", i.ToString("x8"));
                        if (!File.Exists(f + ".png") && File.Exists(f + ".wwmtex"))
                            using (var b = TextureFile.Small(f + ".wwmtex"))
                                b?.Save(f + ".png");
                        r[i] = (Hiding.Split(m), File.Exists(f + ".png") ? f + ".png" : null);
                    } catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("Left out a shape that can't be read, " + i.ToString("x8"), e); }
            });
        } finally { Live.Busy = false; }
        return r;
    }

    // one mesh, or some: a list of what's on screen with the one you click in 3D
    async Task OneMesh() {
        if (!Live.Active)
            return;
        var tmp = Path.Combine(s.Textures, ".meshes");
        if (Directory.Exists(tmp))
            Mods.Delete(tmp);
        List<uint> want;
        CharacterWindow.Wish wish;
        Mark(new());
        hint.Text = "Looking at what's around you…";
        async Task<(Dictionary<uint, float>, HashSet<uint>)> Around() {
            var dir = Path.Combine(tmp, "around");
            Live.Busy = true;
            try {
                if (await Ask(Hunter.Who, dir) < 0)
                    return (new(), new());
                var r = await Task.Run(() => People.Around(People.Read(Path.Combine(dir, "who.bin")), mine));
                Log.Write("what's around: " + r.far.Count + " meshes have a place, the nearest at " + (r.far.Count == 0 ? "?" : r.far.Values.Min().ToString("0.0")) + " m");
                return r;
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                Log.Error("Couldn't read what's around", e);
                return (new(), new());
            } finally { Live.Busy = false; }
        }
        try {
            int k = 0;
            var near = await Around();
            if (!Live.Active)
                return;
            using var win = new MeshWindow(new() {
                Now = () => Live.Active ? hunter.Meshes(true) : new(), Picture = Previews.thumbs.GetValueOrDefault, Pictures = l => { if (Live.Active) Previews.Pictures(l); }, Label = s.Label,
                Mod = i => mods.FirstOrDefault(m => m.On && m.Meshes.Contains(i))?.Name, Read = l => Shapes_(l, Path.Combine(tmp, (k++).ToString())),
                Show = PointOut, Hidden = i => hunter.Hidden.Contains(i), HideNow = hunter.CanHide ? (l, on) => Try(() => HideNow(l, on)) : null, Colour = hunter.InColour, Around = Around
            }, near);
            main.Over.Beside(win);
            try {
                if (win.ShowDialog(main.Front) != DialogResult.OK)
                    return;
            } finally { PointOut(new()); }
            wish = win.Want;
            want = win.Picked;
        } finally {
            await Live.Reading.WaitAsync();   // a shape may still be on its way into that folder
            Live.Reading.Release();
            SafeFile.Remove(tmp);
        }
        if (!Live.Active)
            return;
        if (wish == CharacterWindow.Wish.Other)
            full.Checked = true;
        else if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want);
        else
            await Export(want);
    }

    // only: your outfit, so nothing else you have on is shown. False when nothing came of it: closed, or nobody wears it
    async Task<bool> Character(bool npc, List<uint> only = null) {
        if (!Live.Active)
            return false;
        var tmp = Path.Combine(s.Textures, ".character");
        Live.Busy = true;
        me.Enabled = grab.Enabled = false;
        List<uint> want = null, far = null;
        var wish = CharacterWindow.Wish.Nothing;
        try {
            if (Directory.Exists(tmp))
                Mods.Delete(tmp);
            hint.Text = "Looking at who's there…";
            var earlier = Previews.Earlier();
            if (await Ask(Hunter.Who, tmp) < 0)
                throw new Exception("The game stopped answering.");
            var who = await Task.Run(() => People.Sort(People.Read(Path.Combine(tmp, "who.bin"))));
            if (only != null) {
                who = People.Wearing(who, only) is { } you ? new() { you } : new();
                if (who.Count == 0) {
                    Log.Write("nobody seen wears the new things: " + only.Count);
                    return false;
                }
            }
            if (who.Count == 0)
                throw new Exception(npc ? "Nobody found. Stand near them, keep them on screen and try again."
                    : "Nobody found. Open your character screen, or stand where you can see yourself, and try again.");
            if (npc)
                who = People.Others(who, mine);
            var dirs = who.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => Path.Combine(tmp, x.i.ToString()));
            for (int k = 0; wish is CharacterWindow.Wish.Nothing or CharacterWindow.Wish.Other; k = (k + 1) % who.Count) {
                var p = who[k];
                var dir = dirs[p];
                var show = only == null ? p.Wears : p.Wears.Where(x => only.Contains(x.Ib)).ToList();
                Live.Busy = true;
                if (!Directory.Exists(dir)) {
                    hint.Text = "Reading " + show.Count + (show.Count == 1 ? " piece" : " pieces") + ". Keep it on screen…";
                    hunter.Together(show.Select(x => x.Ib).ToHashSet());
                    try {
                        if (await Ask(Hunter.Many, dir) < 0)
                            throw new Exception("The game stopped answering.");
                    } finally { hunter.Together(new()); }
                }
                var things = new List<(Hiding.Thing, string)>();
                var at = new List<(Matrix4x4 at, Vector3 mid)>();
                var boxes = new List<(Vector3 lo, Vector3 hi)>();
                await Work(() => {
                    foreach (var w in show)
                        try {
                            var f = Path.Combine(dir, w.Ib.ToString("x8"));
                            if (!File.Exists(f + ".wwmmesh"))
                                continue;
                            var m = GameMesh.Load(f + ".wwmmesh", w.Ib.ToString("x8"));
                            if (!File.Exists(f + ".png") && File.Exists(f + ".wwmtex"))
                                using (var b = TextureFile.Small(f + ".wwmtex"))
                                    b?.Save(f + ".png");
                            var box = Box(m);
                            things.Add((Hiding.Split(m), File.Exists(f + ".png") ? f + ".png" : null));
                            at.Add((w.At, (box.lo + box.hi) / 2));
                            boxes.Add(box);
                        } catch (Exception e) when (e is not OutOfMemoryException) { Log.Error("Left out a piece that can't be read, " + w.Ib.ToString("x8"), e); }
                });
                if (!Live.Active)
                    return false;
                var places = People.Places(p.Spot, at);
                if (things.Count == 0 || npc && !Human()) {
                    who.Remove(p);
                    if (who.Count == 0 && only != null)
                        return false;
                    if (who.Count == 0)
                        throw new Exception(npc ? "Nobody found. Stand near them, keep them on screen and try again."
                            : "That character couldn't be read. Stand still, keep it on screen and try again.");
                    k--;
                    continue;
                }
                bool Human() {   // by the body alone: a long spear says nothing
                    var body = Enumerable.Range(0, places.Count).Where(i => places[i].IsIdentity).ToList();
                    if (body.Count == 0)
                        return true;
                    var size = body.Select(i => boxes[i].hi).Aggregate(Vector3.Max) - body.Select(i => boxes[i].lo).Aggregate(Vector3.Min);
                    return People.Human(size, new Vector3(at[body[0]].at.M21, at[body[0]].at.M22, at[body[0]].at.M23).Length());
                }
                await earlier;
                worn = p.Wears.Select(x => x.Ib).ToList();
                Live.Busy = false;
                using var win = new CharacterWindow(things, places, who.Count > 1, x => s.Names.GetValueOrDefault(x.ToString("x8")),
                    npc ? "Grab NPC" : only != null ? "Grab my outfit" : "Get my character", x => hunter.Hidden.Contains(x), hunter.CanHide ? (l, hide) => Try(() => HideNow(l, hide)) : null, PointOut, Far, hunter.InColour);
                try {
                    main.Over.Beside(win);
                    if (win.ShowDialog(main.Front) != DialogResult.OK)
                        return false;
                } finally { PointOut(new()); }
                wish = win.Want;
                want = win.Picked;
                far = win.Along;
                if (!npc && wish != CharacterWindow.Wish.Other) {
                    mine.Clear();
                    mine.UnionWith(p.Wears.Select(x => x.Ib));
                }
            }
        } finally {
            Live.Busy = false;
            worn = new();
            me.Enabled = grab.Enabled = true;
            SafeFile.Remove(tmp);
            Tick();
        }
        if (!Live.Active)
            return false;
        if (wish == CharacterWindow.Wish.Hide)
            await HideIt(want.Concat(far).ToList());
        else
            await Export(want, far);
        return true;
    }

    static (Vector3 lo, Vector3 hi) Box(GameMesh m) {
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var i in m.Index.Distinct())
            if (i < m.Count && m.Pos((int)i) is var p && float.IsFinite(p.LengthSquared())) {
                lo = Vector3.Min(lo, p);
                hi = Vector3.Max(hi, p);
            }
        return lo.X <= hi.X ? (lo, hi) : default;
    }

    // whole things, straight from step 1
    async Task HideIt(List<uint> l) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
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
