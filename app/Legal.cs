using System.Text;
namespace WwmTool;

// The licence, credits and warnings. They're inside the program too, so they stay with it wherever it's copied
public static class Legal {
    public static readonly (string name, string file)[] Pages = { ("Licence", "LICENSE.txt"), ("Credits", "CREDITS.txt"), ("Warnings", "WARNING.txt"),
        ("Apache 2.0 (AntdUI)", "Apache-2.0.txt"), ("Ms-PL (SVG.NET)", "Ms-PL.txt"), ("MIT (.NET and others)", "MIT.txt"),
        ("GPL 3.0 (mod loader, Blender script)", "GPL-3.0.txt"), ("SIL Open Font 1.1 (XiaoWei)", "OFL.txt") };

    public static string Text(string file) {
        using var s = typeof(Legal).Assembly.GetManifestResourceStream(file) ?? throw new Exception(file + " is missing from this copy of Windseal.");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }
}

public class LegalWindow : Form {
    readonly TextBox box = new() {
        Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BackColor = Ui.Card,
        ForeColor = Ui.Fg, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10f), HideSelection = true
    };

    public readonly ComboBox Pick = new() {
        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Ui.Card, ForeColor = Ui.Fg,
        Dock = DockStyle.Top
    };

    public string Words => box.Text;

    public LegalWindow(int page = 0) {
        HandleCreated += (_, _) => Ui.DarkBar(this);
        Text = "Licence and credits";
        BackColor = Ui.Bg;
        ForeColor = Ui.Fg;
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimizeBox = false;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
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

public partial class MainForm {
    Label loaderCredit;

    // the number is read from the loader itself, so it changes when the loader is updated
    static string LoaderCredit(string v) =>
        "With its own mod loader" + (v == "" ? "" : " " + v)
            + ", based on 3DMigoto's mod format (Chiri, Bo3b, DarkStarSword). Uses MinHook (Tsuda Kageyu), AntdUI (Tom) and .NET (Microsoft).";

    void AddCredits(Control page) {
        Label Small(string t, Color c, int below) {
            var l = Ui.Txt(t, true, 8.5f);
            l.ForeColor = c;
            l.Margin = new(0, 0, 0, LogicalToDeviceUnits(below));
            page.Controls.Add(l);
            return l;
        }
        var grey = Color.FromArgb(146, 140, 126);
        Small("Windseal " + About.Version + " is made by " + About.Author + ". Free to use and share, not to sell.", Ui.Dim, 6);
        loaderCredit = Small(LoaderCredit(Game.LoaderVersion(s.Win64r)), grey, 4);
        Small("Where Winds Meet and its assets belong to Everstone Studio and NetEase Games.", grey, 8);
    }

    // asked once, before the first start with mods
    bool Understood() {
        if (s.Warned)
            return true;
        if (!Ask("Mods can get your account banned.\n\nPlay with mods anyway?"))
            return false;
        s.Warned = true;
        s.Save();
        return true;
    }
}
