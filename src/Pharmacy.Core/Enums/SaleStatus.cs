namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\SaleStatus</c>.
/// </summary>
public enum SaleStatus
{
    Completed,
    Held,
    Returned,
}

public static class SaleStatuses
{
    public const string Completed = "completed";
    public const string Held = "held";
    public const string Returned = "returned";

    /// <summary>Statuses a cashier may set when recording a sale at the till.</summary>
    public static readonly IReadOnlyList<string> Sellable = [Completed, Held];

    /// <summary>
    /// Statuses that represent a sale which actually happened, and so must be
    /// counted by every revenue / COGS / receivables aggregate.
    ///
    /// <c>Returned</c> is included deliberately: a fully-returned sale still
    /// took place in its own period, and the give-back is accounted for
    /// separately from <c>sale_returns</c>, dated by the return. Filtering on
    /// <c>Completed</c> alone would silently rewrite the revenue of a closed
    /// month the moment a return was processed against it.
    /// </summary>
    public static readonly IReadOnlyList<string> Transacted = [Completed, Returned];

    /// <summary>Whether a sale in this status should reduce on-hand stock.</summary>
    public static bool AffectsStock(this SaleStatus status) => status == SaleStatus.Completed;

    public static string Value(this SaleStatus status) => status switch
    {
        SaleStatus.Completed => Completed,
        SaleStatus.Held => Held,
        SaleStatus.Returned => Returned,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
