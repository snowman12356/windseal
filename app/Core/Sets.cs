namespace WwmTool;

// A set: a folder with the pictures and the shape of something from the game, or a mod's pictures
public static class Sets {
    public static bool HasSet(string d) => Cards(d).Any() || File.Exists(Shapes.Out(d));
    public static IEnumerable<string> Cards(string d) => Directory.GetFiles(d, "*.json").Where(j => File.Exists(Path.ChangeExtension(j, ".png"))).OrderBy(x => x);
}
