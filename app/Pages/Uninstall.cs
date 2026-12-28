using System.Diagnostics;
namespace WwmTool;

public partial class MainForm {
    async Task RemoveWindseal() {
        Game.NeedClosed();
        if (collecting || busy)
            throw new Exception("Windseal is still reading from the game. Wait a moment, then try again.");
        bool mods, own;
        using (var w = new UninstallWindow()) {
            if (w.ShowDialog(this) != DialogResult.OK)
                return;
            mods = w.RemoveMods;
            own = w.RemoveMine;
        }
        Uninstall.Plan plan = null;
        await Work(() => plan = Uninstall.Make(s, mods, own));
        // the things that hurt to lose are named before anything happens
        if (mods || own) {
            var l = new List<string>();
            if (mods) {
                var n = Mods.List(s).Select(m => m.Name).ToList();
                l.Add(n.Count == 0 ? "• mod settings"
                    : "• " + n.Count + (n.Count == 1 ? " mod: " : " mods: ") + string.Join(", ", n.Take(8))
                    + (n.Count > 8 ? " and " + (n.Count - 8) + " more" : ""));
                if (plan.Loader.Count > 0)
                    l.Add("• the mod loader");
            }
            if (own)
                l.Add("• " + plan.Mine.Count + " pictures, library things and backups");
            if (!Ask("Move these to the Recycle Bin?\n\n" + string.Join("\n", l) + "\n\nAnything too big for it is deleted for good."))
                return;
        }
        tick.Stop();
        try {
            hunter?.Stop();
        } catch (Exception e) { Log.Error("Couldn't stop finding", e); }
        Log.Off = true;
        List<string> left = null;
        await Work(() => left = Uninstall.Run(plan));
        var home = Settings.Home.TrimEnd('\\');
        var exe = Environment.ProcessPath;
        var rest = Directory.EnumerateFileSystemEntries(home).Where(x => !x.Equals(exe, StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToList();
        MessageBox.Show(this,
            "Windseal is uninstalled." + (mods ? "" : "\n\nYour mods: " + s.ModsDir)
                + (rest.Count > 0 ? "\n\nStill in its folder: " + string.Join(", ", rest.Take(10)) + (rest.Count > 10 ? " and more" : "") : "")
                + (left.Count > 0 ? "\n\nIn use, so not removed:\n" + string.Join("\n", left.Take(6)) : ""),
            Text);
        Process.Start(Uninstall.Last(exe, home));
        Close();
    }
}
