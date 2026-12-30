using System.Text.RegularExpressions;
namespace WwmTool;

// Something the person has to know or do, in words meant for them. Anything else that's thrown is a fault, and goes to the log whole
public sealed class UserError : Exception {
    public UserError(string words, Exception because = null) : base(words, because) { }
}

// What a person gets to read when something fails. Windseal's own messages stay as they are; Windows' and .NET's about files are said
// in plain words, with the name of the file. The whole error goes to windseal.log
public static class Plain {
    const int InUse = 32, PartInUse = 33, DriveFull = 112, HandleDriveFull = 39;

    public static string Words(Exception e) {
        while (e is AggregateException && e.InnerException != null)
            e = e.InnerException;
        var at = Regex.Match(e.Message, "'(.+)'") is { Success: true } m ? m.Groups[1].Value : "";
        if (at.EndsWith(".new"))   // SafeFile's half; the person only knows the file itself
            at = at[..^4];
        var name = Path.GetFileName(at.TrimEnd('\\')) is { Length: > 0 } n ? "\"" + n + "\"" : "A file";
        return e switch {
            DirectoryNotFoundException or FileNotFoundException => name + " isn't there any more.",
            UnauthorizedAccessException when ReadOnly(at) => name + " is read-only, so it wasn't changed. In its Properties, untick Read-only, then try again.",
            UnauthorizedAccessException => name + " can't be changed. It's open in another program, or Windows doesn't let you write there.",
            IOException => (e.HResult & 0xFFFF) switch {
                InUse or PartInUse => name + " is open in another program. Close that and try again.",
                DriveFull or HandleDriveFull => "The drive is full. Make some room, then try again.",
                _ => e.Message
            },
            UserError or OperationCanceledException or System.ComponentModel.Win32Exception => e.Message,
            _ => "Something went wrong inside Windseal. Tools, Logs and report, has the details."
        };
    }

    static bool ReadOnly(string f) => File.Exists(f) && (File.GetAttributes(f) & FileAttributes.ReadOnly) != 0;
}
