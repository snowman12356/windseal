using System.Text;
namespace WwmTool;

// The licence, credits and warnings. They're inside the program too, so they stay with it wherever it's copied
public static class Legal {
    public static readonly (string name, string file)[] Pages = { ("Licence", "LICENSE.txt"), ("Credits", "CREDITS.txt"), ("Warnings", "WARNING.txt"),
        ("Apache 2.0 (AntdUI)", "Apache-2.0.txt"), ("Ms-PL (SVG.NET)", "Ms-PL.txt"), ("MIT (.NET and others)", "MIT.txt"),
        ("GPL 3.0 (mod loader, Blender script)", "GPL-3.0.txt"), ("SIL Open Font 1.1 (XiaoWei)", "OFL.txt") };

    public static string Text(string file) {
        using var s = typeof(Legal).Assembly.GetManifestResourceStream(file) ?? throw new UserError(file + " is missing from this copy of Windseal.");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }
}
