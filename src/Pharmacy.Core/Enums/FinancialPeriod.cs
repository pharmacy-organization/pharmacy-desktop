namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\FinancialPeriod</c> — the reporting
/// window shared by the Financials, Discount and Daily report screens.
/// </summary>
public enum FinancialPeriod
{
    Today,
    Week,
    Month,
    Year,
    All,
}

public static class FinancialPeriods
{
    public static readonly IReadOnlyList<FinancialPeriod> All =
    [
        FinancialPeriod.Today,
        FinancialPeriod.Week,
        FinancialPeriod.Month,
        FinancialPeriod.Year,
        FinancialPeriod.All,
    ];

    public const FinancialPeriod Default = FinancialPeriod.Month;

    public static string Label(this FinancialPeriod period) => period switch
    {
        FinancialPeriod.Today => "Today",
        FinancialPeriod.Week => "This week",
        FinancialPeriod.Month => "This month",
        FinancialPeriod.Year => "This year",
        FinancialPeriod.All => "All time",
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
    };

    /// <summary>Half-open date window [from, to) for this period.</summary>
    public static (DateTime From, DateTime To) Range(this FinancialPeriod period)
    {
        var now = DateTime.Now;

        return period switch
        {
            FinancialPeriod.Today => (StartOfDay(now), StartOfDay(now).AddDays(1)),
            FinancialPeriod.Week => (StartOfWeek(now), StartOfWeek(now).AddDays(7)),
            FinancialPeriod.Month => (StartOfMonth(now), StartOfMonth(now).AddMonths(1)),
            FinancialPeriod.Year => (StartOfYear(now), StartOfYear(now).AddYears(1)),
            FinancialPeriod.All => (new DateTime(2000, 1, 1), StartOfDay(now).AddDays(1)),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
        };
    }

    /// <summary>Previous comparable window of the same length, for delta calculations.</summary>
    public static (DateTime From, DateTime To) PreviousRange(this FinancialPeriod period)
    {
        var (from, to) = period.Range();
        var length = to - from;

        return (from - length, from);
    }

    private static DateTime StartOfDay(DateTime moment) => moment.Date;

    /// <summary>Carbon's default week start is Monday, matching <c>startOfWeek()</c>.</summary>
    private static DateTime StartOfWeek(DateTime moment)
    {
        var offset = ((int)moment.DayOfWeek + 6) % 7;

        return moment.Date.AddDays(-offset);
    }

    private static DateTime StartOfMonth(DateTime moment) => new(moment.Year, moment.Month, 1);

    private static DateTime StartOfYear(DateTime moment) => new(moment.Year, 1, 1);
}
