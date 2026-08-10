namespace Pharmacy.Core.Stock;

/// <summary>
/// Data access for the Add-quantities builder. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core; the implementation lives in
/// <c>Pharmacy.Data</c>.
/// </summary>
public interface IStockQuantityRepository
{
    /// <summary>
    /// Products for the catalogue grid: optional text search + company
    /// filter. No filter → a default 50 rows; any filter → every match. Twin
    /// of <c>StockQuantityService::search()</c>.
    /// </summary>
    Task<IReadOnlyList<StockQuantityProductOption>> SearchAsync(
        string? term,
        ulong? companyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Appends one new stock batch per item, grouped under a new stock
    /// invoice named <paramref name="invoiceName"/>. A resubmit under the
    /// same <paramref name="idempotencyKey"/> is a no-op that reports
    /// <see cref="StockQuantityResult.Duplicate"/> rather than creating a
    /// second set of batches.
    /// </summary>
    Task<StockQuantityResult> StoreAsync(
        IReadOnlyList<StockQuantityLineInput> items,
        string invoiceName,
        string? idempotencyKey,
        CancellationToken cancellationToken = default);
}
