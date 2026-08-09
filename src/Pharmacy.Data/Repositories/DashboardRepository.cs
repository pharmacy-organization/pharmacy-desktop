using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Dashboard;
using Pharmacy.Core.Enums;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Port of the web app's <c>DashboardRepository</c> plus the two
/// <c>FinancialRepository</c> aggregates it delegates to. Those live in one
/// class on the web side precisely so the dashboard and the Financials report
/// cannot drift apart; keep that property here too — if this file and the
/// financials port ever both define revenue, one of them is wrong.
/// </summary>
public sealed class DashboardRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IDashboardRepository
{
    public async Task<decimal> CashReceivedBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Walk-in (non-credit) sales are paid in full at checkout and are never
        // written to the customer ledger, so their amount_paid is counted here
        // directly, dated by the sale.
        var walkIn = await db.Sales
            .AsNoTracking()
            .Where(s => SaleStatuses.Transacted.Contains(s.Status)
                && s.CustomerId == null
                && s.CreatedAt >= from && s.CreatedAt <= to)
            .SumAsync(s => s.AmountPaid, cancellationToken);

        // Every credit-sale receipt — the checkout part-payment and later dues
        // payments alike — is logged to customer_payments, dated by paid_at.
        var ledger = await db.CustomerPayments
            .AsNoTracking()
            .Where(p => p.PaidAt >= from && p.PaidAt <= to)
            .SumAsync(p => p.Amount, cancellationToken);

        var refunded = await RefundsBetweenAsync(db, from, to, credit: false, cancellationToken);

        return Money.Round(walkIn + ledger - refunded);
    }

    /// <summary>
    /// Refunds paid out on returns processed in the window, dated by the
    /// return. <paramref name="credit"/> selects the stream: <c>false</c> =
    /// returns against walk-in sales (cash out), <c>true</c> = returns against
    /// pay-later sales (debt cancelled), <c>null</c> = both.
    /// </summary>
    private static async Task<decimal> RefundsBetweenAsync(
        PharmacyDbContext db,
        DateTime from,
        DateTime to,
        bool? credit,
        CancellationToken cancellationToken)
    {
        var query = db.SaleReturns
            .AsNoTracking()
            .Where(r => r.CreatedAt >= from && r.CreatedAt <= to);

        query = credit switch
        {
            true => query.Where(r => r.Sale.CustomerId != null),
            false => query.Where(r => r.Sale.CustomerId == null),
            null => query,
        };

        return await query.SumAsync(r => r.TotalAmount, cancellationToken);
    }

    public async Task<decimal> CogsBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sold = await ScalarAsync(db, SoldCostSql, from, to, withStatuses: true, cancellationToken);
        var returned = await ScalarAsync(db, ReturnedCostSql, from, to, withStatuses: false, cancellationToken);

        return Money.Round(sold - returned);
    }

    public async Task<decimal> ExpenseTotalBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // spent_on is a DATE column and the web app filters it with whereDate,
        // so only the date part of the bounds takes part in the comparison.
        var fromDate = DateOnly.FromDateTime(from);
        var toDate = DateOnly.FromDateTime(to);

        return await db.Expenses
            .AsNoTracking()
            .Where(e => e.SpentOn >= fromDate && e.SpentOn < toDate)
            .SumAsync(e => e.Amount, cancellationToken);
    }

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

    /// <summary>
    /// Per-product average pack cost and pack size, used when a sold line has
    /// no batch left to read the real cost from.
    /// </summary>
    private const string AveragePackCostSql = """
        SELECT product_id,
               AVG(COALESCE(NULLIF(cost_amount, 0) / NULLIF(quantity, 0), cost_price)) AS cost,
               AVG(CASE WHEN units_per_pack < 1 OR units_per_pack IS NULL THEN 1 ELSE units_per_pack END) AS units_per_pack
        FROM quantities
        GROUP BY product_id
        """;

    /// <summary>
    /// Cost of a single sold/returned unit: the batch's pack cost (falling back
    /// to the product average) divided by the pack size, but only when the line
    /// was sold loose (<c>sale_mode = 'unit'</c>).
    /// </summary>
    private static string UnitCostExpr(string items)
    {
        const string packCost = "COALESCE(NULLIF(q.cost_amount, 0) / NULLIF(q.quantity, 0), q.cost_price, c.cost, 0)";
        const string unitsPerPack = "COALESCE(q.units_per_pack, c.units_per_pack, 1)";
        var packSize = $"CASE WHEN {unitsPerPack} < 1 THEN 1 ELSE {unitsPerPack} END";

        return $"({packCost} / CASE WHEN {items}.sale_mode = 'unit' THEN {packSize} ELSE 1 END)";
    }

    /// <summary>
    /// Written as raw SQL rather than LINQ on purpose: it is a line-by-line
    /// transcription of the web app's COGS query, and the two must stay
    /// comparable by eye. <c>{0}</c>/<c>{1}</c> are the window bounds; status
    /// placeholders are appended by <see cref="ScalarAsync"/>.
    /// </summary>
    private static string SoldCostSql => $$"""
        SELECT COALESCE(SUM(sale_items.quantity * {{UnitCostExpr("sale_items")}}), 0) AS Value
        FROM sale_items
        JOIN sales ON sales.id = sale_items.sale_id
        LEFT JOIN quantities q ON q.id = sale_items.batch_id
        LEFT JOIN ({{AveragePackCostSql}}) c ON c.product_id = sale_items.product_id
        WHERE sales.created_at BETWEEN {0} AND {1}
        """;

    /// <summary>
    /// Returns carry no status filter — a return is a return whatever the sale
    /// it came from now reads as.
    /// </summary>
    private static string ReturnedCostSql => $$"""
        SELECT COALESCE(SUM(sale_return_items.quantity * {{UnitCostExpr("sale_return_items")}}), 0) AS Value
        FROM sale_return_items
        JOIN sale_returns ON sale_returns.id = sale_return_items.sale_return_id
        LEFT JOIN sale_items si ON si.id = sale_return_items.sale_item_id
        LEFT JOIN quantities q ON q.id = si.batch_id
        LEFT JOIN ({{AveragePackCostSql}}) c ON c.product_id = sale_return_items.product_id
        WHERE sale_returns.created_at BETWEEN {0} AND {1}
        """;

    private static async Task<decimal> ScalarAsync(
        PharmacyDbContext db,
        string sql,
        DateTime from,
        DateTime to,
        bool withStatuses,
        CancellationToken cancellationToken)
    {
        var args = new List<object> { from, to };

        if (withStatuses)
        {
            // Built as placeholders rather than inlined so the status literals
            // travel as bound parameters like every other value.
            var placeholders = string.Join(
                ", ",
                SaleStatuses.Transacted.Select((_, i) => $"{{{args.Count + i}}}"));

            sql += $" AND sales.status IN ({placeholders})";
            args.AddRange(SaleStatuses.Transacted);
        }

        return await db.Database
            .SqlQueryRaw<decimal>(sql, [.. args])
            .SingleAsync(cancellationToken);
    }
}
