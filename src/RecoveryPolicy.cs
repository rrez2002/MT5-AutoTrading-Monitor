namespace Mt5Monitor;

internal record Reading(string GlobalState, string Source, string? Result = null);
internal record VisitResult(string State, string Detail, bool Submitted = false);

internal sealed class Recovery(Func<Observation, bool, VisitResult> visit)
{
    (int?, long?) process;
    DateTime observedAt;
    JournalEvent? latest;
    string? previousMark, stableMark;
    int attempts;
    long nextAttempt, deadline;
    bool verifying, uncertain;
    string? result, optionsState;

    public Reading Check(Observation target, JournalEvent? journal, long now, DateTime local, bool once = false)
    {
        if (target.Pid == null || target.Started == null) return new("UNKNOWN", "None");
        if (process != (target.Pid, target.Started))
        {
            process = (target.Pid, target.Started);
            previousMark = stableMark = result = optionsState = null;
            uncertain = false;
            latest = null;
            observedAt = DateTime.MinValue;
            attempts = 0;
            nextAttempt = 0;
            verifying = false;
        }

        string? mark = target.Toolbar switch { "CHECKED" => "ON", "UNCHECKED" => "OFF", _ => null };
        bool changed = mark != null && mark == previousMark && stableMark != mark;
        previousMark = mark;
        if (changed) stableMark = mark;
        bool fresh = journal != null && journal != latest && journal.LocalTime > observedAt &&
            (latest == null || journal.LocalTime >= latest.LocalTime);
        if (fresh) latest = journal;
        if (fresh || (changed && optionsState != mark)) optionsState = null;

        // A delayed Journal flush must not undo a newer Options reading.
        bool off = fresh && journal!.State == "OFF" || changed && mark == "OFF";
        if (fresh && journal!.State == "ON" && !verifying && mark != "OFF")
        {
            if (attempts > 0) result = "Cancelled by newer ON event";
            attempts = 0;
            uncertain = false;
        }
        if (off && attempts == 0 && !once)
        {
            attempts = 2;
            deadline = now + 45000;
            verifying = false;
            result = "Recovery pending";
        }
        if (attempts > 0 && now >= deadline)
        {
            attempts = 0;
            result = verifying ? "Enable unverified: timeout" : "Recovery timed out";
            verifying = false;
        }
        if (!once && attempts > 0 && now >= nextAttempt && target.Frame != 0)
        {
            attempts--;
            nextAttempt = now + 15000;
            var read = visit(target, !verifying);
            if (read.Submitted)
            {
                verifying = true;
                uncertain = true;
                read = visit(target, false);
            }
            result = read.Detail;
            if (read.State != "UNKNOWN")
            {
                uncertain = false;
                // Consume the pre-visit sample even if it had not yet stabilized.
                if (mark != null) stableMark = mark;
                optionsState = read.State;
                observedAt = local;
                if (verifying && read.State == "ON") result = "Enabled and verified in terminal Options";
                attempts = 0;
                verifying = false;
                return new(read.State, "Options", result);
            }
            if (verifying) result = "Enable unverified: " + read.Detail;
            if (attempts == 0 && verifying) verifying = false;
        }

        if (target.Frame == 0) return new("UNKNOWN", "None", result);
        if (mark != null && (once || mark == stableMark || mark == optionsState) && !uncertain)
        {
            if (optionsState != null && optionsState != mark ||
                latest != null && latest.LocalTime > observedAt && latest.State != mark)
                return new("UNKNOWN", "Conflicting evidence", result);
            return new(mark, "Toolbar estimate", result);
        }
        return new("UNKNOWN", "None", result);
    }
}
