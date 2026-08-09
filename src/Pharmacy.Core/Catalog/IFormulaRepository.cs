namespace Pharmacy.Core.Catalog;

/// <summary>
/// Data access for the formulas screen. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
///
/// There is no delete: products reference formulas, and the web app registers
/// no <c>destroy</c> route and no <c>formulas.delete</c> permission. Do not add
/// one here alone.
/// </summary>
public interface IFormulaRepository
{
    /// <summary>
    /// Every formula with its live-product count. Read whole, then
    /// searched/sorted/paged in memory — same reasoning as
    /// <see cref="ICategoryRepository.ListAsync"/>.
    /// </summary>
    Task<IReadOnlyList<FormulaRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether <paramref name="name"/> is already taken, ignoring the row being
    /// edited. Twin of <c>Rule::unique('formulas', 'name')->ignore($id)</c>.
    /// </summary>
    Task<bool> NameExistsAsync(string name, ulong? ignoreId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// The formula with this name, or null. Backs the reuse-rather-than-collide
    /// rule <c>FormulaController::quickStore()</c> applies when the product form
    /// creates one on the fly.
    /// </summary>
    Task<FormulaRow?> FindByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<ulong> CreateAsync(FormulaInput input, CancellationToken cancellationToken = default);

    Task UpdateAsync(ulong id, FormulaInput input, CancellationToken cancellationToken = default);
}
