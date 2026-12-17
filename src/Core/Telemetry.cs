using System.Globalization;

namespace SurvivalMode;

public sealed class Telemetry(string folder)
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private Source? source;
    private Phase? phase;
    private DateTimeOffset last, logged;
    private int? startPercent, priorRate;
    private double energy, duration, rateSeconds;
    private readonly string path = Path.Combine(folder, $"battery-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}.csv");
    public string FileName => path;
    public string? LogError { get; private set; }
    public double Minutes => duration / 60;
    public double? MeanWatts => rateSeconds >= 30 && rateSeconds >= .8 * duration ? energy / rateSeconds / 1000 : null;
    public int? Drop { get; private set; }

    // Split samples when a cable, profile or long pause breaks comparability.
    // Integrate consecutive valid rates only. Never turn battery percentage into watts.
    public void Record(Reading r, DateTimeOffset when)
    {
        var s = r.Power;
        var elapsed = (when - last).TotalSeconds;
        bool split = s.Source != source || r.Phase != phase || elapsed is > 90 or < 0;
        if (split)
        {
            energy = rateSeconds = duration = 0;
            startPercent = s.Percent;
            priorRate = null;
        }
        else if (s.Source == Source.Battery && elapsed > 0)
        {
            duration += elapsed;
            if (priorRate.HasValue && s.MilliWatts.HasValue)
            {
                rateSeconds += elapsed;
                energy += elapsed * (priorRate.Value + (double)s.MilliWatts.Value) / 2;
            }
        }
        Drop = s.Source == Source.Battery ? startPercent - s.Percent : null;
        source = s.Source;
        phase = r.Phase;
        last = when;
        priorRate = s.MilliWatts;
        if (!split && when - logged < TimeSpan.FromMinutes(1) && r.Alert is not (CriticalAction.Warn or CriticalAction.Hibernate)) return;
        logged = when;
        try
        {
            using var writer = new StreamWriter(path, append: true);
            if (writer.BaseStream.Length == 0)
                writer.WriteLine("utc,source,battery_percent,mode,discharge_mw,estimated_seconds,segment_minutes,segment_drop_pp,mean_w,alert");
            writer.WriteLine(string.Create(Culture,
                $"{when.UtcDateTime:O},{s.Source},{s.Percent},{r.Phase},{s.MilliWatts},{s.SecondsLeft},{Minutes:F2},{Drop},{MeanWatts:F3},{r.Alert}"));
            LogError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogError = ex.Message; // Logging must not prevent plan recovery.
        }
    }
}
