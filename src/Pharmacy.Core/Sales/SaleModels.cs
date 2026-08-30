using System.Globalization;
using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Sales;

/// <summary>
/// The two date presets above the orders table. The web screen posts
/// <c>period=week|month</c> alongside an optional date; anything else is
/// ignored there, so there is nothing else to model here.
/// </summary>
public enum OrderPeriod
{
    Week,
    Month,
}

public static class OrderPeriods
{
    public static readonly IReadOnlyList<OrderPeriod> All = [OrderPeriod.Week, OrderPeriod.Month];

    public static string Label(this OrderPeriod period) => period switch
    {
        OrderPeriod.Week => "This week",
        OrderPeriod.Month => "This month",
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
    };

    /// <summary>
    /// The <c>[from, to)</c> range a preset covers, anchored on the picked date
    /// (today when none is picked) — the same anchoring
    /// <c>SaleRepository::ordersQuery()</c> does.
    ///
    /// The web query is a <c>whereBetween</c> against Carbon's
    /// <c>endOfWeek</c>/<c>endOfMonth</c>, which land on 23:59:59.999999. A
    /// half-open upper bound covers the identical set of rows without depending
    /// on how many fractional digits the column keeps.
    /// </summary>
    public static (DateTime From, DateTime To) Window(this OrderPeriod period, DateOnly anchor)
    {
        var date = anchor.ToDateTime(TimeOnly.MinValue);

        return period switch
        {
            // Carbon's startOfWeek is Monday; .NET counts from Sunday.
            OrderPeriod.Week => Span(date.AddDays(-(((int)date.DayOfWeek + 6) % 7)), 7),
            OrderPeriod.Month => Month(date),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
        };

        static (DateTime, DateTime) Span(DateTime from, int days) => (from, from.AddDays(days));

        static (DateTime, DateTime) Month(DateTime date)
        {
            var from = new DateTime(date.Year, date.Month, 1, 0, 0, 0, date.Kind);

            return (from, from.AddMonths(1));
        }
    }
}

/// <summary>What the status pill on an order says.</summary>
public enum OrderStatusKind
{
    Held,
    Completed,
    PartiallyReturned,
    Returned,
}

/// <summary>Which orders the listing asks for. Both parts are optional.</summary>
/// <param name="Date">A single day, or the anchor for <paramref name="Period"/>.</param>
public sealed record OrderFilter(DateOnly? Date = null, OrderPeriod? Period = null);

/// <summary>
/// One row of the orders listing. Held sales never appear — the web query
/// excludes them, because a held cart is recalled at the till rather than
/// reviewed here.
/// </summary>
/// <param name="ReturnCount">How many returns have been booked against the order.</param>
/// <param name="ProductNames">Deduped line-item names, for the search-only Products column.</param>
public sealed record OrderRow(
    ulong Id,
    string Reference,
    string? CustomerName,
    string? CashierName,
    decimal Total,
    int ItemCount,
    int ReturnCount,
    string Status,
    bool IsOnlinePayment,
    decimal OnlineAmount,
    DateTime? CreatedAt,
    IReadOnlyList<string> ProductNames)
{
    public string CustomerDisplay =>
        string.IsNullOrWhiteSpace(CustomerName) ? "Walk-in customer" : CustomerName;

    public string CashierDisplay =>
        string.IsNullOrWhiteSpace(CashierName) ? "—" : CashierName;

    /// <summary>
    /// Mirrors <c>SaleController::statusBadge()</c>: a completed order with any
    /// return against it reads "Partially returned", and only an order whose
    /// every line has come back is flipped to "Returned" by the return service.
    /// </summary>
    public OrderStatusKind StatusKind => Status switch
    {
        SaleStatuses.Held => OrderStatusKind.Held,
        SaleStatuses.Returned => OrderStatusKind.Returned,
        _ => ReturnCount > 0 ? OrderStatusKind.PartiallyReturned : OrderStatusKind.Completed,
    };

    public string StatusLabel => StatusKind switch
    {
        OrderStatusKind.Held => "Held",
        OrderStatusKind.Returned => "Returned",
        OrderStatusKind.PartiallyReturned => "Partially returned",
        _ => "Completed",
    };

    // One flag per pill colour: XAML picks a style class off a boolean, and it
    // cannot compare against an enum member without a converter.
    public bool IsHeld => StatusKind == OrderStatusKind.Held;

    public bool IsCompleted => StatusKind == OrderStatusKind.Completed;

    public bool IsPartiallyReturned => StatusKind == OrderStatusKind.PartiallyReturned;

    public bool IsReturned => StatusKind == OrderStatusKind.Returned;

    /// <summary>The listing's date format: <c>d M Y, h:i A</c>.</summary>
    public string CreatedDisplay =>
        CreatedAt?.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture) ?? "—";

    public string ProductsDisplay =>
        ProductNames.Count == 0 ? "—" : string.Join(" · ", ProductNames);

    /// <summary>
    /// Whether the Return button shows. The web row action asks only for a
    /// completed order; whether anything is actually left to give back is the
    /// return dialog's business.
    /// </summary>
    public bool CanReturn => Status == SaleStatuses.Completed;
}

