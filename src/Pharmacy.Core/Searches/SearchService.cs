using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Searches;

/// <summary>
/// Port of <c>App\Services\ProductSearchService</c>'s reporting side —
/// <c>SearchInsightController</c> shows admins which searches turned up
/// nothing, so stock or the catalog can be fixed. Logging a miss
/// (<c>logMiss()</c>) is not ported: that happens from the storefront/POS
/// search box, neither of which exists on this side yet.
/// </summary>
public sealed class SearchService(ISearchRepository searches)
{
    public Task<IReadOnlyList<SearchTermRow>> ListAsync(FinancialPeriod period, CancellationToken cancellationToken = default)
    {
        var (from, to) = period.Range();

        return searches.GroupedBetweenAsync(from, to, cancellationToken);
    }

    /// <summary>Headline figures for the selected period, derived from the same grouped set the list shows.</summary>
    public async Task<SearchSummary> SummaryAsync(FinancialPeriod period, CancellationToken cancellationToken = default)
    {
        var rows = await ListAsync(period, cancellationToken);

        return new SearchSummary(rows.Sum(r => r.Searches), rows.Count);
    }

    /// <summary>Dismiss a not-found term: remove all its miss rows. Returns rows deleted.</summary>
    public Task<int> PurgeAsync(string normalizedTerm, CancellationToken cancellationToken = default) =>
        searches.DeleteByNormalizedTermAsync(normalizedTerm, cancellationToken);
}
