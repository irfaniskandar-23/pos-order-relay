using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

/// <summary>Turns a period into UTC edges from the portal's midnight, never UTC midnight (API contract, time zone).</summary>
public sealed class BusinessDay(TimeZoneInfo zone)
{
    public DateOnly DateOf(DateTimeOffset moment)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(moment, zone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    public PeriodEdges EdgesOf(DateOnly day)
    {
        DateTimeOffset from = MidnightOf(day);
        DateTimeOffset to = MidnightOf(day.AddDays(1));
        return new PeriodEdges(from, to);
    }

    public PeriodEdges EdgesOf(OrderPeriod period, DateTimeOffset now)
    {
        DateOnly today = DateOf(now);

        if (period == OrderPeriod.LastHour)
        {
            return new PeriodEdges(now.AddHours(-1), now);
        }

        if (period == OrderPeriod.Yesterday)
        {
            return EdgesOf(today.AddDays(-1));
        }

        if (period == OrderPeriod.Last7Days)
        {
            DateTimeOffset from = MidnightOf(today.AddDays(-6));
            DateTimeOffset to = MidnightOf(today.AddDays(1));
            return new PeriodEdges(from, to);
        }

        return EdgesOf(today);
    }

    private DateTimeOffset MidnightOf(DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        TimeSpan offset = zone.GetUtcOffset(midnight);
        var local = new DateTimeOffset(midnight, offset);
        return local.ToUniversalTime();
    }
}
