namespace WwmTool;

// Make a mod: three steps, each a class of its own
public sealed class MakePage : Page {
    public MakePage(MainForm m) : base(m) { }

    public override void Open() => Step(stepNow);
    public override bool Key(Keys key) => key == Keys.Escape && stepNow == 1 && Find.Back();

    public int stepNow = 1;

    readonly StepBar st = new();
    readonly Panel[] sp = new Panel[3];
    Panel host;

    public override Control View() {
        st.Height = LogicalToDeviceUnits(48);
        st.Picked += i => Step(i + 1);
        sp[0] = Find.View();
        sp[1] = Change.View();
        sp[2] = Finish.View();
        host = new Panel();
        foreach (var p in sp) {
            p.Dock = DockStyle.Fill;
            host.Controls.Add(p);
        }
        return Ui.Stack(st, host);
    }

    // the overlay shows step 1 itself, not a copy of it
    Panel lent;

    public void Lend(Panel to) {
        if (lent != null)
            return;
        lent = to;
        Find.Slim(true);
        to.Controls.Add(sp[0]);
        sp[0].Visible = true;
        Find.Buttons();
        Find.InOrder();
    }

    public void TakeBack() {
        if (lent == null)
            return;
        lent = null;
        Find.Slim(false);
        host.Controls.Add(sp[0]);
        sp[0].Visible = stepNow == 1;
        Find.Buttons();
        Find.InOrder();
        main.PerformLayout();
    }

    public void Step(int n) {
        if (n != 1)
            main.Over.ToBig();   // the rest needs the big window
        if (n != 2 && Change.Lit != null) {
            Change.Unlight();
            if (n == 1)
                Find.Again();   // what's picked there shows again
        }
        stepNow = n;
        for (int i = 0; i < 3; i++) {
            if (i > 0 || lent == null)
                sp[i].Visible = i == n - 1;
        }
        st.Current = n - 1;
        if (n == 2)
            Change.LoadSets(null);
        if (n == 3)
            Finish.LoadFinish();
        Tick();
    }

    // a new mod from nothing: no set open, no name, nothing picked. The sets themselves stay, in the list of step 2
    public void StartOver() {
        if (Live.Active)
            Find.StopHunt();
        Find.Mark(new());
        Find.full.Checked = false;
        Change.Close();
        Finish.Clear();
        Step(1);
    }

    public override void Look() {
        if (stepNow == 2 && !Live.Busy) {
            Change.LookAtShape();
            Change.LookAtPictures();
            Change.LookAtFar();
            Change.LookAtLit();
        }
        if (stepNow == 1 && lent == null)
            LookForThings();
    }

    public void LookForThings() {
        if (Live.Active && Find.full.Checked && Find.fit == 0)
            Find.Fill();
        else if (Live.Active && !Live.Busy)
            Find.Scan();
        Find.Buttons();
    }
}
