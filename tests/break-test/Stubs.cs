// stand-ins picked up ahead of the real classes because they share the app's namespace: no sounds, no clipboard, nothing launched
using SD = System.Diagnostics;
using SW = System.Windows.Forms;
namespace WwmTool;

public static class Bot {
    public static bool Real;   // programs are started for real
    public static List<string> Log = new();
    public static List<string> Boxes = new();
    public static List<string> Started = new();
    public static string Clip;
    public static Func<string, SW.MessageBoxButtons, DialogResult> OnBox = (t, b) => b == SW.MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
    public static Queue<string[]> Files = new();
    public static Func<string, string[]> OnFile = null;
    public static Action<Form> OnForm = null;
    public static string[] Pick(string what) {
        var r = Files.Count > 0 ? Files.Dequeue() : OnFile?.Invoke(what);
        Log.Add("file dialog " + what + " -> " + (r == null ? "cancel" : string.Join("|", r)));
        return r;
    }
}

public static class MessageBox {
    static DialogResult Go(string t, SW.MessageBoxButtons b) {
        Bot.Boxes.Add(t);
        Bot.Log.Add("box " + t.Replace("\n", " / "));
        if (Bot.Boxes.Count > 20000)
            Environment.FailFast("endless boxes");
        return Bot.OnBox(t, b);
    }
    public static DialogResult Show(string t, string c) => Go(t, SW.MessageBoxButtons.OK);
    public static DialogResult Show(IWin32Window o, string t, string c) => Go(t, SW.MessageBoxButtons.OK);
    public static DialogResult Show(IWin32Window o, string t, string c, SW.MessageBoxButtons b, SW.MessageBoxIcon i) => Go(t, b);
    public static DialogResult Show(IWin32Window o, string t, string c, SW.MessageBoxButtons b, SW.MessageBoxIcon i, SW.MessageBoxDefaultButton d) => Go(t, b);
}

public static class Clipboard {
    public static void SetText(string t) {
        if (string.IsNullOrEmpty(t))
            throw new ArgumentNullException();
        Bot.Clip = t;
    }
}

public static class Process {
    public static SD.Process Start(SD.ProcessStartInfo i) {
        if (Bot.Real || Path.GetFileName(i.FileName).Equals("7z.exe", StringComparison.OrdinalIgnoreCase))
            return SD.Process.Start(i);
        Bot.Started.Add(i.FileName + " " + string.Join(" ", i.ArgumentList));
        if (!i.FileName.StartsWith("steam:") && !File.Exists(i.FileName) && !Directory.Exists(i.FileName))
            throw new System.ComponentModel.Win32Exception(2);
        return null;
    }
    public static SD.Process[] GetProcessesByName(string n) => SD.Process.GetProcessesByName(n);
    public static SD.Process GetProcessById(int n) => SD.Process.GetProcessById(n);
}

public class OpenFileDialog : IDisposable {
    readonly SW.OpenFileDialog real = new();
    public string Filter {
        set => real.Filter = value;
    }
    public string Title { get; set; } = "";
    public bool Multiselect;
    public string FileName = "";
    public string[] FileNames = Array.Empty<string>();
    public DialogResult ShowDialog(IWin32Window o) {
        var r = Bot.Pick("open " + Title + " " + real.Filter);
        if (r == null)
            return DialogResult.Cancel;
        FileName = r[0];
        FileNames = Multiselect ? r : new[] { r[0] };
        return DialogResult.OK;
    }
    public void Dispose() => real.Dispose();
}
public class SaveFileDialog : IDisposable {
    readonly SW.SaveFileDialog real = new();
    public string Filter {
        set => real.Filter = value;
    }
    public string FileName { get; set; } = "";
    public DialogResult ShowDialog(IWin32Window o) {
        var r = Bot.Pick("save " + FileName);
        if (r == null)
            return DialogResult.Cancel;
        FileName = r[0];
        return DialogResult.OK;
    }
    public void Dispose() => real.Dispose();
}
public class FolderBrowserDialog : IDisposable {
    public string Description { get; set; }
    public bool UseDescriptionForTitle, ShowNewFolderButton;
    public string SelectedPath = "";
    public DialogResult ShowDialog(IWin32Window o) {
        var r = Bot.Pick("folder " + Description);
        if (r == null)
            return DialogResult.Cancel;
        SelectedPath = r[0];
        return DialogResult.OK;
    }
    public void Dispose() {
    }
}
