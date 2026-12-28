using CheckBox = AntdUI.Checkbox;
namespace WwmTool;

// More ready-made pieces
static partial class Ui {
    public static Panel Stack(params Control[] top) {
        var p = new Panel();
        for (int i = 0; i < top.Length - 1; i++)
            top[i].Dock = DockStyle.Top;
        top[^1].Dock = DockStyle.Fill;
        p.Controls.Add(top[^1]);
        for (int i = top.Length - 2; i >= 0; i--)
            p.Controls.Add(top[i]);
        return p;
    }

    // Ctrl+F goes to a search box, and Esc empties it
    public static bool FindKey(TextBox find, Keys key) {
        if (key == (Keys.Control | Keys.F)) {
            find.Focus();
            find.SelectAll();
            return true;
        }
        if (key != Keys.Escape || !find.Focused || find.Text == "")
            return false;
        find.Text = "";
        return true;
    }

    public static void Drop(Control c) {
        while (c.Controls.Count > 0)
            c.Controls[0].Dispose();
    }

    public static CheckBox Chk(string t, bool on = false) =>
            new() {
                Text = t, Checked = on, AutoSizeMode = AntdUI.TAutoSize.Auto, ForeColor = Ui.Fg, Font = new Font("Segoe UI", 10.5f), Margin = new(4, 7, 14, 0)
            };

    public static AntdUI.Select Sorter(params string[] ways) {
        var c = PickOnly(new AntdUI.Select { List = true, Margin = new(0, 2, 14, 0) });
        c.Items.AddRange(ways.ToArray<object>());
        c.SelectedIndex = 0;
        return c;
    }

    // a list you pick from and can't type in. Not ReadOnly: that also stops the list from opening
    public static AntdUI.Select PickOnly(AntdUI.Select c) {
        c.VerifyChar += (_, e) => e.Result = false;
        c.VerifyKeyboard += (_, e) => { if (e.KeyData is Keys.Back or Keys.Delete or (Keys.Control | Keys.V) or (Keys.Control | Keys.X)) e.Result = false; };
        return c;
    }

    public static Label SortLabel(string t = "Sort by") {
        var l = Ui.Txt(t, true);
        l.Margin = new(0, 11, 8, 0);
        return l;
    }
}
