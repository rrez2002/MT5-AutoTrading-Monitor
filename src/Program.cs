using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mt5Monitor;

internal record Settings(string TerminalPath, string? DataFolder = null, int PollMilliseconds = 350);
internal record Report(string GlobalState, string StateSource, string Mode, Observation Target, JournalEvent? LastJournalEvent, string JournalStatus, string? Recovery);
internal static class Program
{
    static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MT5-AutoTrading-Monitor");
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    static int Main(string[] args)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires a Windows interactive session.");
            string config = Path.Combine(Home, "config.json");
            bool once = false;
            for (int i = 0; i < args.Length; i++)
                if (args[i] == "--once") once = true;
                else if (args[i] == "--config" && i + 1 < args.Length) config = args[++i];
                else throw new ArgumentException("Usage: MT5-AutoTrading-Monitor.exe [--config file] [--once]");
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(config), Json) ?? throw new InvalidDataException("Empty configuration.");
            if (!Path.IsPathFullyQualified(settings.TerminalPath) || !string.Equals(Path.GetFileName(settings.TerminalPath), "terminal64.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("TerminalPath must be the absolute path of terminal64.exe.");
            if (settings.PollMilliseconds is < 250 or > 500) throw new InvalidDataException("PollMilliseconds must be 250–500.");
            if (settings.DataFolder != null && !Path.IsPathFullyQualified(settings.DataFolder)) throw new InvalidDataException("DataFolder must be an absolute path.");
            string path = Path.GetFullPath(settings.TerminalPath);
            string? folder = settings.DataFolder is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(settings.DataFolder));
            var terminal = new Terminal(path);
            var journal = new Journal(folder, path);
            var recovery = new Recovery(new Options(path).Visit);
            string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];
            using var mutex = new Mutex(false, @"Local\MT5-AutoTrading-Monitor-" + id);
            if (!once)
            {
                try { if (!mutex.WaitOne(0)) return 0; }
                catch (AbandonedMutexException) { /* Previous worker stopped. */ }
                Directory.CreateDirectory(Home);
            }
            Report? previous = null;
            string log = Path.Combine(Home, id + ".jsonl");
            do
            {
                Observation observation;
                try { observation = terminal.Read(); }
                catch (Exception e) when (Recoverable(e)) { observation = new("UNAVAILABLE", null, null, "UNKNOWN", e.GetType().Name); }
                (JournalEvent? Event, string Status) history;
                try { history = journal.Read(observation); }
                catch (Exception e) when (Recoverable(e)) { history = (null, "Journal unavailable: " + e.GetType().Name); }
                var state = recovery.Check(observation, history.Event, Environment.TickCount64, DateTime.Now, once);
                var report = new Report(state.GlobalState, state.Source, once ? "MONITOR_ONLY" : "AUTO_RECOVERY", observation, history.Event, history.Status, state.Result);
                if (report != previous)
                {
                    string line = JsonSerializer.Serialize(new { Time = DateTimeOffset.Now, TerminalPath = path, Report = report });
                    if (once) { Console.WriteLine(line); return 0; }
                    if (File.Exists(log) && new FileInfo(log).Length >= 1024 * 1024) File.Move(log, log + ".1", true);
                    File.AppendAllText(log, line + Environment.NewLine);
                    previous = report;
                }
                Thread.Sleep(settings.PollMilliseconds);
            } while (true);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            try
            {
                Directory.CreateDirectory(Home);
                File.WriteAllText(Path.Combine(Home, "last-error.txt"), DateTimeOffset.Now + " " + e.Message + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return 1;
        }
    }
    static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException;
}
