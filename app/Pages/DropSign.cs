using System.Text.RegularExpressions;
namespace WwmTool;

public partial class MainForm {
    readonly DropSign sign = new() { Dock = DockStyle.None };
    static bool IsMod(string f) => Directory.Exists(f) || Regex.IsMatch(f, @"\.(zip|rar|7z)$", RegexOptions.IgnoreCase);
    static bool IsPicture(string f) => Regex.IsMatch(f, @"\.(png|jpe?g|bmp)$", RegexOptions.IgnoreCase);

    DragDropEffects DragSeen(string[] files) {
        if (files == null || files.Length == 0 || jobs.Working)
            return DragDropEffects.None;
        // on the library a picture goes onto the thing under the mouse, so the page has to stay visible
        if (On("Library") && files.All(IsPicture)) {
            sign.Visible = false;
            return DragDropEffects.Copy;
        }
        var mods = files.Where(IsMod).ToList();
        bool shape = files.Any(f => f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));
        sign.Bounds = body.Bounds;
        if (mods.Count > 0)
            sign.Say(mods.Count == 1 ? "Drop your mod here" : "Drop your " + mods.Count + " mods here",
                string.Join("\n", mods.Take(3).Select(f => Path.GetFileName(f.TrimEnd('\\')))) + (mods.Count > 3 ? "\nand " + (mods.Count - 3) + " more" : ""),
                true);
        else if (shape)
            sign.Say("Drop your shape here", "", true);
        else {
            sign.Say("That isn't a mod", files.All(IsPicture) ? "Drop pictures on the Library" : ".zip, .rar, .7z or a folder", false);
            return DragDropEffects.None;
        }
        return DragDropEffects.Copy;
    }

    void WireDrop() {
        Controls.Add(sign);
        DragLeave += (_, _) => sign.Visible = false;
    }
}
