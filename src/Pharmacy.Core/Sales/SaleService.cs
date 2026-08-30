using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Sales;

/// <summary>
/// The orders screen and its returns. Port of <c>SaleController</c> plus the
/// parts of <c>SaleReturnService</c> that do not need the transaction — the
/// rest is documented on <see cref="ISaleRepository.ProcessReturnAsync"/>.
/// </summary>
public sealed class SaleService(ISaleRepository sales)
{
    /// <summary><c>reason</c> is <c>nullable|string|max:255</c> on the web form request.</summary>
    private const int ReasonMaxLength = 255;

    /// <summary>Field max-lengths from <c>StoreSaleRequest</c>.</summary>
    private const int CustomerNameMaxLength = 255;

    private const int CustomerPhoneMaxLength = 30;

    private const int IdempotencyKeyMaxLength = 64;

    public Task<IReadOnlyList<OrderRow>> ListAsync(
        OrderFilter filter,
        CancellationToken cancellationToken = default) =>
        sales.ListAsync(filter, cancellationToken);

    public Task<OrderDetail?> DetailAsync(ulong saleId, CancellationToken cancellationToken = default) =>
        sales.DetailAsync(saleId, cancellationToken);

    /// <summary>
    /// Books a return. The two checks here are the ones
    /// <c>StoreSaleReturnRequest</c> makes before the controller is ever
    /// reached; everything that depends on the stored order is checked inside
    /// the transaction.
    /// </summary>
    public async Task<ReturnOutcome> ProcessReturnAsync(
        ulong saleId,
        IReadOnlyList<ReturnLineInput> lines,
        ulong userId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var wanted = lines.Where(l => l.Quantity > 0).ToList();

        if (wanted.Count == 0)
        {
            return ReturnOutcome.Failed("items", "Select at least one item to return.");
        }

        if (reason is { Length: > ReasonMaxLength })
        {
            return ReturnOutcome.Failed(
                "reason",
                $"The reason may not be greater than {ReasonMaxLength} characters.");
        }

        return await sales.ProcessReturnAsync(saleId, wanted, userId, reason, cancellationToken);
    }

    /// <summary>The most recently completed sale — id/reference only, for the till's "Return last sale" shortcut.</summary>
    public Task<LastSaleResult> LastReturnableSaleAsync(CancellationToken cancellationToken = default) =>
        sales.LatestCompletedSaleAsync(cancellationToken);

    /// <summary>
    /// Corrects a completed sale's payment channel — e.g. it was rung up as
    /// cash in a hurry but was actually paid (fully or partly) via bank
    /// transfer. Clamping to what was actually paid happens in the
    /// repository, alongside the rest of the write.
    /// </summary>
    public Task<OrderDetail?> UpdatePaymentMethodAsync(
        ulong saleId,
        bool isOnline,
        decimal onlineAmount,
        CancellationToken cancellationToken = default) =>
        sales.UpdatePaymentMethodAsync(saleId, isOnline, onlineAmount, cancellationToken);

    /// <summary>Live product search for the till grid.</summary>
    public Task<IReadOnlyList<PosProductOption>> SearchProductsAsync(
        string? term,
        ulong? companyId,
        CancellationToken cancellationToken = default) =>
        sales.SearchProductsAsync(term, companyId, cancellationToken);

    /// <summary>Held sales for the recall bar.</summary>
    public Task<IReadOnlyList<HeldSaleSummary>> HeldSalesAsync(CancellationToken cancellationToken = default) =>
        sales.HeldSalesAsync(cancellationToken);

    /// <summary>Re-price a held sale's lines from the current catalogue for the cart.</summary>
    public Task<ResumeResult> ResumeHeldAsync(ulong saleId, CancellationToken cancellationToken = default) =>
        sales.ResumeHeldAsync(saleId, cancellationToken);

    /// <summary>Discard a held sale from the recall bar.</summary>
    public Task<bool> DiscardHeldAsync(ulong saleId, CancellationToken cancellationToken = default) =>
        sales.DiscardHeldAsync(saleId, cancellationToken);

    /// <summary>A regular customer's usual order, re-priced from today's catalogue.</summary>
    public Task<RepeatOrderResult> RepeatOrderAsync(ulong customerId, CancellationToken cancellationToken = default) =>
        sales.RepeatOrderAsync(customerId, cancellationToken);

    /// <summary>Completed cash orders eligible for in-place editing, for the edit picker.</summary>
    public Task<IReadOnlyList<EditableOrderSummary>> EditableOrdersAsync(
        DateOnly? date = null,
        CancellationToken cancellationToken = default) =>
        sales.EditableOrdersAsync(date, cancellationToken);

