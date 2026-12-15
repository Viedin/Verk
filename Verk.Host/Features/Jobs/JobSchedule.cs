using Cronos;
using Microsoft.Extensions.Options;

namespace Verk.Host.Features.Jobs;

public sealed class JobSchedule(IOptions<VerkOptions> options)
{
    public TimeZoneInfo TimeZone { get; } = options.Value.TimeZone is { Length: > 0 } id
        ? TimeZoneInfo.FindSystemTimeZoneById(id)
        : TimeZoneInfo.Local;

    public static bool IsValid(string schedule) => CronExpression.TryParse(schedule, CronFormat.Standard, out _);

    public DateTimeOffset? Next(string? schedule, DateTimeOffset after) =>
        schedule is not null && CronExpression.TryParse(schedule, CronFormat.Standard, out var expression)
            ? expression.GetNextOccurrence(after, TimeZone) : null;

    public DateTimeOffset? Next(JobVersion? version) => Next(version?.Schedule, DateTimeOffset.UtcNow);

    public string DescribeNext(JobVersion version) =>
        version.Schedule is { } cron && !IsValid(cron) ? "Invalid schedule" : Describe(Next(version));

    public string Describe(DateTimeOffset? next) =>
        next is { } value ? TimeZoneInfo.ConvertTime(value, TimeZone).ToString("yyyy-MM-dd HH:mm") : "–";
}
