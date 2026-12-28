namespace WwmTool;

// What every window of ours beside the main one starts with
public class InkWindow : Form {
    protected InkWindow(string title, bool sized = true, bool escape = true) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = title;
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;
        if (escape)
            KeyDown += (_, e) => {
                if (e.KeyCode == Keys.Escape)
                    Close();
            };
        if (!sized) {
            MaximizeBox = MinimizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
        }
    }

    protected int U(int n) => LogicalToDeviceUnits(n);
}
