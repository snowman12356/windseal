namespace WwmTool;

public class UninstallWindow : FramedWindow {
    readonly AntdUI.Radio keep = Dot("Keep my mods"), drop = Dot("Remove my mods");

    readonly AntdUI.Checkbox mine = new() {
        Text = "Also remove my pictures, library and backups", ForeColor = Ui.Fg, BackColor = Color.Transparent,
        Font = new Font("Segoe UI Semibold", 11f), Margin = new(0)
    };

    public bool RemoveMods => drop.Checked;
    public bool RemoveMine => mine.Checked;
    readonly List<(Rectangle at, Func<bool> picked)> plates = new();

    static AntdUI.Radio Dot(string t) =>
        new() { Text = t, AutoCheck = true, ForeColor = Ui.Fg, BackColor = Color.Transparent, Font = new Font("Segoe UI Semibold", 11f), Margin = new(0) };

    public UninstallWindow() : base("Uninstall Windseal", "Uninstall Windseal", 620) {
        var tell = Centred(new Font("Segoe UI", 10.5f), Ui.Dim, U(154), U(30));
        tell.Text = "Choose what happens to your things.";
        int y = U(198);
        // one plate for each choice, with a line under it that says what it does
        void Plate(Control box, string says, Func<bool> picked) {
            int h = U(says == null ? 56 : 72);
            var at = new Rectangle(left, y, inner, h);
            box.Bounds = new(left + U(14), y + (says == null ? (h - U(30)) / 2 : U(9)), inner - U(28), U(30));
            Controls.Add(box);
            if (says != null) {
                var l = new Label {
                    Text = says, Font = new Font("Segoe UI", 9.5f), ForeColor = Ui.Dim, BackColor = Color.Transparent, UseMnemonic = false,
                    Bounds = new(left + U(50), y + U(42), inner - U(70), U(22))
                };
                l.MouseDown += Grab;
                Controls.Add(l);
            }
            plates.Add((at, picked));
            y += h + U(10);
        }
        Plate(keep, "The files stay, but they no longer load in the game.", () => keep.Checked);
        Plate(drop, "You're asked once more, and they're named first.", () => drop.Checked);
        y += U(8);
        Plate(mine, null, () => mine.Checked);
        keep.Checked = true;
        foreach (var c in new Action<EventHandler>[] { h => keep.Click += h, h => drop.Click += h, h => mine.Click += h })
            c((_, _) => Invalidate());
        var go = Ui.InkBtn("Uninstall", (_, _) => DialogResult = DialogResult.OK, true);
        var no = Ui.Btn("Cancel", (_, _) => DialogResult = DialogResult.Cancel);
        foreach (var b in new[] { no, go }) {
            b.AutoSizeMode = AntdUI.TAutoSize.None;
            b.Margin = new(0);
            Controls.Add(b);
        }
        no.Size = new(U(130), U(44));
        go.Size = new(U(190), U(44));
        y += U(12);
        no.Location = new((wide - no.Width - go.Width - U(14)) / 2, y);
        go.Location = new(no.Right + U(14), y);
        ClientSize = new(wide, y + U(44) + U(30));
    }

    // the plate of what's picked has the brighter edge
    protected override void OnPaintBackground(PaintEventArgs e) {
        base.OnPaintBackground(e);
        float k = DeviceDpi / 96f;
        foreach (var (at, picked) in plates) {
            using var fill = new SolidBrush(Color.FromArgb(picked() ? 22 : 7, Ui.Hot));
            using var pen = new Pen(picked() ? Ui.Hot : Ui.Line, 1.4f * k);
            e.Graphics.FillRectangle(fill, at);
            e.Graphics.DrawRectangle(pen, at);
        }
    }

    public void Choose(bool mods, bool own) {
        drop.Checked = mods;
        keep.Checked = !mods;
        mine.Checked = own;
        Invalidate();
    }   // for the tests
}
