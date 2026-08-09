namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\InventoryPeriod</c> — the window the
/// Inventory report is scoped to. <see cref="All"/> is the unwindowed
/// all-time default; the rest anchor to the current calendar period.
/// </summary>
public enum InventoryPeriod
{
    All,
    Day,
    Week,
    Month,
    Year,
}

public static class InventoryPeriods
{
    /// <summary>Filter-bar order, matching <c>InventoryPeriod::cases()</c>.</summary>
    public static readonly IReadOnlyList<InventoryPeriod> All =
    [
        InventoryPeriod.All,
        InventoryPeriod.Day,
        InventoryPeriod.Week,
        InventoryPeriod.Month,
        InventoryPeriod.Year,
    ];

    /// <summary>Button label for the filter bar.</summary>
    public static string Label(this InventoryPeriod period) => period switch
    {
        InventoryPeriod.All => "All time",
        InventoryPeriod.Day => "Daily",
        InventoryPeriod.Week => "Weekly",
        InventoryPeriod.Month => "Monthly",
        InventoryPeriod.Year => "Annual",
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
    };

    /// <summary>
    /// <c>[from, to)</c> for the current period, or null for
    /// <see cref="InventoryPeriod.All"/> (all-time).
    /// </summary>
    public static (DateTime From, DateTime To)? CurrentWindow(this InventoryPeriod period)
    {
        if (period == InventoryPeriod.All)
        {
            return null;
        }

        var from = Start(period, DateTime.Now);

        return (from, Advance(period, from));
    }

    /// <summary><c>[from, to)</c> for the previous comparable period, or null for all-time.</summary>
    public static (DateTime From, DateTime To)? PreviousWindow(this InventoryPeriod period)
    {
        if (period.CurrentWindow() is not { } current)
        {
            return null;
        }

        return (Retreat(period, current.From), current.From);
    }

    private static DateTime Start(InventoryPeriod period, DateTime now) => period switch
    {
        InventoryPeriod.Day => now.Date,
        // Carbon's startOfWeek is Monday by default, which .NET's DayOfWeek
        // (Sunday = 0) does not give directly — shifted here so a "Weekly"
        // figure covers the same seven days on both clients.
        InventoryPeriod.Week => now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7)),
        InventoryPeriod.Month => new DateTime(now.Year, now.Month, 1, 0, 0, 0, now.Kind),
        InventoryPeriod.Year => new DateTime(now.Year, 1, 1, 0, 0, 0, now.Kind),
        _ => now.Date,
    };

    private static DateTime Advance(InventoryPeriod period, DateTime date) => period switch
    {
        InventoryPeriod.Day => date.AddDays(1),
        InventoryPeriod.Week => date.AddDays(7),
        InventoryPeriod.Month => date.AddMonths(1),
        InventoryPeriod.Year => date.AddYears(1),
        _ => date,
    };

    private static DateTime Retreat(InventoryPeriod period, DateTime date) => period switch
    {
        InventoryPeriod.Day => date.AddDays(-1),
        InventoryPeriod.Week => date.AddDays(-7),
        InventoryPeriod.Month => date.AddMonths(-1),
        InventoryPeriod.Year => date.AddYears(-1),
        _ => date,
    };
}
