using System.Globalization;
using System.Text;
using Mt5Monitor;

var root = Directory.CreateTempSubdirectory("mt5-journal-checks");
try
{
    var folder = root.FullName;
    var logs = Directory.CreateDirectory(Path.Combine(folder, "logs"));
    var terminal = Path.Combine(folder, "terminal64.exe");
    var file = Path.Combine(logs.FullName, DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
    var time = DateTime.Now.AddMilliseconds(-1);
    var stamp = time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    var target = new Observation("RUNNING", 1, time.AddSeconds(-1).ToUniversalTime().Ticks, "UNKNOWN", "");
    var reader = new Journal(folder, terminal);
    void Add(string s) => File.AppendAllText(file, s, Encoding.Unicode);
    void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    Add($"AA\t0\t{stamp}\tExperts\tautomated trading is enabled\r");
    Check(reader.Read(target).Event == null, "Partial line");
    Add("\n");
    Check(reader.Read(target).Event?.State == "ON", "Enabled event");
    Add($"AA\t0\t{stamp}\tA chart EA\tautomated trading is disabled\r\n");
    Check(reader.Read(target).Event?.State == "ON", "Source filter");
    Add($"AA\t0\t{stamp}\tExperts\tautomated trading is disabled\r\n");
    Check(reader.Read(target).Event?.State == "OFF", "Disabled event");
    var older = time.AddMilliseconds(-1).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    Add($"AA\t0\t{older}\tExperts\tautomated trading is enabled\r\n");
    Check(reader.Read(target).Event?.State == "OFF", "Out-of-order event");
    Add($"AA\t0\t{stamp}\tExperts\tautomated trading is enabled\r\n");
    Add($"AA\t0\t{stamp}\tExperts\tautomated trading is disabled because account changed\r\n");
    Check(reader.Read(target).Event?.State == "OFF", "Disable reason");
    Check(reader.Read(target with { Pid = 2, Started = DateTime.UtcNow.AddSeconds(2).Ticks }).Event == null, "Restart isolation");
    Check(reader.Read(target with { Pid = null, Started = null }).Event == null, "Closed isolation");
    Check(new Journal(folder, Path.Combine(folder, "other", "terminal64.exe")).Read(target).Event == null, "Unbound folder");
    Console.WriteLine("Passed nine terminal Journal checks.");
}
finally { root.Delete(true); }

var start = DateTime.Now;
var off = new JournalEvent(start.AddSeconds(-1), "OFF");
var on = new JournalEvent(start, "ON");
var running = new Observation("RUNNING", 42, 1, "UNCHECKED", "") { Frame = 123 };
var enabled = running with { Toolbar = "CHECKED" };
var missing = running with { Toolbar = "UNKNOWN" };
var calls = new List<bool>();
var answers = new Queue<VisitResult>();
var guard = new Recovery((_, enable) => { calls.Add(enable); return answers.Dequeue(); });
Reading Poll(Observation t, long ms, JournalEvent? e = null) => guard.Check(t, e, ms, start.AddMilliseconds(ms));
void Assert(bool ok, string name) { if (!ok) throw new Exception(name); }

Assert(guard.Check(running, off, 0, start, true).GlobalState == "OFF" && calls.Count == 0, "Read only");
running = running with { Started = 2 };
enabled = enabled with { Started = 2 };
Assert(Poll(running, 0).GlobalState == "UNKNOWN", "Debounce");
answers.Enqueue(new("UNKNOWN", "Sent", true));
answers.Enqueue(new("ON", "Checked"));
var verified = Poll(running, 350);
Assert(verified.GlobalState == "ON" && verified.Source == "Options" &&
    verified.Result == "Enabled and verified in terminal Options" && calls.SequenceEqual(new[] { true, false }), "Verify by reopening");
Assert(Poll(running, 700, off).GlobalState == "UNKNOWN", "Stale toolbar");
Poll(enabled, 1050);
Assert(Poll(enabled, 1400, off).GlobalState == "ON", "Delayed OFF ignored");
Assert(calls.Count == 2, "No replay");

calls.Clear();
answers.Enqueue(new("UNKNOWN", "Busy"));
answers.Enqueue(new("UNKNOWN", "Busy"));
Poll(missing, 2000, off);
Poll(missing, 3000, off);
Poll(missing, 16999, off);
Assert(calls.Count == 1, "New generation resets cooldown and accepts Journal without toolbar");
for (int i = 17000; i < 200000; i += 350) Poll(missing, i, off);
Assert(calls.Count == 2, "Bounded retry");

calls.Clear();
var noFrame = missing with { Started = 3, Frame = 0 };
Poll(noFrame, 0, off);
Assert(Poll(noFrame, 45000, off).Result == "Recovery timed out", "Deadline");
Poll(noFrame with { Frame = 123 }, 46000, off);
Assert(calls.Count == 0, "Expired request");
Poll(noFrame with { Started = 4 }, 0, off);
Poll(enabled with { Started = 4 }, 350, on);
Assert(calls.Count == 0, "Later ON cancels pending");

answers.Enqueue(new("UNKNOWN", "Sent", true));
answers.Enqueue(new("UNKNOWN", "Busy"));
answers.Enqueue(new("OFF", "Still off"));
var restarted = enabled with { Started = 5 };
Assert(Poll(restarted, 0, off).GlobalState == "UNKNOWN", "Submission is not success");
Assert(Poll(restarted, 15000, off).GlobalState == "OFF", "Verification failure");
Assert(calls.SequenceEqual(new[] { true, false, false }), "Only retry verification");
calls.Clear();
answers.Enqueue(new("ON", "Already on"));
var stale = enabled with { Started = 6 };
Assert(Poll(stale, 0, off).Result == "Already on", "Historical OFF checks Options");
Poll(stale, 20000, off);
Assert(calls.Count == 1, "Historical OFF not replayed");
Assert(Poll(stale with { Pid = null, Started = null }, 21000).GlobalState == "UNKNOWN", "Closed");
Assert(Poll(stale with { Started = 7 }, 22000).Result == null, "No stale success after restart");
Console.WriteLine("Recovery policy checks passed.");
