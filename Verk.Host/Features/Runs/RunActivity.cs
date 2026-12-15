using System.Globalization;

namespace Verk.Host.Features.Runs;

public sealed record RunPeriod(DateTimeOffset Start, TimeSpan Length)
{
    public DateTimeOffset End => Start + Length;
    public string Key => Start.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);
    public string Label => Start.ToString(Length.TotalHours == 1 ? "HH:mm" : "MMM d", CultureInfo.InvariantCulture);
    public string Title => Start.ToString(Length.TotalHours == 1 ? "MMM d, HH:mm" : "ddd, MMM d", CultureInfo.InvariantCulture);

    public int Succeeded { get; private set; }
    public int Issues { get; private set; }
    public int Active { get; private set; }
    public int Total => Succeeded + Issues + Active;

    public void Add(RunStatus status, int count)
    {
        switch (status)
        {
            case RunStatus.Succeeded:
                Succeeded += count;
                break;
            case RunStatus.Queued or RunStatus.Running:
                Active += count;
                break;
            default:
                Issues += count;
                break;
        }
    }
}

public sealed class RunActivity
{
    public RunPeriod[] Periods { get; }
    public RunPeriod Window { get; }
    public bool Refresh { get; internal set; }
    public int Peak => Periods.Max(period => period.Total);

    public RunActivity(DateTimeOffset now, string? range)
    {
        var count = range switch { "24h" => 24, "30d" => 30, _ => 7 };
        var step = range == "24h" ? TimeSpan.FromHours(1) : TimeSpan.FromDays(1);
        var utc = now.ToUniversalTime();
        var last = new DateTimeOffset(utc.Year, utc.Month, utc.Day, range == "24h" ? utc.Hour : 0, 0, 0, TimeSpan.Zero);
        Periods = Enumerable.Range(0, count)
            .Select(i => new RunPeriod(last - step * (count - 1 - i), step))
            .ToArray();
        Window = new RunPeriod(Periods[0].Start, step * count);
    }
}
