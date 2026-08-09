using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Searches;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>Port of the reporting half of <c>App\Repositories\ProductSearchRepository</c>.</summary>
public sealed class SearchRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : ISearchRepository
{
    public async Task<IReadOnlyList<SearchTermRow>> GroupedBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.ProductSearches
            .AsNoTracking()
            .Where(s => s.CreatedAt >= from && s.CreatedAt < to)
            .GroupBy(s => s.NormalizedTerm)
            .Select(g => new SearchTermRow(
                g.Max(s => s.Term)!,
                g.Key,
                g.Count(),
                g.Max(s => s.CreatedAt)!.Value))
            .OrderByDescending(r => r.Searches)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> DeleteByNormalizedTermAsync(string normalizedTerm, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.ProductSearches
            .Where(s => s.NormalizedTerm == normalizedTerm)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
