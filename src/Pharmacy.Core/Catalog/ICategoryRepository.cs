namespace Pharmacy.Core.Catalog;

/// <summary>
/// Data access for the categories screen. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
/// </summary>
public interface ICategoryRepository
{
    /// <summary>
    /// Every category with its live-product count. The whole table is read in
    /// one go rather than paged in SQL: the web screen pages/sorts/searches
    /// server-side because DataTables asks it to, but this is a lookup table of
    /// tens of rows and the view model can filter it in memory.
    /// </summary>
    Task<IReadOnlyList<CategoryRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether <paramref name="slug"/> is already taken, ignoring the row being
    /// edited. Twin of the <c>unique:categories,slug,{id}</c> rule.
    /// </summary>
    Task<bool> SlugExistsAsync(string slug, ulong? ignoreId = null, CancellationToken cancellationToken = default);

    /// <summary>Inserts a category and returns its new id.</summary>
    Task<ulong> CreateAsync(CategoryInput input, string slug, CancellationToken cancellationToken = default);

    /// <summary>Updates the editable columns. <c>allows_loose_sale</c> is left untouched.</summary>
    Task UpdateAsync(ulong id, CategoryInput input, string slug, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hard-deletes the category. <c>products.category_id</c> is
    /// <c>cascadeOnDelete</c>, so MariaDB removes its products — the same
    /// consequence the web screen warns about before submitting.
    /// </summary>
    Task DeleteAsync(ulong id, CancellationToken cancellationToken = default);
}
