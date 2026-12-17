namespace SurvivalMode;

public sealed record Reading(Snapshot Power, Phase Phase, CriticalAction Alert, int Seconds,
    bool Armed, string? Error, bool NeedsRecovery, string[] Skipped);

/// <summary>All methods are serialized by the host. A failed write disarms automatic retries.</summary>
public sealed class Controller(Engine engine, Func<Snapshot> read, Func<bool> canHibernate, Action hibernate)
{
    private readonly LastBreath critical = new();
    private bool armed;
    private Options options;
    private Phase phase = Phase.Preview;
    private string? error;
    private Snapshot sample;
    private Reading Status(CriticalAction action = CriticalAction.None) =>
        new(sample, phase, action, critical.SecondsRemaining, armed, error,
            (engine.HasJournal || engine.HasSession) && !armed, engine.Skipped.ToArray());

    public Reading Start(Options settings, long now)
    {
        if (engine.HasSession || engine.HasJournal)
        {
            if (!armed) { phase = Phase.Blocked; error = "Recovery required."; }
            return Status();
        }
        options = settings;
        error = null;
        armed = true;
        phase = Phase.Waiting;
        return Tick(now);
    }
    public Reading Stop(bool recover = false)
    {
        armed = false;
        error = null;
        phase = Phase.Preview;
        critical.Step(sample, false, false, false, 0);
        try
        {
            if (recover || engine.HasSession) engine.Restore();
            if (engine.HasJournal) phase = Phase.Blocked;
        }
        catch (Exception ex) { phase = Phase.Blocked; error = ex.Message; }
        return Status();
    }

    public Reading CancelCritical()
    {
        critical.Cancel();
        return Status();
    }

    public Reading Tick(long now)
    {
        try
        {
            sample = read();
            if (!armed)
            {
                if (engine.HasJournal) phase = Phase.Blocked;
                return Status();
            }
            if (engine.HasSession && !engine.InControl)
            {
                var paused = Stop();
                if (paused.Phase != Phase.Blocked) phase = Phase.Manual;
                return Status();
            }
            if (sample.Source != Source.Battery)
            {
                if (engine.HasSession) engine.Restore();
                phase = Phase.Waiting;
                critical.Step(sample, false, false, false, now);
                return Status();
            }
            var next = Policy.Choose(options.Profile, sample.Percent, phase);
            if (phase != next)
            {
                if (engine.HasSession) engine.Restore();
                engine.Enter(next, options.Dim, () => (sample = read()).Source == Source.Battery);
                phase = next;
                sample = read();
                if (sample.Source != Source.Battery)
                {
                    engine.Restore();
                    phase = Phase.Waiting;
                    critical.Step(sample, false, false, false, now);
                    return Status();
                }
            }
            bool supported = options.Hibernate && sample.Percent <= LastBreath.Threshold && canHibernate();
            var action = critical.Step(sample, true, options.Hibernate, supported, now);
            if (action != CriticalAction.Hibernate) return Status(action);

            // Never hibernate from a stale timer or an operator-overridden plan.
            sample = read();
            if (!LastBreath.Confirm(sample, engine.InControl, options.Hibernate, canHibernate()))
            {
                if (sample.Source != Source.Battery) { engine.Restore(); phase = Phase.Waiting; }
                else if (!engine.InControl) return Stop();
                return Status(CriticalAction.Warn);
            }
            hibernate();
            return Status(CriticalAction.Hibernate);
        }
        catch (OperationCanceledException) when (sample.Source != Source.Battery && !engine.HasJournal)
        {
            phase = Phase.Waiting;
            critical.Step(sample, false, false, false, now);
            return Status();
        }
        catch (Exception ex)
        {
            var stopped = Stop();
            phase = Phase.Blocked;
            error = ex.Message + (stopped.Error is string e ? Environment.NewLine + e : "");
            return Status();
        }
    }
}
