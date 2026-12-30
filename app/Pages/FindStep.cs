using Button = AntdUI.Button;
using CheckBox = AntdUI.Checkbox;
namespace WwmTool;

// Step 1: find something in the running game
public sealed partial class FindStep : Part {
    public FindStep(MainForm m) : base(m) { }

    // Esc goes one thing back; false when there's nothing to go back from
    public bool Back() {
        if (!Live.Active || Live.Busy || finder != null)
            return false;
        if (fit > 0) {
            fit = 0;
            Tick();
            return true;
        }
        if (Chosen().Count == 0)
            return false;
        Mark(new());
        return true;
    }

    // in the overlay there's no room for what's beside the list
    bool slim;

    public void Slim(bool on) {
        slim = on;
        hg.Columns[3].Visible = !on;
        ask.Padding = new(0, LogicalToDeviceUnits(on ? 4 : 30), 0, LogicalToDeviceUnits(8));
        // there it is a slim list, one thing under the other
        acts.FlowDirection = on ? FlowDirection.TopDown : FlowDirection.LeftToRight;
        acts.WrapContents = !on;
        foreach (InkButton b in row) {
            b.As = on ? InkButton.Shape.Row : InkButton.Shape.Frame;
            SizeOne(b);
        }
    }

    FlowLayoutPanel acts;

    void SizeOne(Control b) {
        int U(int n) => LogicalToDeviceUnits(n);
        b.Margin = slim ? new(0, 0, 0, U(1)) : new(0, 0, U(10), U(8));
        b.Size = slim ? new(Math.Max(U(120), acts.ClientSize.Width), U(42))
            : new(Math.Max(U(130), TextRenderer.MeasureText(b.Text, b.Font).Width + U(44)), U(46));
        if (slim)
            b.Height = U(38);
    }

    // Windows shuffles what's in a row when it moves to another window
    Control[] row, row2;

    public void InOrder() {
        foreach (var r in new[] { row, row2 }) {
            foreach (var c in r)
                _ = c.Handle;   // also the ones that aren't shown yet: it's then that they get shuffled
            for (int i = 0; i < r.Length; i++)
                r[i].Parent.Controls.SetChildIndex(r[i], i);
        }
    }

    HashSet<uint> baseline;
    Finder finder;
    readonly Label ask = Ui.Txt("", false, 14f, true), hint = Ui.Txt("", true, 10f);
    readonly WaitBar busy = new() { Below = 14 };

    // what it's reading from the game right now, where it can't be missed. Buttons takes it away once that's over
    void Busy(string what, int at = 0, int of = 0) {
        busy.Say(what, at, of);
        hint.Text = what;
        hint.Visible = false;
    }

    public int fit;
    Button wear, main1, yes, no, stop1, onlyNew, bl, name, copy, ex, hideGot, hideSel, nowGot, nowSel, showAll, freeze, me, grab, mesh, every, clear, same;
    FlowLayoutPanel adv;
    readonly Label overlayTip = new() { AutoSize = true, ForeColor = Ui.Hot, Font = new Font("Segoe UI Semibold", 11.5f) };   // that there's an overlay
    public readonly CheckBox full = new();   // on while the list of meshes is open. Not on the page itself
    public readonly CheckBox flash = Ui.Chk("Show what I select", true), now = Ui.Chk("On screen now", true);
    readonly CheckBox more = Ui.Chk("More options");