/// <summary>One sold line on the order detail screen.</summary>
public sealed record OrderItemRow(
    ulong Id,
    string ProductName,
    string SaleMode,
    decimal UnitPrice,
    int Quantity,
    int ReturnedQuantity,
    decimal LineTotal,
    decimal? BasePrice = null)
{
    public bool IsLoose => SaleUnits.IsLoose(SaleMode);

    /// <summary>
    /// The catalogue price this line was sold against — <see cref="UnitPrice"/>
    /// itself when nothing overrode it. The receipt's per-line discount is
    /// this minus <see cref="UnitPrice"/>, so it reads zero on a plain sale.
    /// </summary>
    public decimal EffectiveBasePrice => BasePrice ?? UnitPrice;

    /// <summary>The " · per tablet" suffix the Blade view appends to loose lines.</summary>
    public string LooseNote => IsLoose ? " · per tablet" : string.Empty;

    /// <summary>Quantity still eligible to be returned (sold minus already returned).</summary>
    public int ReturnableQuantity => Math.Max(0, Quantity - ReturnedQuantity);

    public bool CanReturn => ReturnableQuantity > 0;

    /// <summary>The web view prints an em dash rather than a zero here.</summary>
    public string ReturnedDisplay =>
        ReturnedQuantity == 0 ? "—" : ReturnedQuantity.ToString(CultureInfo.InvariantCulture);
}

/// <summary>One line inside a booked return.</summary>
public sealed record OrderReturnLine(int Quantity, string ProductName, string SaleMode)
{
    public bool IsLoose => SaleUnits.IsLoose(SaleMode);

    public string Display =>
        $"{Quantity} × {ProductName}" + (IsLoose ? " · per tablet" : string.Empty);
}

