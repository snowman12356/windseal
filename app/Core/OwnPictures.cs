using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
namespace WwmTool;

// The pictures behind the pages. The person's own ones are copies in "My backgrounds", so the originals can be moved or deleted
public static class OwnPictures {
    public static readonly string[] Places = { "Play", "My mods, Library", "Make a mod", "Tools" };
    public static string Dir => Path.Combine(Settings.Home, "My backgrounds");
    public static string Own(int place) => Path.Combine(Dir, place + 1 + ".jpg");

    // the ones beside Windseal, in the order of their names
    static string[] Usual() {
        var d = Path.Combine(Settings.Home, "Backgrounds");
        return Directory.Exists(d) ? Directory.GetFiles(d).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png")
            .Order(StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
    }

    public static string UsualFor(int place) => Usual() is { Length: > 0 } l ? l[place % l.Length] : null;
    public static string For(int place) => File.Exists(Own(place)) ? Own(place) : UsualFor(place);

    public static bool Unreadable(Exception e) => e is IOException or UnauthorizedAccessException or OutOfMemoryException or ArgumentException
        or System.Runtime.InteropServices.ExternalException;

    // read whole, so the file stays free to be replaced
    public static Image Open(string file) => Image.FromStream(new MemoryStream(File.ReadAllBytes(file)));

    // what fills this screen without being stretched
    public static Size Best(Rectangle screen) => new(Math.Max(1920, screen.Width), Math.Max(1080, screen.Height));
    public static bool Small(Size picture, Size best) => Math.Max(best.Width / (float)picture.Width, best.Height / (float)picture.Height) > 1.5f;

    // a copy no larger than a 4K screen needs, without what a photo says about where and when it was taken
    public static void Use(int place, string file) {
        using var from = Open(file);
        float k = Math.Min(1, Math.Max(3840f / from.Width, 2160f / from.Height));
        using var to = new Bitmap(Math.Max(1, (int)(from.Width * k)), Math.Max(1, (int)(from.Height * k)), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(to)) {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(from, 0, 0, to.Width, to.Height);
        }
        Directory.CreateDirectory(Dir);
        using var how = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L) } };
        SafeFile.Make(Own(place), s => to.Save(s, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), how));
    }

    public static void Reset(int place) => File.Delete(Own(place));
}
