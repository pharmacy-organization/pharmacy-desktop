using System.Globalization;
using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Sales;

/// <summary>One cart line as the till sends it — priced server-side, never trusted from the client.</summary>
/// <param name="UnitPrice">A one-off price for this line only (a discount or a markup); null keeps the catalogue price.</param>
public sealed record CartLineInput(
    ulong ProductId,
    int Quantity,
    string SaleMode,
    decimal? UnitPrice = null);

/// <summary>A checkout request. Port of what <c>StoreSaleRequest</c> validates.</summary>
/// <param name="OnlineAmount">
/// The online portion when <see cref="IsOnlinePayment"/> is set; null (or ≥
/// the total) means paid in full online, less than the total splits the rest
/// to cash. Ignored on a credit sale. Port of <c>StoreSaleRequest</c>'s
/// <c>online_amount</c>.
/// </param>
public sealed record CheckoutInput(
    IReadOnlyList<CartLineInput> Items,
    string DiscountType,
    decimal DiscountValue,
    decimal TaxRate,
    string Status,
    string? CustomerName = null,
    string? CustomerPhone = null,
    bool IsCredit = false,
    bool IsOnlinePayment = false,
    decimal? AmountPaid = null,
    decimal? OnlineAmount = null,
    ulong? ResumeId = null,
    string? IdempotencyKey = null);

/// <summary>One product as the till's live search returns it.</summary>
/// <param name="UnitPrice">Per-loose-unit price — set only when <see cref="AllowsLooseSale"/>.</param>
/// <param name="UnitsPerPack">Pack size backing the loose price — set only when <see cref="AllowsLooseSale"/>.</param>
/// <param name="UnitStock">Total loose units available (opened + unopened packs) — set only when <see cref="AllowsLooseSale"/>.</param>
public sealed record PosProductOption(
    ulong Id,
    string? Code,
    string Name,
    string? FormulaName,
    string? CompanyName,
    string? CategoryName,
    int RemainingStock,
    decimal Price,
    decimal Cost,
    bool AllowsLooseSale,
    decimal? UnitPrice,
    int? UnitsPerPack,
    int? UnitStock)
{
    /// <summary>
    /// Exclusive per-product sell mode: loose (tablet) for a loose-enabled
    /// product, pack otherwise — mirrors the till grid's
    /// <c>const loose = p.loose &amp;&amp; p.unit_price != null</c>, never both.
    /// </summary>
    public string SaleMode => AllowsLooseSale ? SaleUnits.Unit : SaleUnits.Pack;

    public string SaleModeLabel => SaleUnits.Label(SaleMode);

    public decimal EffectivePrice => AllowsLooseSale ? UnitPrice ?? 0m : Price;

    public int EffectiveStock => AllowsLooseSale ? UnitStock ?? 0 : RemainingStock;

    public string PriceDisplay => "Rs " + EffectivePrice.ToString("N2", CultureInfo.InvariantCulture);

    public string CodeDisplay => string.IsNullOrWhiteSpace(Code) ? "—" : Code;

    public string CompanyDisplay => string.IsNullOrWhiteSpace(CompanyName) ? "—" : CompanyName;
}

