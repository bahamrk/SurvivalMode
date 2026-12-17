using System.Globalization;

namespace SurvivalMode;

public sealed record Segment(DateTime Start, Phase Mode, double Minutes, int? Drop, double? Watts);

public static class History
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    public static IEnumerable<Segment> Segments(IEnumerable<string> rows)
    {
        Segment? latest = null;
        DateTime last = default;
        foreach (string row in rows)
        {
            string[] col = row.Split(',');
            if (col.Length != 10 || col[1] != "Battery"
                || !DateTime.TryParseExact(col[0], "O", C, DateTimeStyles.RoundtripKind, out var utc)
                || !Enum.TryParse<Phase>(col[3], out var mode) || mode is not (Phase.Preview or Phase.Extreme or Phase.Survival)
                || !double.TryParse(col[6], NumberStyles.Float, C, out double mins) || !double.IsFinite(mins) || mins < 0)
            {
                if (latest?.Minutes >= 10) yield return latest;
                latest = null;
                continue;
            }
            // Only include contiguous data beginning with this application's segment start.
            if (latest != null && (mode != latest.Mode || mins <= latest.Minutes || (utc - last).TotalSeconds is > 100 or < 0))
            {
                if (latest.Minutes >= 10) yield return latest;
                latest = null;
            }
            if (latest == null && mins != 0) continue;
            var start = latest?.Start ?? utc;
            if (Math.Abs((utc - start).TotalMinutes - mins) > .05) { latest = null; continue; }
            int? drop = int.TryParse(col[7], NumberStyles.Integer, C, out var d) && d is >= 0 and <= 100 ? d : null;
            double? watts = double.TryParse(col[8], NumberStyles.Float, C, out var w) && w is > 0 and < 2000 ? w : null;
            latest = new(start, mode, mins, drop, watts);
            last = utc;
        }
        if (latest?.Minutes >= 10) yield return latest;
    }

    public static Segment[] Recent(string directory)
    {
        var results = new List<Segment>();
        foreach (var file in Directory.EnumerateFiles(directory, "battery-*.csv").OrderDescending().Take(40))
        {
            try
            {
                if (new FileInfo(file).Length <= 5_000_000) results.AddRange(Segments(File.ReadLines(file)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* A locked log is unavailable. */ }
        }
        return results.OrderByDescending(x => x.Start).Take(20).ToArray();
    }
}