    /// <summary>Load a completed sale into the edit cart.</summary>
    public Task<OrderEditResult> OrderForEditAsync(ulong saleId, CancellationToken cancellationToken = default) =>
        sales.OrderForEditAsync(saleId, cancellationToken);

    /// <summary>
    /// Saves an in-place edit. The checks here are the ones
    /// <c>UpdateSaleRequest</c> makes before the controller is ever reached;
    /// everything that depends on live stock/pricing, plus whether the sale
    /// is still editable at all, is checked inside the repository's
    /// transaction.
    /// </summary>
    public async Task<CheckoutOutcome> UpdateSaleAsync(
        ulong saleId,
        SaleEditInput input,
        ulong cashierId,
        CancellationToken cancellationToken = default)
    {
        if (input.Items.Count == 0)
        {
            return CheckoutOutcome.Failed("items", "The items field is required.");
        }

        foreach (var item in input.Items)
        {
            if (item.Quantity < 1)
            {
                return CheckoutOutcome.Failed("items", "Each item's quantity must be at least 1.");
            }
        }

        if (input.DiscountType != DiscountTypes.Fixed && input.DiscountType != DiscountTypes.Percent)
        {
            return CheckoutOutcome.Failed("discount_type", "The selected discount type is invalid.");
        }

        if (input.DiscountValue < 0)
        {
            return CheckoutOutcome.Failed("discount_value", "The discount value field must be at least 0.");
        }

        if (input.TaxRate is < 0 or > 100)
        {
            return CheckoutOutcome.Failed("tax_rate", "The tax rate field must be between 0 and 100.");
        }

        if (input.CustomerName is { Length: > CustomerNameMaxLength })
        {
            return CheckoutOutcome.Failed(
                "customer_name",
                $"The customer name field must not be greater than {CustomerNameMaxLength} characters.");
        }

        return await sales.UpdateSaleAsync(saleId, input, cashierId, cancellationToken);
    }

    /// <summary>
    /// Records a checkout. The checks here are the ones <c>StoreSaleRequest</c>
    /// makes before the controller is ever reached; everything that depends on
    /// live stock/pricing is checked inside the repository's transaction.
    /// </summary>
    public async Task<CheckoutOutcome> CheckoutAsync(
        CheckoutInput input,
        ulong cashierId,
        CancellationToken cancellationToken = default)
    {
        if (input.Items.Count == 0)
        {
            return CheckoutOutcome.Failed("items", "The items field is required.");
        }

        foreach (var item in input.Items)
        {
            if (item.Quantity < 1)
            {
                return CheckoutOutcome.Failed("items", "Each item's quantity must be at least 1.");
            }
        }

        if (input.DiscountType != DiscountTypes.Fixed && input.DiscountType != DiscountTypes.Percent)
        {
            return CheckoutOutcome.Failed("discount_type", "The selected discount type is invalid.");
        }

        if (input.DiscountValue < 0)
        {
            return CheckoutOutcome.Failed("discount_value", "The discount value field must be at least 0.");
        }

        if (input.TaxRate is < 0 or > 100)
        {
            return CheckoutOutcome.Failed("tax_rate", "The tax rate field must be between 0 and 100.");
        }

        if (!SaleStatuses.Sellable.Contains(input.Status))
        {
            return CheckoutOutcome.Failed("status", "The selected status is invalid.");
        }

        if (input.IsCredit && string.IsNullOrWhiteSpace(input.CustomerName))
        {
            return CheckoutOutcome.Failed("customer_name", "The customer name field is required when is credit is true.");
        }

        if (input.CustomerName is { Length: > CustomerNameMaxLength })
        {
            return CheckoutOutcome.Failed(
                "customer_name",
                $"The customer name field must not be greater than {CustomerNameMaxLength} characters.");
        }

        if (input.CustomerPhone is { Length: > CustomerPhoneMaxLength })
        {
            return CheckoutOutcome.Failed(
                "customer_phone",
                $"The customer phone field must not be greater than {CustomerPhoneMaxLength} characters.");
        }

        if (input.IdempotencyKey is { Length: > IdempotencyKeyMaxLength })
        {
            return CheckoutOutcome.Failed(
                "idempotency_key",
                $"The idempotency key field must not be greater than {IdempotencyKeyMaxLength} characters.");
        }

        return await sales.RecordSaleAsync(input, cashierId, cancellationToken);
    }
}
