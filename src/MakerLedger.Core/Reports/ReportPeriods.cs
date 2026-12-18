namespace MakerLedger.Core.Reports;

public enum ReportGrouping
{
    Day = 0,

    /// <summary>Weeks start on Monday (the ISO and Canadian business convention).</summary>
    Week = 1,

    Month = 2,
}

/// <summary>Turns dates into chart buckets ("which week is 17 Dec in?").</summary>
public static class ReportPeriods
{
    /// <summary>The first day of the bucket the date falls in.</summary>
    public static DateOnly StartOf(DateOnly date, ReportGrouping grouping) => grouping switch
    {
        ReportGrouping.Day => date,
        ReportGrouping.Week => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)), // Monday = 0 ... Sunday = 6
        ReportGrouping.Month => new DateOnly(date.Year, date.Month, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(grouping)),
    };

    public static DateOnly Next(DateOnly periodStart, ReportGrouping grouping) => grouping switch
    {
        ReportGrouping.Day => periodStart.AddDays(1),
        ReportGrouping.Week => periodStart.AddDays(7),
        ReportGrouping.Month => periodStart.AddMonths(1),
        _ => throw new ArgumentOutOfRangeException(nameof(grouping)),
    };

    /// <summary>
    /// Every bucket from the one containing <paramref name="from"/> to the one containing <paramref name="to"/>,
    /// including empty ones, so a chart shows "no sales this week" as a zero instead of skipping it.
    /// </summary>
    public static IEnumerable<DateOnly> Between(DateOnly from, DateOnly to, ReportGrouping grouping)
    {
        for (var start = StartOf(from, grouping); start <= to; start = Next(start, grouping))
        {
            yield return start;
        }
    }
}
