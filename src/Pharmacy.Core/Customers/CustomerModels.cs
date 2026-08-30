using System.Globalization;
using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Customers;

/// <summary>
/// One credit customer, with their whole account rolled up.
///
/// <paramref name="Billed"/> sums <em>every</em> sale on the customer, whatever
/// its status, and <paramref name="Orders"/> counts the same set — that is what
/// <c>CustomerRepository::listingQuery()</c>'s <c>withSum</c>/<c>withCount</c>
/// do, and the ledger has to agree with the figure the web screen shows.
/// </summary>
public sealed record CustomerRow(
    ulong Id,
    string Name,
    string? Phone,
    int Orders,
    decimal Billed,
    decimal Paid)
{
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "—" : Phone;

    /// <summary>What the customer still owes: billed minus paid.</summary>
    public decimal Outstanding => Money.Round(Billed - Paid);

    public bool IsDue => Outstanding > 0;

    /// <summary>The <c>.tag</c> / <c>.tag.muted</c> pill on the listing.</summary>
    public string StatusLabel => IsDue ? "Due" : "Paid";

    /// <summary>The detail page's strapline under the customer's name.</summary>
    public string PhoneLine => string.IsNullOrWhiteSpace(Phone) ? "No phone on file" : Phone;
}

/// <summary>
/// One match from the credit-customer type-ahead — the till's picker, not the
/// back-office listing, so it carries only what a cashier needs to recognise
/// the right person. Port of <c>CustomerRepository::search()</c>.
/// </summary>
public sealed record CustomerLookup(ulong Id, string Name, string? Phone)
{
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "—" : Phone;
}

/// <summary>
/// One customer with a completed order behind them, for the till's
/// repeat-order picker. Port of <c>CustomerRepository::regulars()</c>.
/// </summary>
public sealed record CustomerRegular(
    ulong Id,
    string Name,
    string? Phone,
    int OrderCount,
    DateTime? LastOrderAt)
{
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "—" : Phone;

    public string OrdersLabel => OrderCount == 1 ? "1 order" : $"{OrderCount} orders";

    public string LastOrderDisplay =>
        LastOrderAt?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>One of the customer's orders, as the detail screen lists them.</summary>
public sealed record CustomerSaleRow(
    ulong Id,
    string Reference,
    DateTime? CreatedAt,
    int ItemCount,
    decimal Total,
    decimal AmountPaid,
    string? CashierName,
    string Status,
    int ReturnsCount)
{
    /// <summary>Unpaid balance on this sale — <c>Sale::balanceDue()</c>.</summary>
    public decimal Due => Money.Round(Total - AmountPaid);

    public bool IsDue => Due > 0;

    /// <summary>
    /// Only a completed order with nothing returned can be edited in place —
    /// port of the condition <c>customers/show.blade.php</c> checks before
    /// showing "Edit in POS" (see <c>SaleRepository.EditableQuery</c>).
    /// </summary>
    public bool IsEditable => Status == SaleStatuses.Completed && ReturnsCount == 0;

    public string CashierDisplay => string.IsNullOrWhiteSpace(CashierName) ? "—" : CashierName;

    public string CreatedDisplay =>
        CreatedAt?.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture) ?? "—";

    /// <summary>The <c>Y-m</c> bucket this order falls in.</summary>
    public string MonthKey => Months.Key(CreatedAt);
}

/// <summary>One row of the payment history.</summary>
public sealed record CustomerPaymentRow(
    DateTime PaidAt,
    decimal Amount,
    string? SaleReference,
    string? Note,
    string? UserName)
{
    /// <summary>Which sale the money was booked against; blank for a dues payment.</summary>
    public string AgainstDisplay => string.IsNullOrWhiteSpace(SaleReference) ? "—" : SaleReference;

    public string NoteDisplay => string.IsNullOrWhiteSpace(Note) ? "—" : Note;

    public string UserDisplay => string.IsNullOrWhiteSpace(UserName) ? "—" : UserName;

    public string PaidAtDisplay =>
        PaidAt.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture);

    public string MonthKey => Months.Key(PaidAt);
}

/// <summary>
/// Month bucketing, kept in one place so the filter dropdown, the monthly table
/// and the per-month summary all agree on what a month is called.
/// </summary>
public static class Months
{
    /// <summary>The sortable key a month is grouped by, <c>2026-08</c>.</summary>
    public static string Key(DateTime? moment) =>
        moment?.ToString("yyyy-MM", CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Dropdown and monthly-table label, <c>Aug 2026</c> (<c>M Y</c>).</summary>
    public static string ShortLabel(string key) =>
        Parse(key)?.ToString("MMM yyyy", CultureInfo.InvariantCulture) ?? key;

    /// <summary>The per-month summary's heading, <c>August 2026</c> (<c>F Y</c>).</summary>
    public static string LongLabel(string key) =>
        Parse(key)?.ToString("MMMM yyyy", CultureInfo.InvariantCulture) ?? key;

    private static DateTime? Parse(string key) =>
        DateTime.TryParseExact(
            key,
            "yyyy-MM",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : null;
}

/// <summary>An entry in the month dropdown. The value is a <c>Y-m</c> key.</summary>
public sealed record MonthOption(string Value, string Label)
{
    /// <summary>The unfiltered first entry the web <c>select</c> opens with.</summary>
    public static MonthOption AllTime { get; } = new(string.Empty, "All time");

    public bool IsAllTime => Value.Length == 0;
}

/// <summary>Billed vs. paid for one month, newest month first in the table.</summary>
public sealed record MonthlyRow(string Month, decimal Billed, decimal Paid);

/// <summary>The four figures shown when a single month is picked.</summary>
public sealed record MonthSummary(
    string Label,
    decimal Billed,
    decimal Paid,
    decimal Remaining,
    int Orders)
{
    public bool IsDue => Remaining > 0;
}

/// <summary>
/// Everything the customer detail screen shows. <paramref name="Sales"/> and
/// <paramref name="Payments"/> are already narrowed to
/// <paramref name="SelectedMonth"/>; <paramref name="Customer"/> and
/// <paramref name="Monthly"/> always cover the whole account, as on the web.
/// </summary>
public sealed record CustomerDetail(
    CustomerRow Customer,
    IReadOnlyList<CustomerSaleRow> Sales,
    IReadOnlyList<CustomerPaymentRow> Payments,
    IReadOnlyList<MonthlyRow> Monthly,
    IReadOnlyList<MonthOption> MonthOptions,
    string? SelectedMonth,
    MonthSummary? MonthSummary)
{
    /// <summary>The month picker is hidden when the account has no activity at all.</summary>
    public bool HasMonths => MonthOptions.Count > 0;
}
