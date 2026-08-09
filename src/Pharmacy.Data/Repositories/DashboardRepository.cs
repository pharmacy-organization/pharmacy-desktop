using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Dashboard;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Port of the web app's <c>DashboardRepository</c>. Revenue/COGS/expense
/// aggregates used to be copy-pasted in here too, which let the dashboard and
/// the Financials report drift apart; both web and this side now read those
/// from <c>FinancialRepository</c> alone (see <see cref="FinancialRepository"/>),
/// leaving this class with only the query that is genuinely dashboard-only.
/// </summary>
public sealed class DashboardRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IDashboardRepository
{
    public async Task<IReadOnlyList<InventorySlice>> InventoryByCategoryAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Inner joins, so a product with no category drops out — as on the web.
        var rows = await (
                from q in db.Quantities.AsNoTracking()
                join p in db.Products on q.ProductId equals p.Id
                join c in db.Categories on p.CategoryId equals c.Id
                where p.DeletedAt == null
                group q by new { c.Id, c.Name } into g
                select new { g.Key.Name, Units = g.Sum(x => x.Remaining) })
            .OrderByDescending(r => r.Units)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new InventorySlice(r.Name, r.Units)).ToList();
    }
}
