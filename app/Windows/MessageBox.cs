using Native = System.Windows.Forms.MessageBox;
namespace WwmTool;

// Windows' message box, in Windseal's own window. It has that box's name and calls, so the code reads as usual,
// and the tests put their own in its place
static class MessageBox {
    public static DialogResult Show(string text, string caption) => Show(null, text, caption);

    public static DialogResult Show(IWin32Window owner, string text, string caption,
        MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton first = MessageBoxDefaultButton.Button1) {
        bool ask = buttons == MessageBoxButtons.YesNo;
        try {
            using var w = new AskWindow(caption, ask ? "Yes" : "OK", Array.Empty<(string, string, string[])>(), say: text,
                cancel: ask ? "No" : null, careful: first == MessageBoxDefaultButton.Button2, warning: icon == MessageBoxIcon.Warning);
            if (owner == null)
                w.StartPosition = FormStartPosition.CenterScreen;
            var answer = w.ShowDialog(owner);
            return !ask ? DialogResult.OK : answer == DialogResult.OK ? DialogResult.Yes : DialogResult.No;
        } catch (Exception e) {
            // the words have to reach the user even when our own window can't be made
            Log.Error("Couldn't show our own message box", e);
            return Native.Show(owner, text, caption, buttons, icon, first);
        }
    }
}
