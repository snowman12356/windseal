namespace WwmTool;

public class HideWindow : InkWindow {
    public readonly PartView View;
    readonly Label info = Ui.Txt("", true, 10f);

    public HideWindow(string set) : base("Hide parts") {
        MinimizeBox = ShowIcon = false;
        var l = Shapes.Near(set);
        if (l.Count == 0)
            throw new Exception("There's no shape in this set. Get the thing again in step 1.");
        View = new PartView(l.Select(m => (Hiding.Split(m), Path.Combine(set, m.Id + "_t00.png") is var p && File.Exists(p) ? p : null)).ToList(),
            Hiding.Load(set)) { Dock = DockStyle.Fill };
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
        var top = Heading("Click what to hide", info);
        var ok = Ui.Btn("Done", (_, _) => DialogResult = DialogResult.OK, true);
        var foot = Ui.Bar(ok, Ui.Btn("Hide nothing", (_, _) => View.Clear()), tiny, bare);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        Controls.Add(View);
        Controls.Add(top);
        Controls.Add(foot);
        View.Changed += Count;
        Count();
        Fit(640, 760, 460, 420);
    }

    void Count() => info.Text = View.Pieces <= 1 ? "It's all one piece. To cut something off, use Blender." : View.Hidden == 0 ? "Drag to turn it, scroll to zoom."
        : View.Hidden + " hidden (striped). Click one again to keep it.";
}
