using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Financials;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Port of <c>App\Repositories\FinancialRepository</c> — the single source of
/// truth for revenue, COGS and receivables math on this side. The Dashboard
/// delegates to this repository for the same figures (see
/// <see cref="DashboardRepository"/>'s remarks) precisely so the two screens
/// cannot drift apart, as they did on the web app until it was refactored the
/// same way.
/// </summary>
public sealed class FinancialRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IFinancialRepository
{
    public async Task<SalesAggregate> SalesAggregateAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var row = await db.Sales
            .AsNoTracking()
            .Where(s => SaleStatuses.Transacted.Contains(s.Status) && s.CreatedAt >= from && s.CreatedAt < to)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Subtotal = g.Sum(s => s.Subtotal),
                Discount = g.Sum(s => s.DiscountAmount),
                Tax = g.Sum(s => s.TaxAmount),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var revenue = await SalesRevenueBetweenAsync(from, to, cancellationToken);

        return new SalesAggregate(revenue, row?.Count ?? 0, row?.Subtotal ?? 0m, row?.Discount ?? 0m, row?.Tax ?? 0m);
    }

    public async Task<decimal> SalesRevenueBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        var billed = await BilledRevenueBetweenAsync(from, to, cancellationToken);
        var refunds = await RefundsBetweenAsync(from, to, credit: null, cancellationToken);

        return Money.Round(billed - refunds);
    }

    public async Task<decimal> BilledRevenueBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var total = await db.Sales
            .AsNoTracking()
            .Where(s => SaleStatuses.Transacted.Contains(s.Status) && s.CreatedAt >= from && s.CreatedAt < to)
            .SumAsync(s => s.Total, cancellationToken);

        return Money.Round(total);
    }

    public async Task<decimal> CashReceivedBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var walkIn = await db.Sales
            .AsNoTracking()
            .Where(s => SaleStatuses.Transacted.Contains(s.Status)
                && s.CustomerId == null
                && s.CreatedAt >= from && s.CreatedAt < to)
            .SumAsync(s => s.AmountPaid, cancellationToken);

        var ledger = await db.CustomerPayments
            .AsNoTracking()
            .Where(p => p.PaidAt >= from && p.PaidAt < to)
            .SumAsync(p => p.Amount, cancellationToken);

        var refunded = await RefundsBetweenAsync(from, to, credit: false, cancellationToken);

        return Money.Round(walkIn + ledger - refunded);
    }

    public async Task<decimal> RefundsBetweenAsync(
        DateTime from,
        DateTime to,
        bool? credit = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.SaleReturns
            .AsNoTracking()
            .Where(r => r.CreatedAt >= from && r.CreatedAt < to);

        query = credit switch
        {
            true => query.Where(r => r.Sale.CustomerId != null),
            false => query.Where(r => r.Sale.CustomerId == null),
            null => query,
        };

        return await query.SumAsync(r => r.TotalAmount, cancellationToken);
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
    /// Cost of goods sold in [from, to). Never joins <c>sale_return_items</c> —
    /// COGS is fixed at what was originally sold and does not shrink when a
    /// return comes back later, in this period or any other.
    ///
    /// Prefers each line's frozen <c>unit_cost</c> snapshot (taken at sale
    /// time, so a later edit to a batch's cost or pack size never retroactively
    /// re-values an old sale); only legacy lines with no snapshot fall back to
    /// the batch/average computation.
    /// </summary>
    public async Task<decimal> CogsBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        const string packCost = "COALESCE(NULLIF(q.cost_amount, 0) / NULLIF(q.quantity, 0), q.cost_price, c.cost, 0)";
        const string unitsPerPack = "COALESCE(q.units_per_pack, c.units_per_pack, 1)";
        var packSize = $"CASE WHEN {unitsPerPack} < 1 THEN 1 ELSE {unitsPerPack} END";
        var unitCostExpr = $"({packCost} / CASE WHEN sale_items.sale_mode = 'unit' THEN {packSize} ELSE 1 END)";

        var placeholders = string.Join(", ", SaleStatuses.Transacted.Select((_, i) => $"{{{i + 2}}}"));

        var sql = $$"""
            SELECT COALESCE(SUM(sale_items.quantity * COALESCE(sale_items.unit_cost, {{unitCostExpr}})), 0) AS Value
            FROM sale_items
            JOIN sales ON sales.id = sale_items.sale_id
            LEFT JOIN quantities q ON q.id = sale_items.batch_id
            LEFT JOIN ({{AveragePackCostSql}}) c ON c.product_id = sale_items.product_id
            WHERE sales.created_at >= {0} AND sales.created_at < {1}
              AND sales.status IN ({{placeholders}})
            """;

        object[] args = [from, to, .. SaleStatuses.Transacted];

        var value = await db.Database.SqlQueryRaw<decimal>(sql, args).SingleAsync(cancellationToken);

        return Money.Round(value);
    }

    public async Task<decimal> OnlineReceivedBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // A sale can split its total across cash and online, so sum each
        // sale's online_amount (not the whole amount_paid), not gated on
        // IsOnlinePayment — that flag and online_amount are kept in sync by
        // the till/update-payment writes, so the filter is redundant and the
        // column is the source of truth either way.
        var total = await db.Sales
            .AsNoTracking()
            .Where(s => SaleStatuses.Transacted.Contains(s.Status)
                && s.CreatedAt >= from && s.CreatedAt < to)
            .SumAsync(s => s.OnlineAmount, cancellationToken);

        return Money.Round(total);
    }

    public async Task<decimal> ExpensesBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var fromDate = DateOnly.FromDateTime(from);
        var toDate = DateOnly.FromDateTime(to);

        return await db.Expenses
            .AsNoTracking()
            .Where(e => e.SpentOn >= fromDate && e.SpentOn < toDate)
            .SumAsync(e => e.Amount, cancellationToken);
    }

    public async Task<CustomerReceivables> CustomerReceivablesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var billedByCustomer = await db.Sales
            .AsNoTracking()
            .Where(s => SaleStatuses.Transacted.Contains(s.Status) && s.CustomerId != null)
            .GroupBy(s => s.CustomerId!.Value)
            .Select(g => new { CustomerId = g.Key, Billed = g.Sum(s => s.Total) })
            .ToListAsync(cancellationToken);

        var paidByCustomer = await db.CustomerPayments
            .AsNoTracking()
            .GroupBy(p => p.CustomerId)
            .Select(g => new { CustomerId = g.Key, Paid = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(g => g.CustomerId, g => g.Paid, cancellationToken);

        var liveCustomerIds = await db.Customers
            .AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);
        var liveIds = liveCustomerIds.ToHashSet();

        var outstanding = 0m;
        var count = 0;

        foreach (var row in billedByCustomer)
        {
            if (!liveIds.Contains(row.CustomerId))
            {
                continue;
            }

            var paid = paidByCustomer.GetValueOrDefault(row.CustomerId);
            var balance = row.Billed - paid;

            outstanding += row.Billed;

            if (balance > 0.005m)
            {
                count++;
            }
        }

        var totalPaid = paidByCustomer.Values.Sum();

        return new CustomerReceivables(Money.Round(outstanding - totalPaid), count);
    }

    public async Task<SupplierDebt> SupplierDebtAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var live = db.SupplierSupplies.AsNoTracking().Where(s => s.DeletedAt == null);

        var row = await live
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Outstanding = g.Sum(s => s.RemainingAmount),
                Billed = g.Sum(s => s.TotalAmount),
                Paid = g.Sum(s => s.PaidAmount),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var unpaid = live.Where(s => s.RemainingAmount > 0);

        var unpaidCount = await unpaid.CountAsync(cancellationToken);
        var supplierCount = await unpaid.Select(s => s.SupplierId).Distinct().CountAsync(cancellationToken);

        return new SupplierDebt(
            row?.Outstanding ?? 0m,
            row?.Billed ?? 0m,
            row?.Paid ?? 0m,
            unpaidCount,
            supplierCount);
    }

    public async Task<IReadOnlyList<SupplierOwed>> SuppliersOwedAsync(
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.SupplierSupplies
            .AsNoTracking()
            .Where(s => s.DeletedAt == null)
            .GroupBy(s => new { s.SupplierId, s.Supplier.Name })
            .Select(g => new { g.Key.Name, Outstanding = g.Sum(s => s.RemainingAmount) })
            .Where(g => g.Outstanding > 0)
            .OrderByDescending(g => g.Outstanding)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new SupplierOwed(r.Name, r.Outstanding)).ToList();
    }

    public async Task<IReadOnlyList<TopProduct>> TopProductsAsync(
        DateTime from,
        DateTime to,
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.SaleItems
            .AsNoTracking()
            .Where(i => SaleStatuses.Transacted.Contains(i.Sale.Status)
                && i.Sale.CreatedAt >= from && i.Sale.CreatedAt < to)
            .GroupBy(i => i.ProductName)
            .Select(g => new
            {
                Name = g.Key,
                Units = g.Sum(i => (int)i.Quantity),
                Revenue = g.Sum(i => i.LineTotal),
            })
            .OrderByDescending(g => g.Revenue)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new TopProduct(r.Name, r.Units, r.Revenue)).ToList();
    }

    public async Task<int> ActiveSuppliersAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Suppliers
            .AsNoTracking()
            .Where(s => s.DeletedAt == null && s.IsActive == true)
            .CountAsync(cancellationToken);
    }

    public async Task<int> SuppliersAddedBetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Suppliers
            .AsNoTracking()
            .Where(s => s.DeletedAt == null && s.CreatedAt >= from && s.CreatedAt < to)
            .CountAsync(cancellationToken);
    }
}
