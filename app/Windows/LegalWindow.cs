namespace WwmTool;

public class LegalWindow : InkWindow {
    readonly TextBox box = new() {
        Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BackColor = Ui.Card,
        ForeColor = Ui.Fg, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10f), HideSelection = true
    };

    public readonly ComboBox Pick = new() {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Ui.Card, ForeColor = Ui.Fg,
        Dock = DockStyle.Top
    };

    public string Words => box.Text;

    public LegalWindow(int page = 0) : base("Licence and credits") {
        MinimizeBox = false;
        ClientSize = new(LogicalToDeviceUnits(720), Math.Min(LogicalToDeviceUnits(620), Screen.PrimaryScreen.WorkingArea.Height - 80));
        Padding = new(LogicalToDeviceUnits(12));
        var gap = new Panel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(10) };
        Controls.Add(box);
        Controls.Add(gap);
        Controls.Add(Pick);
        Pick.Items.AddRange(Legal.Pages.Select(p => (object)p.name).ToArray());
        Pick.SelectedIndexChanged += (_, _) => { box.Text = Legal.Text(Legal.Pages[Pick.SelectedIndex].file); box.Select(0, 0); };
        Pick.SelectedIndex = page;
        base.Shown += (_, _) => Pick.Focus();
    }
}
