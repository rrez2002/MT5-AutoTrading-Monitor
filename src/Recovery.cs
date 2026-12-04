using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Mt5Monitor;

internal sealed class Recovery(string executable)
{
    const uint OptionsCommand = 0x8051;
    (int?, long?) process;
    JournalEvent? handledEvent;
    bool toolbarOff;
    int attempts;
    long nextAttempt;
    bool supported;
    string? result;

    public string? Check(Observation target, JournalEvent? journal)
    {
        if (process != (target.Pid, target.Started))
        {
            process = (target.Pid, target.Started);
            handledEvent = null;
            toolbarOff = false;
            attempts = 0;
            result = null;
            supported = target.Pid.HasValue &&
                Win.HasResource(executable, OptionsCommand, "Terminal Options, Ctrl+O\nOptions");
        }

        bool newOffEvent = journal is { State: "OFF" } && journal != handledEvent;
        if (target.Toolbar == "CHECKED" && !newOffEvent) toolbarOff = false;
        if ((target.Toolbar == "UNCHECKED" && !toolbarOff) || newOffEvent)
        {
            toolbarOff |= target.Toolbar == "UNCHECKED";
            if (newOffEvent) handledEvent = journal;
            attempts = 2;
            result = "Recovery pending";
        }
        if (attempts == 0) return result;
        if (!supported)
        {
            attempts = 0;
            return result = "Recovery unavailable: unrecognized Options command";
        }
        if (target.Pid is not int pid || !CanOpen(target.Frame, pid))
            return result = "Waiting for restored, active MT5 window";
        if (Environment.TickCount64 < nextAttempt) return result;

        attempts--;
        nextAttempt = Environment.TickCount64 + 15000;
        result = Visit(target.Frame, pid, true);
        if (result == "Applied")
        {
            result = Visit(target.Frame, pid, false) == "Already on"
                ? "Enabled and verified in terminal Options"
                : "Enable submitted; Options verification unavailable";
            // The first attempt may already have applied the setting.
            attempts = 0;
        }
        if (result == "Already on" || result.StartsWith("Enable submitted", StringComparison.Ordinal)) attempts = 0;
        return result;
    }

    static bool CanOpen(nint frame, int pid) =>
        frame != 0 && Win.OwnedBy(frame, pid) && !Win.IsIconic(frame) &&
        Win.IsWindowEnabled(frame) && Win.GetForegroundWindow() == frame;

    static string Visit(nint frame, int pid, bool enable)
    {
        if (!CanOpen(frame, pid) || FindDialog(frame, pid) != 0 || !Win.Post(frame, 0x0111, OptionsCommand))
            return "Recovery unavailable: Options could not be opened";

        var wait = Stopwatch.StartNew();
        nint dialog;
        do
        {
            dialog = FindDialog(frame, pid);
            if (dialog != 0) break;
            Thread.Sleep(20);
        } while (wait.ElapsedMilliseconds < 750);
        if (dialog == 0) return "Recovery unavailable: Options did not open";

        bool apply = false;
        try
        {
            if (!ActiveDialog(dialog, frame, pid)) return "Recovery deferred: Options lost focus";
            nint tabs;
            int count;
            wait.Restart();
            do
            {
                tabs = UniqueChild(dialog, pid, 0x3020, "SysTabControl32", null);
                count = tabs == 0 ? 0 : Win.ReadControl(tabs, 0x1304) ?? 0;
                if (count > 0) break;
                Thread.Sleep(20);
            } while (wait.ElapsedMilliseconds < 300 && ActiveDialog(dialog, frame, pid));
            if (count is <= 0 or > 20)
                return "Recovery unavailable: Options tabs unrecognized";
            // Left/Right drive the native tab notifications that switch pages.
            int selected = Win.ReadControl(tabs, 0x130B) ?? -1;
            if (selected < 0 || selected >= count) return "Recovery unavailable: selected tab unrecognized";
            for (int i = 0; i < selected; i++)
            {
                if (!ActiveDialog(dialog, frame, pid) || !Win.Post(tabs, 0x0100, 0x25))
                    return "Recovery unavailable: tab selection failed";
                Thread.Sleep(20);
            }
            for (int i = 0; i < count; i++)
            {
                if (!ActiveDialog(dialog, frame, pid)) return "Recovery deferred: Options lost focus";
                nint check = UniqueChild(dialog, pid, 0x2845, "Button", "Allow algorithmic trading");
                if (check != 0)
                {
                    if (Win.ReadControl(check, 0x00F0) == 1) return "Already on";
                    if (!enable || Win.ReadControl(check, 0x00F0) != 0 || !Win.IsWindowEnabled(check))
                        return "Recovery unavailable: checkbox state could not be verified";
                    nint ok = UniqueChild(dialog, pid, 1, "Button", "OK");
                    if (ok == 0 || !Win.IsWindowEnabled(ok) || !ActiveDialog(dialog, frame, pid) ||
                        Win.ReadControl(check, 0x00F0) != 0 || !Win.Click(check) ||
                        Win.ReadControl(check, 0x00F0) != 1 || !ActiveDialog(dialog, frame, pid))
                        return "Recovery failed: checkbox could not be set";
                    apply = Win.Post(ok, 0x00F5, 0);
                    if (!apply) return "Recovery failed: Options could not be applied";
                    break;
                }
                if (!Win.Post(tabs, 0x0100, 0x27)) break;
                Thread.Sleep(25);
            }
            if (!apply) return "Recovery unavailable: Algo Trading checkbox unrecognized";
        }
        finally
        {
            if (!apply && IsDialog(dialog, frame, pid)) Win.Post(dialog, 0x0010, 0);
        }

        wait.Restart();
        while (IsDialog(dialog, frame, pid) && wait.ElapsedMilliseconds < 500) Thread.Sleep(20);
        return IsDialog(dialog, frame, pid) ? "Enable submitted; Options did not close" : "Applied";
    }

    static bool ActiveDialog(nint dialog, nint frame, int pid) =>
        IsDialog(dialog, frame, pid) && !Win.IsIconic(frame) && Win.GetForegroundWindow() == dialog;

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
    [DllImport("user32")] internal static extern bool IsIconic(nint window);
    [DllImport("user32")] internal static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] internal static extern int GetDlgCtrlID(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool PostMessage(nint window, uint message, nuint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint window, StringBuilder buffer, int size);

    internal static bool Post(nint window, uint message, nuint value) => PostMessage(window, message, value, 0);
    internal static int? ReadControl(nint window, uint message) => QueryToolbar(window, message, 0);
    internal static bool Click(nint window) => SendMessageTimeout(window, 0x00F5, 0, 0, 0x23, 100, out _) != 0;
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
