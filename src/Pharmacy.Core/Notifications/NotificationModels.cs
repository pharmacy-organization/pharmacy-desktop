namespace Pharmacy.Core.Notifications;

/// <summary>
/// The semantic type stamped on <c>data.type</c> — same three strings the web
/// app's <c>App\Notifications\*</c> classes write, plus the data keys each
/// carries. Desktop and web read/dedupe each other's rows off these, so the
/// strings must stay byte-for-byte identical to the web app.
/// </summary>
public static class NotificationTypes
{
    public const string LowStock = "low_stock";
    public const string CustomerDues = "customer_dues";
    public const string MonthlyReport = "monthly_report";
}

/// <summary>One row from the shared <c>notifications</c> table, for a single user.</summary>
public sealed record NotificationItem(
    Guid Id,
    string Type,
    string Title,
    string Message,
    bool IsRead,
    DateTime CreatedAt)
{
    public bool IsMonthlyReport => Type == NotificationTypes.MonthlyReport;

    /// <summary>Low-stock and customer-dues alerts point at a screen; monthly-report does not (web downloads a file instead).</summary>
    public bool HasTarget => Type is NotificationTypes.LowStock or NotificationTypes.CustomerDues;
}

/// <summary>A product under its reorder level. Port of <c>ProductRepository::lowStock</c>'s row shape.</summary>
public sealed record LowStockCandidate(ulong ProductId, string ProductName, int Remaining);

/// <summary>A credit customer who owes money and has not paid in over a month. Port of <c>CustomerRepository::staleDues</c>'s row shape.</summary>
public sealed record CustomerDuesCandidate(ulong CustomerId, string CustomerName, decimal Outstanding);
