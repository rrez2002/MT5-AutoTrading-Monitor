using System.Globalization;
using System.Text;

namespace Mt5Monitor;

internal record JournalEvent(DateTime LocalTime, string State);

// Read only the terminal's own daily Journal. A buffered event describes the past.
internal sealed class Journal(string? folder, string terminal)
{
    const int MaxRead = 256 * 1024;
    string? lastFile;
    (int?, long?) process;
    long offset;
    JournalEvent? latest;
    bool bound;

    public (JournalEvent? Event, string Status) Read(Observation observation)
    {
        if (folder is null) return (null, "Not configured");
        var identity = (observation.Pid, observation.Started);
        if (process != identity || identity.Pid is null)
        {
            process = identity;
            lastFile = null;
            latest = null;
            bound = false;
        }
        if (identity.Started is not long ticks) return (null, "Waiting for terminal");
        if (!bound)
        {
            var install = Path.GetDirectoryName(terminal)!;
            bound = string.Equals(folder, install, StringComparison.OrdinalIgnoreCase);
            if (!bound)
            {
                var origin = Path.Combine(folder, "origin.txt");
                if (File.Exists(origin) && new FileInfo(origin).Length <= 4096)
                {
                    var text = File.ReadAllText(origin, Encoding.Unicode).Trim('\uFEFF', '\0', ' ', '\r', '\n', '\\');
                    bound = string.Equals(text, install.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
            }
            if (!bound) return (null, "Data folder does not identify this installation");
        }
        var day = DateTime.Today;
        string file = Path.Combine(folder, "logs", day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
        if (lastFile != file)
        {
            lastFile = file;
            offset = 0;
        }
        if (!File.Exists(file)) return (latest, "Waiting for daily terminal Journal");
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long end = stream.Length & ~1L;
        if (end < offset) { offset = 0; latest = null; }
        if (end == offset) return (latest, "Watching");
        long start = Math.Max(offset, end - MaxRead);
        stream.Position = start;
        var bytes = new byte[(int)(end - start)];
        stream.ReadExactly(bytes);
        string chunk = Encoding.Unicode.GetString(bytes);
        int complete = chunk.LastIndexOf('\n') + 1;
        if (complete == 0) return (latest, "Waiting for complete Journal line");
        int first = start > offset ? chunk.IndexOf('\n') + 1 : 0;
        foreach (var record in chunk[first..complete].Split('\n'))
        {
            var fields = record.TrimEnd('\r').Split('\t');
            if (fields.Length != 5 || fields[3] != "Experts") continue;
            string? state = fields[4] switch
            {
                "automated trading is enabled" => "ON",
                "automated trading is disabled" => "OFF",
                string text when text.StartsWith("automated trading is disabled because ", StringComparison.Ordinal) => "OFF",
                _ => null
            };
            if (state == null || !TimeSpan.TryParseExact(fields[2], @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture, out var time)) continue;
            var local = day.Add(time);
            if (local.ToUniversalTime().Ticks >= ticks && local <= DateTime.Now &&
                (latest is null || local >= latest.LocalTime))
                latest = new(local, state);
        }
        offset = start + complete * 2L;
        return (latest, "Watching");
    }
}
