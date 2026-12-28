namespace WwmTool;

public partial class MainForm {
    readonly KeyPane pane = new();

    // opens on a click; while it's open it follows whichever mod is selected
    void ShowKeys(bool open) {
        if (!open && !pane.Visible)
            return;
        if (mg.CurrentRow?.Tag is Mod m)
            pane.Show(m, ModKeys.Read(s, m));
        else
            pane.Shut();
    }

    async Task ChangeKey(ModKey k, string raw) {
        var m = mods.FirstOrDefault(x => x.Dir.Equals(pane.Shown, StringComparison.OrdinalIgnoreCase));
        if (m == null)
            return;
        var press = Mods.Nice(raw);
        var used = mods.Where(o => o.On && o != m && o.RawKeys.Contains(press, StringComparer.OrdinalIgnoreCase)).Select(o => "\"" + o.Name + "\"").ToList();
        if (ModKeys.Read(s, m).Any(x => (x.File != k.File || x.Line != k.Line) && x.Press.Equals(press, StringComparison.OrdinalIgnoreCase)))
            used.Insert(0, "another setting of this mod");
        if (used.Count > 0 && !Ask(press + " is already used by " + string.Join(" and ", used) + ". Use it anyway?"))
            return;
        await Work(() => ModKeys.Change(m, k, raw));
        await Reload();
        pane.Note(m.Dir, "Saved" + (KeyNames.Common(raw) ? ". The game may use " + press + " too." : ""));
        LoadMods(m.Dir);
    }
}
