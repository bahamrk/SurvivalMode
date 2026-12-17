using System.Text.Json;

namespace SurvivalMode;

public interface IPowerPlans
{
    Guid Active();
    bool Exists(Guid id);
    string Name(Guid id);
    void Clone(Guid original, Guid copy);
    void Rename(Guid id, string name);
    void Set(Guid id, Adjustment setting);
    void Activate(Guid id);
    void Delete(Guid id);
}

public sealed record Recovery(Guid Original, Guid Temporary, int Version = 0)
{
    public string Marker() => Version == 0 ? "Survival Mode (temporary)" : $"Survival Mode [{Temporary:N}]";
    public void Validate()
    {
        if (Version is not (0 or 1) || Original == Guid.Empty || Temporary == Guid.Empty || Original == Temporary)
            throw new InvalidDataException("Unsafe plan identifiers in recovery.json. No action taken.");
    }
}

public sealed class Engine(IPowerPlans plans, string journal)
{
    private Recovery? owned;
    public bool HasJournal => File.Exists(journal);
    public bool HasSession => owned != null;
    public bool InControl => owned != null && plans.Active() == owned.Temporary;
    public IReadOnlyList<string> Skipped { get; private set; } = Array.Empty<string>();

    private void Save(Recovery state)
    {
        state.Validate();
        // Write-ahead log in the same directory. Do not overwrite an existing session.
        var next = journal + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(next, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, state);
                file.Flush(true);
            }
            File.Move(next, journal, overwrite: false);
        }
        finally { if (File.Exists(next)) File.Delete(next); }
    }

    public void Enter(Phase phase, bool dim, Func<bool> stillOnBattery)
    {
        if (phase is not (Phase.Extreme or Phase.Survival)) throw new ArgumentOutOfRangeException(nameof(phase));
        if (HasJournal || HasSession) throw new InvalidOperationException("Restore the interrupted session first.");
        var state = new Recovery(plans.Active(), Guid.NewGuid(), 1);
        if (plans.Exists(state.Temporary)) throw new InvalidOperationException("Power plan ID collision.");
        Save(state);
        owned = state;
        Skipped = Array.Empty<string>();
        try
        {
            plans.Clone(state.Original, state.Temporary);
            plans.Rename(state.Temporary, state.Marker());
            VerifyMarker(state);
            var skipped = new List<string>();
            foreach (var setting in Policy.Settings(phase, dim))
            {
                try { plans.Set(state.Temporary, setting); }
                catch (NotSupportedException) when (setting.Optional) { skipped.Add(setting.Id); }
            }
            Skipped = skipped;
            if (!stillOnBattery()) throw new OperationCanceledException("Power source changed during setup.");
            if (plans.Active() != state.Original) throw new OperationCanceledException("Power plan changed during setup.");
            plans.Activate(state.Temporary);
            if (!InControl) throw new InvalidOperationException("Windows rejected the temporary plan.");
        }
        catch (Exception setup)
        {
            try { Restore(); }
            catch (Exception cleanup) { throw new AggregateException("Setup and recovery failed.", setup, cleanup); }
            throw;
        }
    }

    private void VerifyMarker(Recovery state)
    {
        if (!string.Equals(plans.Name(state.Temporary), state.Marker(), StringComparison.Ordinal))
            throw new InvalidDataException($"Plan {state.Temporary} has an unexpected name. Refusing to remove it.");
    }

    public void Restore()
    {
        if (!HasJournal && !HasSession) return;
        var state = owned ?? JsonSerializer.Deserialize<Recovery>(File.ReadAllText(journal))
            ?? throw new InvalidDataException("Invalid recovery data.");
        state.Validate();
        // Never treat an arbitrary GUID in a file as permission to delete a power plan.
        if (plans.Exists(state.Temporary))
        {
            VerifyMarker(state);
            if (plans.Active() == state.Temporary)
            {
                if (!plans.Exists(state.Original)) throw new InvalidOperationException("Original plan missing. Select a normal plan in Windows, then retry.");
                plans.Activate(state.Original);
                if (plans.Active() != state.Original) throw new InvalidOperationException("Windows did not restore the original plan.");
            }
            VerifyMarker(state);
            if (plans.Active() == state.Temporary) throw new InvalidOperationException("Refusing to delete the active plan.");
            plans.Delete(state.Temporary);
            if (plans.Exists(state.Temporary)) throw new InvalidOperationException("Temporary plan still exists.");
        }
        else if (plans.Active() == state.Temporary)
            throw new InvalidOperationException("Active plan was absent from the plan list. Recovery retained.");
        File.Delete(journal);
        owned = null;
        Skipped = Array.Empty<string>();
    }
}