/// <summary>A return booked against an order, as the detail screen lists it.</summary>
public sealed record OrderReturnRow(
    string Reference,
    string? UserName,
    DateTime? CreatedAt,
    string? Reason,
    decimal TotalAmount,
    IReadOnlyList<OrderReturnLine> Items)
{
    public string UserDisplay => string.IsNullOrWhiteSpace(UserName) ? "—" : UserName;

    public string ReasonDisplay => string.IsNullOrWhiteSpace(Reason) ? "—" : Reason;

    public string CreatedDisplay =>
        CreatedAt?.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>A whole order: header money, its sold lines and its return history.</summary>
public sealed record OrderDetail(
    OrderRow Order,
    decimal Subtotal,
    string DiscountType,
    decimal DiscountValue,
    decimal DiscountAmount,
    decimal TaxRate,
    decimal TaxAmount,
    IReadOnlyList<OrderItemRow> Items,
    IReadOnlyList<OrderReturnRow> Returns,
    bool IsCredit = false,
    decimal AmountPaid = 0m,
    decimal OnlineAmount = 0m)
{
    /// <summary>Unpaid balance — the receipt's "Balance Due" line.</summary>
    public decimal BalanceDue => Money.Round(Order.Total - AmountPaid);

    /// <summary>The cash portion of what was actually paid — the rest, if any, went online.</summary>
    public decimal CashAmount => Money.Round(AmountPaid - OnlineAmount);

    /// <summary>Whether the order detail's cash/online payment split shows at all.</summary>
    public bool ShowPaymentSplit => Order.IsOnlinePayment && OnlineAmount > 0;

    /// <summary>"Split payment" once part of the total was cash, "Online" when the whole thing was — mirrors the Blade view's badge label.</summary>
    public string PaymentSplitLabel => OnlineAmount < AmountPaid - 0.005m ? "Split payment" : "Online";

    /// <summary>
    /// Whether the receipt shows the Paid/Balance Due block: less was
    /// collected than the total, not merely whether the sale was flagged
    /// credit at checkout — a credit sale settled later through the ledger
    /// stops showing it on reprint. Port of <c>PosService::receiptData()</c>'s
    /// <c>amount_paid + 0.001 &lt; total</c> check.
    /// </summary>
    public bool ShowCreditBlock => BalanceDue > 0m;

    /// <summary>Percent discounts name their rate; a flat one does not.</summary>
    public string DiscountLabel =>
        DiscountType == "percent" ? $"Discount ({Rate(DiscountValue)}%)" : "Discount";

    /// <summary>The tax row is hidden when no tax was charged, as on the web.</summary>
    public bool ShowTax => TaxAmount > 0;

    public string TaxLabel => $"Tax ({Rate(TaxRate)}%)";

    public bool HasReturns => Returns.Count > 0;

    public decimal RefundTotal => Money.Round(Returns.Sum(r => r.TotalAmount));

    /// <summary>Only a completed order with something left to give back can be returned.</summary>
    public bool IsRefundable =>
        Order.Status == SaleStatuses.Completed && Items.Any(i => i.ReturnableQuantity > 0);

    /// <summary>
    /// What fraction of each gross line the customer actually paid, once the
    /// order's discount and tax are taken into account — the multiplier a
    /// refund is scaled by. Port of <c>SaleReturnService::factor()</c>.
    /// </summary>
    public decimal RefundFactor => Subtotal > 0 ? Money.Round(Total / Subtotal, 6) : 1m;

    private decimal Total => Order.Total;

    /// <summary>
    /// A rate without trailing zeros — "5%" not "5.00%", matching the Blade
    /// view's <c>rtrim(rtrim(number_format(…, 2), '0'), '.')</c>.
    /// </summary>
    private static string Rate(decimal value) =>
        Money.Round(value).ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>One line the user asked to hand back.</summary>
public sealed record ReturnLineInput(ulong SaleItemId, int Quantity);

/// <summary>
/// What came of processing a return. Carries the flash the web controller
/// redirects with on success, and a <see cref="SaveResult"/> carrying the
/// validation message on failure.
/// </summary>
public sealed record ReturnOutcome(SaveResult Result, string Reference, decimal Refund)
{
    public static ReturnOutcome Ok(string reference, decimal refund) =>
        new(SaveResult.Ok(), reference, refund);

    public static ReturnOutcome Failed(string field, string message) =>
        new(SaveResult.Invalid(field, message), string.Empty, 0m);

    public bool Succeeded => Result.Succeeded;

    public string? Message => Result.Message;

    /// <summary>Same wording as <c>SaleReturnController::store()</c>'s redirect flash.</summary>
    public string StatusMessage =>
        $"Return {Reference} processed — refund Rs {Refund.ToString("N2", CultureInfo.InvariantCulture)}.";
}
