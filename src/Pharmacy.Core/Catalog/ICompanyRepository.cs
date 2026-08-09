namespace Pharmacy.Core.Catalog;

/// <summary>
/// Data access for the companies screen. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
/// </summary>
public interface ICompanyRepository
{
    /// <summary>
    /// Every company with its product and supplier counts. Read whole, then
    /// searched/sorted/paged in memory — same reasoning as
    /// <see cref="ICategoryRepository.ListAsync"/>.
    /// </summary>
    Task<IReadOnlyList<CompanyRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// A company whose name matches case-insensitively, or null. Backs the
    /// reuse-rather-than-duplicate rule <c>CompanyController::quickStore()</c>
    /// applies when the product form creates one on the fly.
    /// </summary>
    Task<CompanyRow?> FindByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<ulong> CreateAsync(CompanyInput input, CancellationToken cancellationToken = default);

    Task UpdateAsync(ulong id, CompanyInput input, CancellationToken cancellationToken = default);

    /// <summary>Live (non-soft-deleted) products carrying the company — the delete guard.</summary>
    Task<bool> HasProductsAsync(ulong id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Detaches the company's suppliers and deletes it, in one transaction.
    /// <c>company_supplier.company_id</c> is <c>cascadeOnDelete</c> so the
    /// detach is redundant at the DB level, but the web app does it explicitly
    /// and this keeps the two readable side by side.
    /// </summary>
    Task DeleteAsync(ulong id, CancellationToken cancellationToken = default);
}