/// <summary>One held sale as the recall bar lists it.</summary>
public sealed record HeldSaleSummary(
    ulong Id,
    string Reference,
    string? CustomerName,
    decimal Total,
    int ItemCount,
    DateTime? CreatedAt)
{
    public string CustomerDisplay => string.IsNullOrWhiteSpace(CustomerName) ? "Walk-in customer" : CustomerName;

    /// <summary>The recall bar's date format: <c>d M, h:i A</c>.</summary>
    public string HeldDisplay => CreatedAt?.ToString("dd MMM, hh:mm tt", CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>
/// The most recently completed sale — id/reference only, so the till's
/// "Return last sale" shortcut knows which order to open in the return
/// dialog without the cashier hunting through the orders picker. Port of
/// <c>PosService::lastReturnableSale()</c>.
/// </summary>
public sealed record LastSaleResult(bool Found, ulong? SaleId, string? Reference)
{
    public static LastSaleResult NotFound() => new(false, null, null);
}

/// <summary>One held line re-priced from the current catalogue for the cart, on resume.</summary>
public sealed record ResumeCartLine(
    ulong ProductId,
    string Name,
    string? Category,
    string Mode,
    decimal Price,
    decimal Cost,
    decimal? Override,
    int Stock,
    int Quantity);

/// <summary>What resuming a held sale hands back to the till.</summary>
public sealed record ResumeResult(
    bool Found,
    string? CustomerName,
    string DiscountType,
    decimal DiscountValue,
    IReadOnlyList<ResumeCartLine> Items,
    IReadOnlyList<string> Dropped)
{
    public static ResumeResult NotFound() => new(false, null, DiscountTypes.Fixed, 0m, [], []);
}

/// <summary>
/// A regular customer's last completed order, re-priced from today's
/// catalogue, for the till's repeat-order picker. Port of
/// <c>PosService::repeatOrder()</c>.
/// </summary>
public sealed record RepeatOrderResult(
    bool Found,
    ulong? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    int Orders,
    IReadOnlyList<ResumeCartLine> Items,
    IReadOnlyList<string> Dropped)
{
    public static RepeatOrderResult NotFound() => new(false, null, null, null, 0, [], []);
}

/// <summary>
/// One completed cash order eligible for in-place editing, for the till's
/// order-edit picker. Port of <c>PosService::posOrders()</c> /
/// <c>SaleRepository::editableOrders()</c>.
/// </summary>
public sealed record EditableOrderSummary(
    ulong Id,
    string Reference,
    string? CustomerName,
    string? CashierName,
    int ItemCount,
    decimal Total,
    bool IsOnlinePayment,
    DateTime? CreatedAt)
{
    public string CustomerDisplay => string.IsNullOrWhiteSpace(CustomerName) ? "Walk-in customer" : CustomerName;

    public string CashierDisplay => string.IsNullOrWhiteSpace(CashierName) ? "—" : CashierName;

    public string TimeDisplay => CreatedAt?.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>
/// A completed sale's lines, re-priced from today's catalogue for the edit
/// cart — a twin of <see cref="ResumeResult"/> that also carries the sale's
/// reference, since editing writes back to that same row. Port of
/// <c>PosService::orderForEdit()</c>.
/// </summary>
public sealed record OrderEditResult(
    bool Found,
    ulong SaleId,
    string? Reference,
    string? CustomerName,
    string DiscountType,
    decimal DiscountValue,
    IReadOnlyList<ResumeCartLine> Items,
    IReadOnlyList<string> Dropped)
{
    public static OrderEditResult NotFound() => new(false, 0, null, null, DiscountTypes.Fixed, 0m, [], []);
}

/// <summary>
/// An in-place edit of an existing completed sale — add/remove items, change
/// quantities or the order discount, keeping the sale's id/reference/date.
/// Port of what <c>UpdateSaleRequest</c> validates. Unlike
/// <see cref="CheckoutInput"/> there is no status/credit/hold/idempotency: a
/// completed sale with nothing returned may be edited, credit sales included
/// — a credit sale keeps whatever was actually paid (clamped to the new
/// total) instead of being marked fully paid.
/// </summary>
public sealed record SaleEditInput(
    IReadOnlyList<CartLineInput> Items,
    string DiscountType,
    decimal DiscountValue,
    decimal TaxRate,
    string? CustomerName = null);

/// <summary>What came of recording a sale at the till.</summary>
public sealed record CheckoutOutcome(SaveResult Result, OrderDetail? Order)
{
    public static CheckoutOutcome Ok(OrderDetail order) => new(SaveResult.Ok(), order);

    public static CheckoutOutcome Failed(string field, string message) =>
        new(SaveResult.Invalid(field, message), null);

    public bool Succeeded => Result.Succeeded;

    public string? Message => Result.Message;
}

/// <summary>
/// A cart line failed a rule that depends on live stock/pricing data — thrown
/// from inside the checkout transaction (mirrors the web app's
/// <c>ValidationException</c> thrown inside <c>DB::transaction</c>, which rolls
/// the write back and turns into a 422). Caught at the repository boundary and
/// turned into a <see cref="CheckoutOutcome"/> so the till never sees a raw
/// exception for an expected refusal — a bad product id, no price set, a
/// below-cost override, loose-selling a pack-only product.
/// </summary>
public sealed class PosValidationException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