    public Panel View() {
        ask.Padding = new(0, LogicalToDeviceUnits(30), 0, LogicalToDeviceUnits(8));
        hint.Padding = new(0, 0, 0, LogicalToDeviceUnits(16));
        // an empty line takes no room; words put there later, such as how far a grab is, bring it back
        hint.TextChanged += (_, _) => hint.Visible = hint.Text != "" && !busy.On;
        main1 = Ui.InkBtn("Start", (_, _) => TryAsync(Main1), true);
        yes = Ui.InkBtn("Yes, it's blinking", (_, _) => { finder.Answer(true); StepOn(); }, true);
        no = Ui.InkBtn("No", (_, _) => { finder.Answer(false); StepOn(); });
        stop1 = Ui.InkBtn("Cancel", (_, _) => { if (fit > 0 && !Live.Busy) { fit = 0; Tick(); } else StopHunt(); });
        wear = Ui.InkBtn("Grab my outfit", (_, _) => { fit = 1; Mark(new()); Tick(); }, true);
        full.CheckedChanged += (_, _) => Tick();
        mesh = Ui.InkBtn("Grab mesh", (_, _) => TryAsync(OneMesh));
        every = Ui.InkBtn("All meshes", (_, _) => { Mark(new()); full.Checked = !full.Checked; });
        now.CheckedChanged += (_, _) => { order.Clear(); Tick(); };
        flash.CheckedChanged += (_, _) => Picked();
        hg.MultiSelect = true;
        hg.RowTemplate.Height = 50;
        var ic = new DataGridViewImageColumn {
            HeaderText = "", FillWeight = 12, ImageLayout = DataGridViewImageCellLayout.Zoom,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        ic.DefaultCellStyle.NullValue = none;
        ic.DefaultCellStyle.Padding = new(3);
        hg.Columns.Insert(0, ic);
        hg.DefaultCellStyle.SelectionBackColor = Color.FromArgb(120, 92, 30);
        hg.SelectionChanged += (_, _) => { if (!filling) Picked(); };
        onlyNew = Ui.InkBtn("", (_, _) => { baseline = baseline == null ? hunter.Meshes(false).Select(m => m.Ib).ToHashSet() : null; order.Clear(); Tick(); });
        bl = Ui.InkBtn("Sort again", (_, _) => { var k = Chosen(); order.Clear(); Fill(); Mark(k); });
        name = Ui.InkBtn("Name it…",
            (_, _) => Try(() => { var l = Chosen(); if (l.Count != 1) throw new UserError("Pick one thing to name."); if (!NameThing(l[0].ToString("x8"))) return; Tick(); Side(); }));
        copy = Ui.InkBtn("Copy ID",
            (_, _) => Try(() => {
                var l = Chosen();
                if (l.Count == 0)
                    throw new UserError("Pick something in the list first.");
                Clipboard.SetText(string.Join(" ", l.Select(x => x.ToString("x8"))));
                Live.Found(l);
            }));
        ex = Ui.InkBtn("Get their pictures  →", (_, _) => TryAsync(() => Export(Chosen())), true);
        same = Ui.InkBtn("Add same picture", (_, _) => AddSame());
        clear = Ui.InkBtn("Deselect all", (_, _) => Mark(new()));
        hideGot = Ui.InkBtn("Hide it", (_, _) => TryAsync(() => HideIt(new() { finder.Left[0] })));
        hideSel = Ui.InkBtn("Hide it", (_, _) => TryAsync(() => HideIt(Chosen())));
        nowGot = Ui.InkBtn("Hide for now", (_, _) => Try(() => { var l = new List<uint> { finder.Left[0] }; HideNow(l, !AllHidden(l)); }));
        nowSel = Ui.InkBtn("Hide for now", (_, _) => Try(() => { var l = Chosen(); HideNow(l, !AllHidden(l)); }));
        showAll = Ui.InkBtn("Show all hidden", (_, _) => Try(() => HideNow(hunter.Hidden, false)));
        freeze = Ui.InkBtn("Freeze frame", (_, _) => Try(() => { hunter.Frozen = !hunter.Frozen; Tick(); }));
        adv = Ui.Bar(ex, same, hideSel, nowSel, clear, name, copy, flash, onlyNew, now, bl, more);
        more.CheckedChanged += (_, _) => Buttons();
        var both = new Panel();
        both.Controls.Add(hg);
        both.Controls.Add(side);
        side.Width = LogicalToDeviceUnits(262);
        acts = Ui.Bar(me = Ui.InkBtn("Get my character", (_, _) => TryAsync(() => Character(false)), true),
            grab = Ui.InkBtn("Grab NPC", (_, _) => TryAsync(() => Character(true))), wear, mesh, every, main1, hideGot, nowGot, yes, no, freeze, showAll, stop1);
        // the buttons of this row are all one height, and as wide as their words need
        foreach (var b in new[] { me, grab, wear, mesh, every, main1, hideGot, nowGot, yes, no, freeze, showAll, stop1 }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.TextChanged += (_, _) => SizeOne(b);
            SizeOne(b);
        }
        acts.SizeChanged += (_, _) => {
            if (slim)
                foreach (var b in row)
                    SizeOne(b);
        };
        acts.Padding = new(0, 0, 0, LogicalToDeviceUnits(14));
        row = acts.Controls.Cast<Control>().ToArray();
        row2 = adv.Controls.Cast<Control>().ToArray();
        overlayTip.Padding = new(LogicalToDeviceUnits(16), LogicalToDeviceUnits(11), LogicalToDeviceUnits(16), LogicalToDeviceUnits(11));
        overlayTip.Paint += (_, e) => {
            using var edge = new Pen(Ui.Hot, LogicalToDeviceUnits(1));
            e.Graphics.DrawRectangle(edge, 0, 0, overlayTip.Width - 1, overlayTip.Height - 1);
        };
        var told = Ui.Bar(overlayTip);
        told.Padding = new(0, 0, 0, LogicalToDeviceUnits(14));
        return Ui.Stack(ask, busy, hint, acts, told, adv, both);
    }

    async Task Main1() {
        if (!Live.Active) {
            if (Live.GoLive())
                Tick();
            return;
        }
        hunter.Frozen = false;   // the blinking has to be seen
        if (fit > 0) {
            await Outfit();
            return;
        }
        if (finder == null) {
            var c = Cands().Where(m => m.Known).Select(m => m.Ib).Except(hunter.Hidden).ToList();
            if (c.Count == 0)
                throw new UserError("Nothing to search yet. Load your character and look at the object.");
            finder = new Finder(c);
            StepOn();
            return;
        }
        if (finder.Done && finder.Left.Count == 1)
            await Export(new() { finder.Left[0] });
        else {
            finder = null;
            Live.Blink.Clear();
            hunter.Blink(_ => false);
            Tick();
        }
    }

    // the questions are about what blinks: a colour can't show on everything
    public bool Asking => finder is { Done: false };

    string StillHint() => !hunter.BlinksFrozen ? "Only the picture stands still, the game goes on. Blinking and hiding show when you unfreeze."
        : Live.Blink.Count > 0 && !hunter.OnScreen(Live.Blink) ? "That has left the screen, so it can't be shown. Press Unfreeze and look at it again."
        : "Only the picture stands still, the game goes on. What you pick " + (hunter.InColour ? "gets a colour" : "blinks") + ", in a new still picture.";

    bool justFit;

    void StepOn() {
        if (finder.Done && finder.Left.Count == 1)
            Live.Found(finder.Left);
        Live.Blink = (finder.Done ? finder.Left : finder.Half).ToHashSet();
        hunter.Blink(Live.Blink.Contains);
        Tick();
    }

    public void StopHunt() {
        Live.Active = false;
        finder = null;
        fit = 0;
        justFit = false;
        Live.Blink.Clear();
        baseline = null;
        try {
            hunter?.Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        order.Clear();
        last.Clear();
        twins.Clear();
        filling = true;
        hg.Rows.Clear();
        filling = false;
        Side();
        Tick();
    }

    public void Buttons() {
        bool f = finder != null, end = f && finder.Done, got = end && finder.Left.Count == 1, sel = Live.Active && hg.SelectedRows.Count > 0;
        int cnt = hg.SelectedRows.Count;
        if (Chosen().Count == 0)
            justFit = false;
        bool list = Live.Active && full.Checked && !f && fit == 0, asking = list && justFit;
        main1.Visible = !f && !list || end || fit > 0;
        wear.Visible = Live.Active && !f && fit == 0 && (!list || asking);
        wear.Text = asking ? "No, try again" : "Grab my outfit";
        main1.Text = !Live.Active ? "Start" : fit == 1 ? "It's off now" : fit == 2 ? "It's on now" : !f ? "Something else…" : got ? "Get it  →" : "Try again";
        yes.Visible = no.Visible = f && !end;
        stop1.Visible = Live.Active && (!slim || f || fit > 0);   // the overlay is closed instead
        every.Visible = Live.Active && !f && fit == 0 && !asking;
        every.Text = list ? "Back" : "All meshes";
        mesh.Visible = every.Visible && !list && hunter.CanPeople;
        Ui.Primary(main1, !Live.Active || fit > 0 || end);
        me.Visible = grab.Visible = Live.Active && !f && fit == 0 && !list && hunter.CanPeople;
        Ui.Primary(wear, !asking && !me.Visible);
        name.Visible = copy.Visible = flash.Visible = onlyNew.Visible = now.Visible = bl.Visible = more.Checked;
        adv.Visible = hg.Visible = Live.Active && full.Checked && !f && fit == 0;
        side.Visible = adv.Visible && !slim;
        // only on the big window's first view of this step: not on the overlay itself, and not when it has no key or the loader can't tell
        var key = KeyNames.Say(s.OverlayKey);
        overlayTip.Parent.Visible = !slim && !f && fit == 0 && !list && key != "" && !(hunter is { Connected: true, CanKeys: false });
        overlayTip.Text = "Easier in the game: press " + key + " to get all of this as an overlay on top of it.";
        onlyNew.Text = baseline == null ? "Show only new things" : "Show everything";
        clear.Visible = sel;
        int alike = sel && list && !asking ? Same(Chosen()).Count : 0;
        same.Visible = alike > 0;
        same.Text = "Add same picture (" + alike + ")";
        hideGot.Visible = got;
        var gone = hunter?.Hidden ?? new();
        bool can = hunter?.CanHide == true;
        nowGot.Visible = got && can;
        nowSel.Visible = sel && !asking && can;
        if (got)
            nowGot.Text = gone.Contains(finder.Left[0]) ? "Show again" : "Hide for now";
        nowSel.Text = sel && Chosen().All(gone.Contains) ? "Show again" : "Hide for now";
        showAll.Visible = gone.Count > 0 && !Live.Busy && fit == 0 && (!f || end);
        showAll.Text = "Show all hidden (" + gone.Count + ")";
        bool still = hunter?.Frozen == true;
        freeze.Visible = Live.Active && fit == 0 && (!f || end) && (still || hunter.CanFreeze);
        freeze.Text = still ? "Unfreeze" : "Freeze frame";
        Ui.Primary(freeze, still);
        hideSel.Visible = sel && !asking;
        hideSel.Enabled = !Live.Busy;
        hideSel.Text = cnt > 1 ? "Hide all " + cnt : "Hide it";
        copy.Enabled = sel;
        name.Enabled = cnt == 1;
        ex.Enabled = sel && !Live.Busy;
        ex.Text = asking ? "Yes, get it  →" : cnt > 1 ? "Get all " + cnt + "  →" : "Get it  →";
        ask.Text = !Live.Active ? "Find what to change" : fit == 1 ? "Take the outfit off" : fit == 2 ? "Now put the outfit on" : justFit && !f && full.Checked
            ? "Is this your outfit?" : !f && full.Checked ? "Pick a mesh" : !f ? "Look at it in the game" : end ? got
            ? "Found it" + (s.Names.TryGetValue(finder.Left[0].ToString("x8"), out var q) ? ": " + q : "") : "Lost it" : "Is it blinking?";
        // the list speaks for itself: on its first view the overlay has no heading and no paragraph over it
        bool bare = slim && Live.Active && !f && fit == 0 && !list && hunter.CanPeople && hunter.Frozen != true && !hunter.Full;
        ask.Visible = !bare;
        var use = got ? mods.FirstOrDefault(m => m.On && m.Meshes.Contains(finder.Left[0])) : null;
        if (!Live.Busy && busy.On) {
            busy.Done();
            hint.Visible = hint.Text != "";
        }
        if (!Live.Busy)
            hint.Text = bare ? "" : still ? StillHint() : !Live.Active ? "Load your character, then press Start." : fit > 0 ? "Close the game's menus first." : justFit && !f && full.Checked
                ? (hunter.InColour ? "It has a colour in the game now." : "It's blinking.") + " Ctrl+click to add or remove parts." : !f && full.Checked ? hunter.InColour ? "What you click turns yellow in the game, or pink if a mod changes it." : "What you click blinks in the game." : me.Visible
                ? "For yourself, open your character screen. For an NPC, walk up to them from afar. \"Something else…\" makes the game flash." + (hunter.Full ? " List full: press Cancel, then Start." : "") : !f
                ? "Warning: parts of the game will flash." + (hunter.Full ? " List full: press Cancel, then Start." : "") : end ? got
                ? finder.Left[0].ToString("x8") + (use != null ? ", already changed by " + use.Name : "") : "Keep it on screen."
                : "About " + finder.StepsLeft + " more";
    }
}
