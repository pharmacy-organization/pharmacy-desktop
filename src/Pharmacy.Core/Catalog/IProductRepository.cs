namespace Pharmacy.Core.Catalog;

/// <summary>
/// One batch as it will be written, with every derived money field already
/// computed by <see cref="ProductService"/>. The single exception is
/// <c>remaining</c> — see <see cref="IProductRepository.SaveBatchesAsync"/>.
/// </summary>
/// <param name="ClearTaxDiscount">
/// Zero the batch's cost-side tax/discount rates. Set when the cost price
/// changed (the stored rates no longer describe it) and always for a new batch.
/// </param>
/// <param name="LooseRemaining">
/// Null leaves the stored loose pool alone, which is how a debt batch keeps its
/// negative value.
/// </param>
public sealed record BatchWrite(
    ulong? Id,
    int Quantity,
    int UnitsPerPack,
    int? LooseRemaining,
    decimal CostPrice,
    decimal RetailPrice,
    decimal UnitSellingPrice,
    decimal Amount,
    decimal CostAmount,
    DateOnly? ExpiryDate,
    bool ClearTaxDiscount);

/// <summary>
/// Data access for products and their stock batches. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core.
/// </summary>
public interface IProductRepository
{
    /// <summary>
    /// Every live product with its batch aggregates, ordered by name.
    ///
    /// The web screen filters, sorts and pages in SQL because DataTables asks
    /// it to per keystroke. Here the set is read once and worked in memory, as
    /// on the other listing screens — this is the biggest of them, so if a
    /// catalogue ever grows past what one read can carry, this is the method to
    /// push the filters back down into.
    /// </summary>
    Task<IReadOnlyList<ProductRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The product's stock batches, oldest first (FIFO order).</summary>
    Task<IReadOnlyList<BatchRow>> BatchesAsync(ulong productId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether <paramref name="code"/> is already taken, ignoring the product
    /// being edited. Twin of <c>Rule::unique('products','code')->ignore($id)</c>.
    /// </summary>
    Task<bool> CodeExistsAsync(string code, ulong? ignoreId = null, CancellationToken cancellationToken = default);

    /// <summary>Creates the product row alone; batches follow via <see cref="SaveBatchesAsync"/>.</summary>
    Task<ulong> CreateAsync(ProductInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the editable product columns. <c>image</c> and <c>category_id</c>
    /// are not touched — neither is on this client's form.
    /// </summary>
    Task UpdateAsync(ulong id, ProductInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the product's batches in one transaction: updates the ones
    /// carrying an id, inserts the ones without, and deletes any stored batch
    /// not in the list — the same three steps <c>ProductController::update()</c>
    /// runs inside its <c>DB::transaction</c>.
    ///
    /// <c>remaining</c> is the one derived value computed here rather than in
    /// the service, and deliberately so: it is <c>quantity − sold</c>, where
    /// <c>sold</c> has to be read from the stored row <b>inside the same
    /// transaction</b> as the write, or a sale landing between the read and the
    /// write is silently undone. The web app derives it in the same place for
    /// the same reason.
    /// </summary>
    Task SaveBatchesAsync(
        ulong productId,
        IReadOnlyList<BatchWrite> batches,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Soft-deletes the product (<c>Product</c> uses <c>SoftDeletes</c>, so this
    /// stamps <c>deleted_at</c> and leaves its batches and sale history intact).
    /// </summary>
    Task DeleteAsync(ulong id, CancellationToken cancellationToken = default);
}
