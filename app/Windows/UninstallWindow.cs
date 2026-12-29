namespace WwmTool;

public class UninstallWindow : InkWindow {
    readonly AntdUI.Radio keep = Dot("Keep my mods"), drop = Dot("Remove my mods");

    readonly AntdUI.Checkbox mine = new() {
        Text = "Also remove my pictures, library and backups",
        AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI Semibold", 10.5f), Margin = new(0, 0, 0, 2)
    };

    public bool RemoveMods => drop.Checked;
    public bool RemoveMine => mine.Checked;

    static AntdUI.Radio Dot(string t) =>
        new() {
            Text = t, AutoCheck = true, AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI Semibold", 10.5f),
            Margin = new(0, 0, 0, 2)
        };

    public UninstallWindow() : base("Uninstall Windseal", sized: false) {
        int wide = U(520);
        var p = new FlowLayoutPanel {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new(U(22), U(18), U(22), U(14))
        };
        Label Say(string t, bool dim, int left, int below) {
            var l = Ui.Txt(t, dim, 10f);
            l.MaximumSize = new(wide - U(left), 0);
            l.Margin = new(U(left), 0, 0, U(below));
            p.Controls.Add(l);
            return l;
        }
        var h = Say("Uninstall Windseal", false, 0, 6);
        h.Font = new Font(Ui.Serif, 18f);
        h.ForeColor = Ui.Hot;
        h.Margin = new(0, 0, 0, U(16));
        p.Controls.Add(keep);
        keep.Margin = new(0, 0, 0, 0);
        Say("The files stay, but they no longer load in the game.", true, 26, 10);
        p.Controls.Add(drop);
        drop.Margin = new(0, 0, 0, U(16));
        keep.Checked = true;
        p.Controls.Add(mine);
        mine.Margin = new(0, 0, 0, U(20));
        var go = Ui.Btn("Uninstall", (_, _) => DialogResult = DialogResult.OK, true);
        var no = Ui.Btn("Cancel", (_, _) => DialogResult = DialogResult.Cancel);
        go.DefaultBack = go.DefaultBorderColor = Ui.Cinnabar;
        go.Type = AntdUI.TTypeMini.Default;
        go.ForeColor = Ui.Fg;
        var bar = Ui.Bar(no, go);
        bar.Dock = DockStyle.None;
        p.Controls.Add(bar);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(p);
    }

    public void Choose(bool mods, bool own) {
        drop.Checked = mods;
        keep.Checked = !mods;
        mine.Checked = own;
    }   // for the tests
}
