using System.Text.RegularExpressions;
using Button = AntdUI.Button;
namespace WwmTool;

// Step 3: give it a name and make the mod
public sealed class FinishStep : Part {
    public FinishStep(MainForm m) : base(m) { }

    readonly Label fin = Ui.Txt("", false, 14f, true), fin2 = Ui.Txt("", true, 10f);
    readonly AntdUI.Input nm = new() { Width = 420, Height = 44 };
    readonly AntdUI.Select gp = new() { Width = 420, Height = 44, List = true };
    readonly AntdUI.Checkbox zip = Ui.Chk("Also make a zip to share");
    Button build;
    Label l1, l2;

    public Panel View() {
        nm.Size = gp.Size = LogicalToDeviceUnits(new Size(380, 40));
        build = Ui.InkBtn("Make the mod", (_, _) => TryAsync(Build), true);
        l1 = Ui.Txt("Name", true);
        l2 = Ui.Txt("Group (optional)", true);
        nm.Margin = gp.Margin = new(0, 0, 0, 14);
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(0, 8, 0, 0) };
        f.Controls.AddRange(new Control[] { fin, fin2, l1, nm, l2, gp, zip, build });
        return Ui.Stack(f);
    }

    string namedFor;

    public void Clear() {
        namedFor = null;
        nm.Text = gp.Text = "";
        gp.SelectedIndex = -1;
        zip.Checked = false;
    }

    public void LoadFinish() {
        int n = Change.setDir == null ? 0 : Change.Ticked().Count;
        bool sh = Change.Shape;
        var f = Change.setDir == null ? "" : Path.GetFileName(Change.setDir);
        fin.Text = (n == 0 ? sh ? "" : "Nothing ticked yet" : n == 1 ? "1 picture" : n + " pictures") + (sh ? (n > 0 ? " and your" : "Your") + " edited shape" : "")
            + (n == 0 && sh ? " is ready" : n > 0 ? " ready" : "");
        if (!Change.fromMod && Hiding.Load(Change.setDir).Count > 0) {
            fin.Text = n == 0 && !sh ? "Hidden parts ready" : fin.Text + ", with hidden parts";
            n++;
        }
        n += sh ? 1 : 0;
        bool shaped = sh || !Change.fromMod && Hiding.Load(Change.setDir).Count > 0;
        int far = Change.fromMod ? 0 : Lods.Far(Change.setDir).Count, wait = far == 0 ? 0 : Lods.Waiting(Change.setDir).Count;
        fin2.Text = n == 0 ? "" : Change.fromMod ? "The originals are kept in Backups." : far == 0 ? "" : wait == 0 ? "Seen from afar it changes too."
            : shaped ? "Not all of it was seen from afar yet, so there it keeps the game's look. Step 2 says how."
            : "Seen from afar only the colour picture changes. Step 2 says how to get the rest.";
        l1.Visible = l2.Visible = nm.Visible = gp.Visible = zip.Visible = n > 0 && !Change.fromMod;
        build.Visible = n > 0;
        build.Text = Change.fromMod ? "Save into the mod" : "Make the mod";
        gp.Items.Clear();
        gp.Items.AddRange(Mods.Groups(s).ToArray<object>());
        if (f != "" && !Change.fromMod && namedFor != Change.setDir) {
            if (n > 0)
                namedFor = Change.setDir;
            var g0 = Regex.Replace(Regex.IsMatch(f, "^[0-9a-f]{8}") ? f[8..] : f, @"\s*\(\d+\)$", "").Trim();
            nm.Text = g0.StartsWith("+") ? "" : g0;
            if (nm.Text == "" && build.Visible) {
                var used = Mods.List(s).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                nm.Text = "My mod";
                for (int k = 2; used.Contains(nm.Text); k++)
                    nm.Text = "My mod " + k;
            }
        }
    }

    async Task Build() {
        var p = Change.Ticked();
        if (Change.fromMod)
            await Work(() => ModMaker.SaveBack(s, p));
        else {
            var ib = Regex.Match(Path.GetFileName(Change.setDir), "^[0-9a-f]{8}") is { Success: true } h ? Convert.ToUInt32(h.Value, 16) : 0;
            string a = nm.Text, g = gp.Text, glb = Change.Shape ? Shapes.Back(Change.setDir) : null, set = Change.setDir;
            var notes = new List<string>();
            if (a.Trim() == "")
                throw new UserError("Give the mod a name.");
            await Work(() => a = ModMaker.MakeMod(s, a, g, ib, p, set, glb, notes));
            namedFor = null;
            if (zip.Checked && Mods.List(s).Where(m => m.Name == a).OrderByDescending(m => Directory.GetCreationTime(m.Dir)).FirstOrDefault() is { } made)
                await ModList.Pack(made);
            Go("My mods");
            ModList.LoadMods(mods.Where(m => m.Name == a).OrderByDescending(m => Directory.GetCreationTime(m.Dir)).FirstOrDefault()?.Dir);
        }
        bool r = await Reload();
        Go("My mods");
        Say(r ? "Done, live in the game" : "Done");
    }
}
