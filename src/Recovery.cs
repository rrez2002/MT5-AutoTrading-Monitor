using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Mt5Monitor;

internal sealed class Options(string executable)
{
    const uint OptionsCommand = 0x8051;

    public VisitResult Visit(Observation target, bool enable)
    {
        nint frame = target.Frame;
        int pid = target.Pid!.Value;
        if (!Win.HasResource(executable, OptionsCommand, "Terminal Options, Ctrl+O\nOptions"))
            return new("UNKNOWN", "Unrecognized Options command");
        if (!Win.OwnedBy(frame, pid) || Win.Class(frame) != "MetaQuotes::MetaTrader::5.00" ||
            !Win.IsWindowEnabled(frame) || FindDialog(frame, pid) != 0 || !Win.Post(frame, 0x0111, OptionsCommand))
            return new("UNKNOWN", "Options unavailable or terminal busy");

        var wait = Stopwatch.StartNew();
        nint dialog;
        do
        {
            dialog = FindDialog(frame, pid);
            if (dialog != 0) break;
            Thread.Sleep(20);
        } while (wait.ElapsedMilliseconds < 1500);
        if (dialog == 0) return new("UNKNOWN", "Recovery unavailable: Options did not open");

        bool apply = false;
        try
        {
            wait.Restart();
            while (!Ready(dialog, frame, pid) && wait.ElapsedMilliseconds < 750) Thread.Sleep(25);
            if (!Ready(dialog, frame, pid)) return new("UNKNOWN", "Options not ready");
            nint tabs;
            int count;
            wait.Restart();
            do
            {
                tabs = UniqueChild(dialog, pid, 0x3020, "SysTabControl32", null);
                count = tabs == 0 ? 0 : Win.ReadControl(tabs, 0x1304) ?? 0;
                if (count > 0) break;
                Thread.Sleep(20);
            } while (wait.ElapsedMilliseconds < 300 && Ready(dialog, frame, pid));
            if (count is <= 0 or > 20)
                return new("UNKNOWN", "Recovery unavailable: Options tabs unrecognized");
            // TCM_SETCURFOCUS switches standard tabs with page notifications.
            int selected = Win.ReadControl(tabs, 0x130B) ?? -1;
            if (selected < 0 || selected >= count) return new("UNKNOWN", "Selected tab unrecognized");
            for (int i = 0; i < count; i++)
            {
                int index = (selected + i) % count;
                if (!Ready(dialog, frame, pid) || !Win.IsChild(dialog, tabs) ||
                    (i > 0 && !Win.Post(tabs, 0x1330, (uint)index)))
                    return new("UNKNOWN", "Options tab unavailable");
                wait.Restart();
                while (Win.ReadControl(tabs, 0x130B) != index)
                {
                    if (wait.ElapsedMilliseconds >= 400) return new("UNKNOWN", "Tab selection timed out");
                    Thread.Sleep(20);
                }
                nint check = UniqueChild(dialog, pid, 0x2845, "Button", "Allow algorithmic trading");
                if (check != 0)
                {
                    if (!Ready(dialog, frame, pid)) return new("UNKNOWN", "Options unavailable");
                    if (Win.ReadControl(check, 0x00F0) == 1) return new("ON", "Already on in terminal Options");
                    if (Win.ReadControl(check, 0x00F0) != 0 || !Win.IsWindowEnabled(check))
                        return new("UNKNOWN", "Indeterminate checkbox");
                    if (!enable)
                        return new("OFF", "Verification failed: Options still OFF");
                    nint ok = UniqueChild(dialog, pid, 1, "Button", "OK");
                    if (ok == 0 || !Win.IsWindowEnabled(ok) || !Ready(dialog, frame, pid) ||
                        !Win.IsChild(dialog, check) || !Win.OwnedBy(check, pid) ||
                        Win.ReadControl(check, 0x00F0) != 0 || !Win.SetChecked(check) ||
                        Win.ReadControl(check, 0x00F0) != 1 || !Ready(dialog, frame, pid))
                        return new("UNKNOWN", "Checkbox could not be set");
                    apply = Win.IsChild(dialog, ok) && Win.OwnedBy(ok, pid) && Win.Post(ok, 0x00F5, 0);
                    if (!apply) return new("UNKNOWN", "Recovery failed: Options could not be applied");
                    break;
                }
            }
            if (!apply) return new("UNKNOWN", "Recovery unavailable: Algo Trading checkbox unrecognized");
        }
        finally
        {
            if (!apply && IsDialog(dialog, frame, pid)) Win.Post(dialog, 0x0010, 0);
        }

        wait.Restart();
        while (IsDialog(dialog, frame, pid) && wait.ElapsedMilliseconds < 500) Thread.Sleep(20);
        return new("UNKNOWN", "Enable submitted", true);
    }

    static bool Ready(nint dialog, nint frame, int pid) =>
        IsDialog(dialog, frame, pid) && Win.IsWindowEnabled(dialog) && Win.IsWindowVisible(dialog) && !Win.IsWindowEnabled(frame);

    static bool IsDialog(nint window, nint frame, int pid) =>
        Win.OwnedBy(window, pid) && Win.GetWindow(window, 4) == frame &&
        Win.Class(window) == "#32770" && Win.Title(window) == "Options";

    static nint FindDialog(nint frame, int pid)
    {
        nint match = 0;
        Win.EnumWindows((w, _) =>
        {
            if (!IsDialog(w, frame, pid)) return true;
            match = w;
            return false;
        }, 0);
        return match;
    }

    static nint UniqueChild(nint dialog, int pid, int id, string windowClass, string? text)
    {
        var matches = new List<nint>();
        Win.EnumChildWindows(dialog, (w, _) =>
        {
            if (Win.OwnedBy(w, pid) && Win.IsWindowVisible(w) && Win.GetDlgCtrlID(w) == id &&
                Win.Class(w) == windowClass && (text == null || Win.ControlText(w) == text))
                matches.Add(w);
            return true;
        }, 0);
        return matches.Count == 1 ? matches[0] : 0;
    }
}

internal static partial class Win
{
    [DllImport("user32")] internal static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] internal static extern int GetDlgCtrlID(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool PostMessage(nint window, uint message, nuint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint window, StringBuilder buffer, int size);

    internal static bool Post(nint window, uint message, nuint value) => PostMessage(window, message, value, 0);
    internal static int? ReadControl(nint window, uint message) => QueryToolbar(window, message, 0);
    // BM_SETCHECK with BST_CHECKED is idempotent even if another actor enabled it.
    internal static bool SetChecked(nint window) => SendMessageTimeout(window, 0x00F1, 1, 0, 0x23, 100, out _) != 0;
    internal static string Title(nint window)
    {
        var buffer = new StringBuilder(128);
        GetWindowText(window, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    internal static string? ControlText(nint window)
    {
        const int Capacity = 128;
        nint buffer = Marshal.AllocHGlobal(Capacity * sizeof(char));
        try
        {
            return SendMessageTimeout(window, 0x000D, Capacity, buffer, 0x23, 100, out var length) != 0 && length < Capacity
                ? Marshal.PtrToStringUni(buffer, (int)length)
                : null;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
