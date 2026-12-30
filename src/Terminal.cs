using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Mt5Monitor;

internal record Observation(string Availability, int? Pid, long? Started, string Toolbar, string Detail)
{
    internal nint Frame { get; init; }
}

internal sealed class Terminal(string path)
{
    // Candidate only. Check the executable resource and unique live toolbar membership.
    const uint AlgoCommand = 0x8053;
    (int, long)? generation;
    bool verified;

    public Observation Read()
    {
        var matches = new List<(int Id, long Start)>();
        bool inaccessible = false;
        using var self = Process.GetCurrentProcess();
        int session = self.SessionId;
        foreach (var candidate in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        {
            using (candidate)
            try
            {
                if (candidate.SessionId != session) continue;
                using var handle = Win.OpenProcess(0x1000, false, candidate.Id);
                var buffer = new StringBuilder(32768);
                int size = buffer.Capacity;
                if (handle.IsInvalid || !Win.QueryFullProcessImageName(handle, 0, buffer, ref size))
                {
                    inaccessible = true;
                    continue;
                }
                if (string.Equals(buffer.ToString(), path, StringComparison.OrdinalIgnoreCase))
                    matches.Add((candidate.Id, candidate.StartTime.ToUniversalTime().Ticks));
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                inaccessible = true;
            }
        }
        if (inaccessible || matches.Count != 1)
        {
            generation = null;
            return new(inaccessible ? "UNAVAILABLE" : matches.Count == 0 ? "CLOSED" : "AMBIGUOUS",
                null, null, "UNKNOWN", inaccessible ? "Process identity unavailable" : "Exact installation matches: " + matches.Count);
        }

        var target = matches[0];
        nint frame = 0;
        Observation Result(string indicator, string detail) => new("RUNNING", target.Id, target.Start, indicator, detail) { Frame = frame };
        if (generation != target)
        {
            verified = Win.IdentifiesAlgoTrading(path, AlgoCommand);
            generation = target;
        }
        var frames = new List<nint>();
        if (!Win.EnumWindows((w, _) =>
        {
            if (Win.OwnedBy(w, target.Id) && Win.Class(w) == "MetaQuotes::MetaTrader::5.00" && Win.GetWindow(w, 4) == 0)
                frames.Add(w);
            return true;
        }, 0) || frames.Count != 1) return Result("UNKNOWN", "Main window missing or ambiguous");
        if (!Win.IsWindowEnabled(frames[0])) return Result("UNKNOWN", "Main window disabled or modal");
        frame = frames[0];
        if (!verified) return Result("UNKNOWN", "Unrecognized Algo Trading command resource");
        var bars = new List<nint>();
        bool timedOut = false;
        Win.EnumChildWindows(frame, (w, _) =>
        {
            if (!Win.OwnedBy(w, target.Id) || Win.Class(w) != "ToolbarWindow32") return true;
            int? index = Win.QueryToolbar(w, 0x419, AlgoCommand); // TB_COMMANDTOINDEX
            if (!index.HasValue) timedOut = true;
            if (index >= 0) bars.Add(w);
            return true;
        }, 0);
        if (timedOut || bars.Count != 1) return Result("UNKNOWN", "Toolbar missing, ambiguous or unresponsive");
        var bar = bars[0];
        int? state = Win.QueryToolbar(bar, 0x412, AlgoCommand); // TB_GETSTATE
        if (state is null or < 0 or > 255 || (state.Value & 0x04) == 0 || (state.Value & 0x1A) != 0 ||
            !Win.IsChild(frame, bar) || !Win.OwnedBy(frame, target.Id) || !Win.OwnedBy(bar, target.Id) ||
            !Win.IsWindowEnabled(frame))
            return Result("UNKNOWN", "Toolbar unavailable or indeterminate");
        return Result((state.Value & 1) != 0 ? "CHECKED" : "UNCHECKED", "Displayed check mark can lag terminal state");
    }
}

internal static partial class Win
{
    internal delegate bool Visitor(nint window, nint context);
    [DllImport("kernel32")] internal static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] internal static extern bool QueryFullProcessImageName(SafeProcessHandle h, int flags, StringBuilder text, ref int size);
    [DllImport("user32")] internal static extern bool EnumWindows(Visitor callback, nint context);
    [DllImport("user32")] internal static extern bool EnumChildWindows(nint parent, Visitor callback, nint context);
    [DllImport("user32")] internal static extern bool IsWindowEnabled(nint window);
    [DllImport("user32")] internal static extern bool IsChild(nint parent, nint child);
    [DllImport("user32")] internal static extern nint GetWindow(nint window, uint command);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, StringBuilder name, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint SendMessageTimeout(nint window, uint message, nuint w, nint l, uint flags, uint ms, out nuint result);

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint LoadLibraryEx(string path, nint reserved, uint flags);
    [DllImport("kernel32")] static extern bool FreeLibrary(nint module);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int LoadString(nint module, uint id, StringBuilder text, int size);

    internal static bool IdentifiesAlgoTrading(string executable, uint id)
        => HasResource(executable, id, "Allow or prohibit Algo Trading, Ctrl+E\nAlgo Trading");

    internal static bool HasResource(string executable, uint id, string expected)
    {
        // Resource-only mapping. Never execute terminal code in the monitor.
        nint module = LoadLibraryEx(executable, 0, 0x02 | 0x20);
        if (module == 0) return false;
        try
        {
            var text = new StringBuilder(256);
            return LoadString(module, id, text, text.Capacity) > 0 &&
                text.ToString() == expected;
        }
        finally { FreeLibrary(module); }
    }

    internal static bool OwnedBy(nint window, int pid) => GetWindowThreadProcessId(window, out uint owner) != 0 && owner == pid;
    internal static string Class(nint window)
    {
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }
    internal static int? QueryToolbar(nint window, uint query, uint command)
        => SendMessageTimeout(window, query, command, 0, 0x23, 100, out var value) == 0 ? null : unchecked((int)value);
}
