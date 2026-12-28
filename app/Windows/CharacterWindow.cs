using System.Numerics;
namespace WwmTool;

public class CharacterWindow : Form {
    public enum Wish {
        Nothing, Get, Hide, Other
    }

    public Wish Want { get; private set; }

    public readonly PartView View;
    readonly List<uint> ids;
    readonly Label info = Ui.Txt("", true, 10f);
    readonly AntdUI.Button get, hide;
    public List<uint> Picked => View.Result().Keys.Select(x => Convert.ToUInt32(x, 16)).OrderBy(ids.IndexOf).ToList();

    public CharacterWindow(List<(Hiding.Thing t, string png)> things, List<Matrix4x4> at, bool more, Func<uint, string> named) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Get my character";
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimizeBox = ShowIcon = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        ids = things.Select(x => Convert.ToUInt32(x.t.M.Id, 16)).ToList();
        View = new PartView(things, new(), at) { Dock = DockStyle.Fill };
        var head = Ui.Txt("Click what you want", false, 17f);
        head.Font = new Font(Ui.Serif, 17f);
        head.ForeColor = Ui.Hot;
        var top = new FlowLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new(14, 10, 14, 4)
        };
        top.Controls.Add(head);
        top.Controls.Add(info);
        void End(Wish w) {
            Want = w;
            DialogResult = DialogResult.OK;
        }
        get = Ui.Btn("Get it  →", (_, _) => End(Wish.Get), true);
        hide = Ui.Btn("Hide it", (_, _) => End(Wish.Hide));
        var other = Ui.Btn("Someone else", (_, _) => End(Wish.Other));
        other.Visible = more;
        var foot = Ui.Bar(get, hide, Ui.Btn("Pick nothing", (_, _) => View.Clear()), other);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        Controls.Add(View);
        Controls.Add(top);
        Controls.Add(foot);
        void Count() {
            int n = View.Hidden;
            get.Enabled = n is > 0 and <= 12;
            hide.Enabled = n > 0;
            info.Text = n == 0 ? "Drag to turn, scroll to zoom." : n > 12 ? n + " picked. You can get up to 12 at once."
                : n + " picked" + (Picked.Select(named).Where(x => x != null).ToList() is { Count: > 0 } l ? ": " + string.Join(", ", l) : "")
                + ". Click one again to leave it out.";
        }
        View.Changed += Count;
        Count();
        var room = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new(Math.Min(LogicalToDeviceUnits(640), room.Width - 60), Math.Min(LogicalToDeviceUnits(800), room.Height - 80));
        MinimumSize = LogicalToDeviceUnits(new Size(460, 420));
    }
}
