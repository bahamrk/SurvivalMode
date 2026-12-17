namespace SurvivalMode;

public enum Source { Unknown, Battery, AC, NoBattery }
public enum Profile { Survival, Extreme, Adaptive }
public enum Phase { Preview, Waiting, Survival, Extreme, Manual, Blocked }
public enum CriticalAction { None, Warn, Countdown, Hibernate }

public readonly record struct Snapshot(Source Source, int? Percent, int? MilliWatts = null, int? SecondsLeft = null)
{
    public static Snapshot Decode(byte ac, byte flags, byte percent, uint seconds = uint.MaxValue)
    {
        if (flags != 255 && (flags & 128) != 0) return new(Source.NoBattery, null);
        int? level = percent <= 100 ? percent : null;
        Source source = ac switch
        {
            0 when flags != 255 && (flags & 8) != 0 => Source.Unknown, // conflicting charging signal
            0 when flags != 255 || level != null => Source.Battery,
            1 => Source.AC,
            _ => Source.Unknown
        };
        return new(source, level, null, source == Source.Battery && seconds is > 0 and < int.MaxValue ? (int)seconds : null);
    }

    // The Win32 Rate field is a signed LONG despite the DWORD declaration.
    public static int? Rate(bool discharging, int raw) =>
        discharging && raw is < -1 and > -2_000_000 ? -raw : null;
}

public readonly record struct Options(Profile Profile, bool Dim = true, bool Hibernate = false);
public readonly record struct Adjustment(string Id, uint Target, bool Optional = false)
{
    // Never raise an existing lower cap. For display idle, 0 means never turn off.
    public uint Bound(uint current) => Id switch
    {
        "VIDEOIDLE" when current == 0 => Target,
        "PERFEPP" => Math.Max(current, Target),
        _ => Math.Min(current, Target)
    };
}

public static class Policy
{
    public static Phase Choose(Profile profile, int? percent, Phase previous) => profile switch
    {
        Profile.Extreme => Phase.Extreme,
        Profile.Survival => Phase.Survival,
        Profile.Adaptive when percent <= 25 || (previous == Phase.Extreme && (percent is null or < 30)) => Phase.Extreme,
        Profile.Adaptive => Phase.Survival,
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    public static IEnumerable<Adjustment> Settings(Phase phase, bool dim)
    {
        if (phase is not (Phase.Extreme or Phase.Survival)) throw new ArgumentOutOfRangeException(nameof(phase));
        bool extreme = phase == Phase.Extreme;
        yield return new("PROCTHROTTLEMIN", 5);
        yield return new("PROCTHROTTLEMAX", extreme ? 15u : 30u);
        yield return new("VIDEOIDLE", extreme ? 30u : 60u);
        yield return new("PERFBOOSTMODE", 0, true);
        yield return new("PERFEPP", extreme ? 100u : 85u, true);
        if (dim) yield return new("BRIGHTNESS", extreme ? 20u : 35u, true);
    }
}

// One request at most for each low-battery episode. Unknown power, pause, sleep,
// missed ticks, and a new AC reading invalidate a pending countdown.
public sealed class LastBreath
{
    public const int Threshold = 10;
    public const int Delay = 60;
    private long? deadline;
    private long last;
    private bool handled;
    public int SecondsRemaining { get; private set; }
    public void Cancel() { handled = true; Clear(); }
    private void Clear() { deadline = null; SecondsRemaining = 0; }
    public CriticalAction Step(Snapshot s, bool active, bool optIn, bool supported, long nowMs)
    {
        if (s.Source == Source.AC || s.Percent >= Threshold + 3) handled = false;
        if (!active || s.Source != Source.Battery || s.Percent is null or < 0 or > Threshold || handled)
        {
            Clear();
            return CriticalAction.None;
        }
        if (!optIn || !supported)
        {
            Cancel();
            return CriticalAction.Warn;
        }
        if (deadline is null || nowMs < last || nowMs - last > 15000)
            deadline = nowMs + Delay * 1000;
        last = nowMs;
        SecondsRemaining = (int)Math.Max(0, (deadline.Value - nowMs + 999) / 1000);
        if (SecondsRemaining > 0) return CriticalAction.Countdown;
        Cancel();
        return CriticalAction.Hibernate;
    }
    public static bool Confirm(Snapshot fresh, bool stillActive, bool optIn, bool supported) =>
        stillActive && optIn && supported && fresh.Source == Source.Battery && fresh.Percent is >= 0 and <= Threshold;
}
