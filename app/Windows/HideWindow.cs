namespace WwmTool;

public class HideWindow : Form {
    public readonly PartView View;
    readonly Label info = Ui.Txt("", true, 10f);

    public HideWindow(string set) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Hide parts";
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimizeBox = ShowIcon = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        var l = Shapes.Load(set);
        if (l.Count == 0)
            throw new Exception("There's no shape in this set. Get the thing again in step 1.");
        View = new PartView(l.Select(m => (Hiding.Split(m), Path.Combine(set, m.Id + "_t00.png") is var p && File.Exists(p) ? p : null)).ToList(),
            Hiding.Load(set)) {
            Dock = DockStyle.Fill
        };
        AntdUI.Checkbox Tick(string t, Action<bool> go) {
            var c = new AntdUI.Checkbox {
                Text = t, AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI", 10.5f),
                Margin = new(4, 7, 14, 0)
            };
            c.CheckedChanged += (_, _) => { go(c.Checked); Count(); };
            return c;
        }
        var tiny = Tick("Smaller pieces", on => View.Small = on);
        var bare = Tick("See it without them", on => View.Without = on);
        tiny.Visible = View.Pieces > View.Parts;
        tiny.Checked = View.Parts == 1 && View.Pieces > 1;
        var head = Ui.Txt("Click what to hide", false, 17f);
        head.Font = new Font(Ui.Serif, 17f);
        head.ForeColor = Ui.Hot;
        var top = new FlowLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new(14, 10, 14, 4)
        };
        top.Controls.Add(head);
        top.Controls.Add(info);
        var ok = Ui.Btn("Done", (_, _) => DialogResult = DialogResult.OK, true);
        var foot = Ui.Bar(ok, Ui.Btn("Hide nothing", (_, _) => View.Clear()), tiny, bare);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        Controls.Add(View);
        Controls.Add(top);
        Controls.Add(foot);
        View.Changed += Count;
        Count();
        var room = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new(Math.Min(LogicalToDeviceUnits(640), room.Width - 60), Math.Min(LogicalToDeviceUnits(760), room.Height - 80));
        MinimumSize = LogicalToDeviceUnits(new Size(460, 420));
    }

    void Count() => info.Text = View.Pieces <= 1 ? "It's all one piece. To cut something off, use Blender." : View.Hidden == 0 ? "Drag to turn it, scroll to zoom."
        : View.Hidden + " hidden (striped). Click one again to keep it.";
}
