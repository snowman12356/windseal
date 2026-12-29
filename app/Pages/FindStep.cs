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

    HashSet<uint> baseline;
    Finder finder;
    readonly Label ask = Ui.Txt("", false, 14f, true), hint = Ui.Txt("", true, 10f);
    public int fit;
    Button wear, main1, yes, no, stop1, onlyNew, bl, name, copy, ex, hideGot, hideSel, nowGot, nowSel, showAll, me, grab, clear;
    FlowLayoutPanel adv;
    public readonly CheckBox full = Ui.Chk("Show the full list"), flash = Ui.Chk("Blink what I select", true), now = Ui.Chk("On screen now", true);
    readonly CheckBox more = Ui.Chk("More options");

    public Panel View() {
        ask.Padding = new(0, LogicalToDeviceUnits(30), 0, LogicalToDeviceUnits(8));
        hint.Padding = new(0, 0, 0, LogicalToDeviceUnits(16));
        main1 = Ui.InkBtn("Start", (_, _) => TryAsync(Main1), true);
        yes = Ui.InkBtn("Yes, it's blinking", (_, _) => { finder.Answer(true); StepOn(); }, true);
        no = Ui.InkBtn("No", (_, _) => { finder.Answer(false); StepOn(); });
        stop1 = Ui.InkBtn("Cancel", (_, _) => { if (fit > 0 && !Live.Busy) { fit = 0; Tick(); } else StopHunt(); });
        wear = Ui.InkBtn("Grab my outfit", (_, _) => { fit = 1; Mark(new()); Tick(); }, true);
        full.CheckedChanged += (_, _) => Tick();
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
            (_, _) => Try(() => { var l = Chosen(); if (l.Count != 1) throw new Exception("Pick one thing to name."); if (!NameThing(l[0].ToString("x8"))) return; Tick(); Side(); }));
        copy = Ui.InkBtn("Copy ID",
            (_, _) => Try(() => {
                var l = Chosen();
                if (l.Count == 0)
                    throw new Exception("Pick something in the list first.");
                Clipboard.SetText(string.Join(" ", l.Select(x => x.ToString("x8"))));
                Live.Found(l);
            }));
        ex = Ui.InkBtn("Get their pictures  →", (_, _) => TryAsync(() => Export(Chosen())), true);
        clear = Ui.InkBtn("Deselect all", (_, _) => Mark(new()));
        hideGot = Ui.InkBtn("Hide it", (_, _) => TryAsync(() => HideIt(new() { finder.Left[0] })));
        hideSel = Ui.InkBtn("Hide it", (_, _) => TryAsync(() => HideIt(Chosen())));
        nowGot = Ui.InkBtn("Hide for now", (_, _) => Try(() => { var l = new List<uint> { finder.Left[0] }; HideNow(l, !AllHidden(l)); }));
        nowSel = Ui.InkBtn("Hide for now", (_, _) => Try(() => { var l = Chosen(); HideNow(l, !AllHidden(l)); }));
        showAll = Ui.InkBtn("Show all hidden", (_, _) => Try(() => HideNow(hunter.Hidden, false)));
        adv = Ui.Bar(ex, hideSel, nowSel, clear, name, copy, flash, onlyNew, now, bl, more);
        more.CheckedChanged += (_, _) => Buttons();
        var both = new Panel();
        both.Controls.Add(hg);
        both.Controls.Add(side);
        side.Width = LogicalToDeviceUnits(262);
        var acts = Ui.Bar(me = Ui.InkBtn("Get my character", (_, _) => TryAsync(() => Character(false)), true),
            grab = Ui.InkBtn("Grab NPC", (_, _) => TryAsync(() => Character(true))), wear, main1, hideGot, nowGot, yes, no, stop1, showAll, full);
        // the buttons of this row are all one height, and as wide as their words need
        foreach (var b in new[] { me, wear, main1, hideGot, yes, no, stop1 }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0, 0, LogicalToDeviceUnits(10), LogicalToDeviceUnits(8));
            void Fit(object o, EventArgs e) =>
                b.Size = new(Math.Max(LogicalToDeviceUnits(130), TextRenderer.MeasureText(b.Text, b.Font).Width + LogicalToDeviceUnits(44)),
                    LogicalToDeviceUnits(46));
            b.TextChanged += Fit;
            Fit(null, null);
        }
        full.Margin = new(0, LogicalToDeviceUnits(5), 0, 0);
        acts.Padding = new(0, 0, 0, LogicalToDeviceUnits(14));
        return Ui.Stack(ask, hint, acts, adv, both);
    }

    async Task Main1() {
        if (!Live.Active) {
            if (Live.GoLive())
                Tick();
            return;
        }
        if (fit > 0) {
            await Outfit();
            return;
        }
        if (finder == null) {
            var c = Cands().Where(m => m.Known).Select(m => m.Ib).Except(hunter.Hidden).ToList();
            if (c.Count == 0)
                throw new Exception("Nothing to search yet. Load your character and look at the object.");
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
        stop1.Visible = Live.Active;
        full.Visible = Live.Active && !f && fit == 0 && !asking;
        Ui.Primary(main1, !Live.Active || fit > 0 || end);
        me.Visible = grab.Visible = Live.Active && !f && fit == 0 && !list && hunter.CanPeople;
        Ui.Primary(wear, !asking && !me.Visible);
        name.Visible = copy.Visible = flash.Visible = onlyNew.Visible = now.Visible = bl.Visible = more.Checked;
        adv.Visible = hg.Visible = side.Visible = Live.Active && full.Checked && !f && fit == 0;
        onlyNew.Text = baseline == null ? "Show only new things" : "Show everything";
        clear.Visible = sel;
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
        hideSel.Visible = sel && !asking;
        hideSel.Enabled = !Live.Busy;
        hideSel.Text = cnt > 1 ? "Hide all " + cnt : "Hide it";
        copy.Enabled = sel;
        name.Enabled = cnt == 1;
        ex.Enabled = sel && !Live.Busy;
        ex.Text = asking ? "Yes, get it  →" : cnt > 1 ? "Get all " + cnt + "  →" : "Get it  →";
        ask.Text = !Live.Active ? "Find what to change" : fit == 1 ? "Take the outfit off" : fit == 2 ? "Now put the outfit on" : justFit && !f && full.Checked
            ? "Is this your outfit?" : !f && full.Checked ? "Pick what to change" : !f ? "Look at it in the game" : end ? got
            ? "Found it" + (s.Names.TryGetValue(finder.Left[0].ToString("x8"), out var q) ? ": " + q : "") : "Lost it" : "Is it blinking?";
        var use = got ? mods.FirstOrDefault(m => m.On && m.Meshes.Contains(finder.Left[0])) : null;
        if (!Live.Busy)
            hint.Text = !Live.Active ? "Load your character, then press Start." : fit > 0 ? "Close the game's menus first." : justFit && !f && full.Checked
                ? "It's blinking. Ctrl+click to add or remove parts." : !f && full.Checked ? "What you click blinks in the game." : me.Visible
                ? "For yourself, open your character screen. For an NPC, stand near them. The other ways make the game flash." + (hunter.Full ? " List full: press Cancel, then Start." : "") : !f
                ? "Warning: parts of the game will flash." + (hunter.Full ? " List full: press Cancel, then Start." : "") : end ? got
                ? finder.Left[0].ToString("x8") + (use != null ? ", already changed by " + use.Name : "") : "Keep it on screen."
                : "About " + finder.StepsLeft + " more";
    }
}
