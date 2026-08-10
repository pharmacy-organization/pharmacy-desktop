namespace Pharmacy.Core.Catalog;

/// <summary>One row's write, done inside its own transaction. Port of the two outcomes <c>ImportProductsService::importRow</c> returns.</summary>
/// <param name="ResolvedFormulaId">
/// Set whenever a formula name was resolved or created this call, so the
/// caller can cache it and skip resolving that name again on a later row.
/// </param>
public sealed record ImportRowOutcome(bool Created, ulong? ResolvedFormulaId, string Code, string Name, int Quantity);

/// <summary>
/// Data access for the bulk product importer. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core; the implementation lives in
/// <c>Pharmacy.Data</c>.
/// </summary>
public interface IImportProductsRepository
{
    /// <summary>Every category id that exists — the run's whitelist for an out-of-range/deleted sheet value.</summary>
    Task<IReadOnlySet<ulong>> ExistingCategoryIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Every company id that exists — same purpose as <see cref="ExistingCategoryIdsAsync"/>.</summary>
    Task<IReadOnlySet<ulong>> ExistingCompanyIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Every formula, name (case-insensitive) → id — the run's starting cache.</summary>
    Task<IReadOnlyDictionary<string, ulong>> ExistingFormulaIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports one row inside its own transaction: matched by
    /// <see cref="ImportRow.Code"/> against an existing product, it appends a
    /// batch; otherwise it creates the product and its first batch.
    ///
    /// <paramref name="formulaId"/> is used directly when the caller's cache
    /// already resolved <see cref="ImportRow.Formula"/>; otherwise (when it is
    /// null and <see cref="ImportRow.Formula"/> is set) the name is
    /// resolved-or-created here, inside the same transaction, so a failed row
    /// does not leave an orphan formula behind.
    /// </summary>
    Task<ImportRowOutcome> ImportRowAsync(
        ImportRow row,
        ulong? formulaId,
        CancellationToken cancellationToken = default);
}
