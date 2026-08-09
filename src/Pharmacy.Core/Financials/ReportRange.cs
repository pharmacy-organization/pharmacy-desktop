using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Financials;

/// <summary>
/// Port of the web app's <c>App\Support\ReportRange</c> — the reporting
/// window a report screen is looking at: either one of the fixed
/// <see cref="FinancialPeriod"/> presets, or a custom [from, to) range typed
/// by the user. Always a half-open window.
/// </summary>
public sealed class ReportRange
{
    private ReportRange(DateTime from, DateTime to, string label, FinancialPeriod? period, DateOnly? fromDate, DateOnly? toDate)
    {
        From = from;
        To = to;
        Label = label;
        Period = period;
        FromDate = fromDate;
        ToDate = toDate;
    }

    public DateTime From { get; }

    public DateTime To { get; }

    public string Label { get; }

    public FinancialPeriod? Period { get; }

    public DateOnly? FromDate { get; }

    public DateOnly? ToDate { get; }

    public bool IsCustom => Period is null;

    /// <summary>Resolve from raw input: a custom date wins over the preset.</summary>
    public static ReportRange Resolve(FinancialPeriod? period, DateOnly? from, DateOnly? to)
    {
        if (from is not null || to is not null)
        {
            var start = from ?? to!.Value;
            var end = to ?? from!.Value;

            if (start > end)
            {
                (start, end) = (end, start);
            }

            return new ReportRange(
                start.ToDateTime(TimeOnly.MinValue),
                end.ToDateTime(TimeOnly.MinValue).AddDays(1),
                CustomLabel(start, end),
                period: null,
                fromDate: start,
                toDate: end);
        }

        return FromPeriod(period ?? FinancialPeriods.Default);
    }

    public static ReportRange FromPeriod(FinancialPeriod period)
    {
        var (from, to) = period.Range();

        return new ReportRange(from, to, period.Label(), period, fromDate: null, toDate: null);
    }

    /// <summary>Previous comparable window of the same length, for deltas.</summary>
    public (DateTime From, DateTime To) Previous()
    {
        var length = To - From;

        return (From - length, From);
    }

    private static string CustomLabel(DateOnly from, DateOnly to) =>
        from == to
            ? from.ToString("dd MMM yyyy")
            : $"{from:dd MMM yyyy} – {to:dd MMM yyyy}";
}
