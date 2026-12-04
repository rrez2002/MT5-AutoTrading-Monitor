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
    Check(reader.Read(target with { Pid = 2, Started = DateTime.UtcNow.AddSeconds(2).Ticks }).Event == null, "Restart isolation");
    Check(reader.Read(target with { Pid = null, Started = null }).Event == null, "Closed isolation");
    Check(new Journal(folder, Path.Combine(folder, "other", "terminal64.exe")).Read(target).Event == null, "Unbound folder");
    Console.WriteLine("Passed seven terminal Journal checks.");
}
finally { root.Delete(true); }
