namespace Pharmacy.Core.Stock;

/// <summary>
/// The Add-quantities builder: appending stock batches to existing products
/// outside a purchase invoice. Port of <c>App\Services\StockQuantityService</c>.
/// </summary>
public sealed class StockQuantityService(IStockQuantityRepository repository)
{
    /// <summary>The <c>max:255</c> on <c>invoice_name</c> — the column is <c>VARCHAR(255)</c>.</summary>
    private const int InvoiceNameMaxLength = 255;

    public Task<IReadOnlyList<StockQuantityProductOption>> SearchAsync(
        string? term, ulong? companyId, CancellationToken cancellationToken = default) =>
        repository.SearchAsync(term, companyId, cancellationToken);

    /// <summary>
    /// The two checks <c>StoreStockQuantitiesRequest</c> makes before the
    /// controller is ever reached; everything else — the established pack
    /// size, the debt-batch offset, the loose-sale toggle — is computed
    /// inside the repository's transaction against the stored product.
    /// </summary>
    public async Task<StockQuantityOutcome> StoreAsync(
        IReadOnlyList<StockQuantityLineInput> items,
        string invoiceName,
        string? idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var name = invoiceName?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            return StockQuantityOutcome.Invalid("invoice_name", "The invoice name field is required.");
        }

        if (name.Length > InvoiceNameMaxLength)
        {
            return StockQuantityOutcome.Invalid(
                "invoice_name", $"The invoice name may not be greater than {InvoiceNameMaxLength} characters.");
        }

        if (items.Count == 0)
        {
            return StockQuantityOutcome.Invalid("items", "Select at least one product to add.");
        }

        var result = await repository.StoreAsync(items, name, idempotencyKey, cancellationToken);

        return StockQuantityOutcome.Ok(result);
    }
}
