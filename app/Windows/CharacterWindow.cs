using System.Numerics;
namespace WwmTool;

public class CharacterWindow : InkWindow {
    public enum Wish { Nothing, Get, Hide, Other, Export }

    public Wish Want { get; private set; }
    public string To { get; private set; }   // with Export: the folder that was chosen

    // which folder to export to; null when that was closed. A test answers it by itself
    public static Func<IWin32Window, string> AskFolder = o => {
        using var d = new FolderBrowserDialog { Description = "Where should it go?", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        return d.ShowDialog(o) == DialogResult.OK ? d.SelectedPath : null;
    };

    public readonly PartView View;
    readonly List<uint> ids;
    readonly Label info = Ui.Txt("", true, 10f);
    readonly AntdUI.Button get, all, export, hide, forNow;
    readonly AntdUI.Checkbox far = Ui.Chk("Also far-away versions with the same picture", true);
    List<uint> same = new();

    // the game has another mesh for things seen from afar: the ones that go along with what's picked
    public List<uint> Along => far.Checked ? same : new();
    List<uint> All => Picked.Concat(Along).ToList();
    public List<uint> Picked => View.Result().Keys.Select(x => Convert.ToUInt32(x, 16)).OrderBy(ids.IndexOf).ToList();

    public CharacterWindow(List<(Hiding.Thing t, string png)> things, List<Matrix4x4> at, bool more, Func<uint, string> named, string title = "Get my character",
        Func<uint, bool> hidden = null, Action<List<uint>, bool> hideNow = null, Action<List<uint>> show = null, Func<List<uint>, List<uint>> alike = null, bool colour = false)
        // show: what's picked, to point it out in the game. alike: what else has the same picture
        : base(title) {
        MinimizeBox = ShowIcon = false;
        ids = things.Select(x => Convert.ToUInt32(x.t.M.Id, 16)).ToList();
        View = new PartView(things, new(), at) { Dock = DockStyle.Fill };
        var top = Heading("Click what you want", info);
        far.Visible = false;
        var farText = far.Text;
        top.Controls.Add(far);
        void End(Wish w) {
            Want = w;
            DialogResult = DialogResult.OK;
        }
        get = Ui.Btn("Get it  →", (_, _) => End(Wish.Get), true);
        all = Ui.Btn("Grab all", (_, _) => {
            View.All();
            End(Wish.Get);
        });
        export = Ui.Btn("Export to folder", (_, _) => {
            if (AskFolder(this) is not { } to)
                return;
            To = to;
            if (View.Hidden == 0)
                View.All();
            End(Wish.Export);
        });
        hide = Ui.Btn("Hide it", (_, _) => End(Wish.Hide));
        bool allHidden() => hidden != null && All is { Count: > 0 } l && l.All(hidden);
        forNow = Ui.Btn("Hide for now", (_, _) => {
            hideNow(All, !allHidden());
            Count();
        });
        forNow.Visible = hideNow != null;
        var other = Ui.Btn("Someone else", (_, _) => End(Wish.Other));
        other.Visible = more;
        var foot = Ui.Bar(get, all, export, hide, forNow, Ui.Btn("Pick nothing", (_, _) => View.Clear()), other);
        foot.Dock = DockStyle.Bottom;
        foot.Padding = new(14, 8, 14, 6);
        Controls.Add(View);
        Controls.Add(top);
        Controls.Add(foot);
        void Count() {
            int n = View.Hidden, no = View.LeftOut.Count, rest = View.Parts - no;
            all.Enabled = rest > 0 && rest <= FindStep.Most;
            all.Text = no == 0 ? "Grab all" : "Grab all but " + no;
            get.Enabled = n is > 0 and <= FindStep.Most;
            export.Enabled = n == 0 ? all.Enabled : get.Enabled;   // nothing picked: everything that isn't left out
            export.Text = n == 0 ? "Export all to folder" : "Export to folder";
            hide.Enabled = forNow.Enabled = n > 0;
            forNow.Text = allHidden() ? "Show again" : "Hide for now";
            info.Text = n == 0 ? no == 0 ? "Drag to turn, scroll to zoom. Right-click what you don't want." : no + " left out, in red. Right-click again to bring it back." : n > FindStep.Most ? n + " picked. You can get up to " + FindStep.Most + " at once."
                : n + " picked" + (Picked.Select(named).Where(x => x != null).ToList() is { Count: > 0 } l ? ": " + string.Join(", ", l) : "")
                + (show != null && !allHidden() ? colour ? ". In colour in the game. " : ". Blinking in the game. " : ". ") + "Click one again to leave it out.";
        }
        void Again() {
            show?.Invoke(All);
            Count();
        }
        void Look() {
            same = alike != null && Picked is { Count: > 0 } l ? alike(l) : new();
            far.Text = farText + " (" + same.Count + ")";
            far.Visible = same.Count > 0;
        }
        View.Changed += () => {
            Look();
            Again();
        };
        far.CheckedChanged += (_, _) => Again();
        Count();
        // the game goes on, so one may still turn up while this is open
        if (alike != null) {
            var t = new System.Windows.Forms.Timer { Interval = 700, Enabled = true };
            t.Tick += (_, _) => {
                var was = same;
                Look();
                if (!same.Order().SequenceEqual(was.Order()))
                    Again();
            };
            Disposed += (_, _) => t.Dispose();
        }
        Fit(820, 800, 460, 420);
    }
}
