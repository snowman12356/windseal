using System.Text.Json;
namespace WwmTool;

// A set: a folder with the pictures and the shape of something from the game, or a mod's pictures
public static class Sets {
    public static bool HasSet(string d) => Cards(d).Any() || File.Exists(Shapes.Out(d));
    public static IEnumerable<string> Cards(string d) => Directory.GetFiles(d, "*.json").Where(j => File.Exists(Path.ChangeExtension(j, ".png"))).OrderBy(x => x);

    // things with one and the same colour picture, such as a thing and how the game draws it far away. An edited colour picture of one is for all of a group
    static string Note(string set) => Path.Combine(set, "same picture.json");

    public static void SaveSame(string set, List<List<string>> groups) => SafeFile.Write(Note(set), JsonSerializer.Serialize(groups));

    public static List<List<uint>> Same(string set) {
        try {
            if (set != null && File.Exists(Note(set)))
                return JsonSerializer.Deserialize<List<List<string>>>(File.ReadAllText(Note(set))).Select(g => g.Select(x => Convert.ToUInt32(x, 16)).ToList()).ToList();
        } catch (Exception e) when (e is JsonException or IOException or FormatException or OverflowException or ArgumentException or NullReferenceException) { Log.Once("Couldn't read which things share a picture in " + set, e); }
        return new();
    }
}
