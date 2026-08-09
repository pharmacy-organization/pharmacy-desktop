namespace Pharmacy.Core.Searches;

/// <summary>
/// Data access for search insights. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
/// </summary>
public interface ISearchRepository
{
    /// <summary>One row per distinct normalized term in the window, most-searched first.</summary>
    Task<IReadOnlyList<SearchTermRow>> GroupedBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Removes every miss row for a normalized term. Returns rows deleted.</summary>
    Task<int> DeleteByNormalizedTermAsync(string normalizedTerm, CancellationToken cancellationToken = default);
}
