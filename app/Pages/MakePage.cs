namespace WwmTool;

// Make a mod: three steps, each a class of its own
public sealed class MakePage : Page {
    public MakePage(MainForm m) : base(m) { }

    public override void Open() => Step(stepNow);
    public override bool Key(Keys key) => key == Keys.Escape && stepNow == 1 && Find.Back();

    public int stepNow = 1;

    readonly StepBar st = new();
    readonly Panel[] sp = new Panel[3];

    public override Control View() {
        st.Height = LogicalToDeviceUnits(48);
        st.Picked += i => Step(i + 1);
        sp[0] = Find.View();
        sp[1] = Change.View();
        sp[2] = Finish.View();
        var host = new Panel();
        foreach (var p in sp) {
            p.Dock = DockStyle.Fill;
            host.Controls.Add(p);
        }
        return Ui.Stack(st, host);
    }

    public void Step(int n) {
        stepNow = n;
        for (int i = 0; i < 3; i++) {
            sp[i].Visible = i == n - 1;
        }
        st.Current = n - 1;
        if (n == 2)
            Change.LoadSets(null);
        if (n == 3)
            Finish.LoadFinish();
        Tick();
    }

    // back to step 1 with nothing picked; the pictures stay
    public void StartOver() {
        if (Live.Active)
            Find.StopHunt();
        Find.Mark(new());
        Step(1);
    }

    public override void Look() {
        if (stepNow == 2 && !Live.Busy) {
            Change.LookAtShape();
            Change.LookAtPictures();
        }
        if (stepNow == 1) {
            if (Live.Active && Find.full.Checked && Find.fit == 0)
                Find.Fill();
            Find.Buttons();
        }
    }
}
