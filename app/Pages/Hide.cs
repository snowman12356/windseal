namespace WwmTool;

public partial class MainForm {
    // whole things, straight from step 1
    async Task HideIt(List<uint> l) {
        if (l.Count == 0)
            throw new Exception("Pick something in the list first.");
        Found(l);
        Hiding.Free(s, l);
        var named = l.Count == 1 && s.Names.TryGetValue(l[0].ToString("x8"), out var n) ? n : l.Count == 1 ? l[0].ToString("x8") : l.Count + " things";
        var a = AskFor(this, "Hide " + named, "Hide it", ("Name for the mod", "Hide " + named, null));
        if (a == null)
            return;
        string got = null;
        await Work(() => got = Hiding.Make(s, a[0], l));
        finder = null;
        blink.Clear();
        if (live)
            hunter.Blink(_ => false);
        Mark(new());
        await Changed();
        Tick();
        Say("Hidden. To get it back, turn off \"" + (got.Length > 30 ? IniText.Cut(got, 29) + "…" : got) + "\".");
    }

    // some pieces, in step 2
    void HideParts() {
        if (setDir == null)
            return;
        using var w = new HideWindow(setDir);
        if (w.ShowDialog(this) != DialogResult.OK)
            return;
        Hiding.Save(setDir, w.View.Result());
        LookAtHidden();
    }

    void LookAtHidden() {
        int n = Hiding.Load(setDir).Count;
        hideParts.Text = n > 0 ? "Hide parts…  (on)" : "Hide parts…";
        hideParts.ForeColor = n > 0 ? Ui.Hot : Ui.Fg;
    }
}
