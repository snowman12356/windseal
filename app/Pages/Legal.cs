namespace WwmTool;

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
