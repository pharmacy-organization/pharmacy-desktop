using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Discounts;
using Pharmacy.Core.Enums;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>Port of <c>App\Repositories\DiscountReportRepository</c>.</summary>
public sealed class DiscountReportRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IDiscountReportRepository
{
    public async Task<DiscountSummary> SummaryAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sales = await DiscountedSalesAsync(db, from, to, cancellationToken);

        var discount = 0m;
        var subtotal = 0m;
        var fixedTotal = 0m;
        var percentTotal = 0m;
        var lineTotal = 0m;

        foreach (var (sale, lineDiscount) in sales)
        {
            discount += sale.DiscountAmount + lineDiscount;
            subtotal += sale.Subtotal;
            lineTotal += lineDiscount;

            if (sale.DiscountType == "fixed")
            {
                fixedTotal += sale.DiscountAmount;
            }
            else if (sale.DiscountType == "percent")
            {
                percentTotal += sale.DiscountAmount;
            }
        }

        return new DiscountSummary(Money.Round(discount), sales.Count, Money.Round(subtotal), Money.Round(fixedTotal), Money.Round(percentTotal), Money.Round(lineTotal));
    }

    public async Task<IReadOnlyList<DailyDiscountRow>> DailyAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sales = await DiscountedSalesAsync(db, from, to, cancellationToken);

        return sales
            .GroupBy(x => DateOnly.FromDateTime(x.Sale.CreatedAt!.Value))
            .OrderBy(g => g.Key)
            .Select(g => new DailyDiscountRow(
                g.Key,
                g.Count(),
                Money.Round(g.Sum(x => x.Sale.DiscountAmount + x.LineDiscount))))
            .ToList();
    }

    public async Task<IReadOnlyList<MonthlyDiscountRow>> MonthlyAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sales = await DiscountedSalesAsync(db, from, to, cancellationToken);

        return sales
            .GroupBy(x => new { x.Sale.CreatedAt!.Value.Year, x.Sale.CreatedAt!.Value.Month })
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new MonthlyDiscountRow(
                g.Key.Year,
                g.Key.Month,
                g.Count(),
                Money.Round(g.Sum(x => x.Sale.DiscountAmount + x.LineDiscount))))
            .ToList();
    }

    public async Task<IReadOnlyList<DiscountOrderRow>> OrdersAsync(
        DateTime from,
        DateTime to,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sales = await DiscountedSalesAsync(db, from, to, cancellationToken);

        return sales
            .OrderByDescending(x => x.Sale.CreatedAt)
            .Take(limit)
            .Select(x => new DiscountOrderRow(
                x.Sale.Id,
                x.Sale.Reference,
                x.Sale.CreatedAt!.Value,
                x.Sale.User?.Name,
                x.Sale.DiscountType,
                x.Sale.DiscountValue,
                x.LineDiscount,
                x.Sale.Subtotal,
                x.Sale.DiscountAmount,
                x.Sale.Total))
            .ToList();
    }

    /// <summary>
    /// Transacted sales in the window that carried any discount — a sale-level
    /// amount, a per-line discount, or both — with each sale's per-line
    /// discount total attached. Fetched once per call and reused by every
    /// aggregate above; the row count for one report window is small enough
    /// (Financials-report scale) that grouping in memory is simpler than four
    /// separate raw-SQL queries and cannot drift from them.
    /// </summary>
    private static async Task<List<(Sale Sale, decimal LineDiscount)>> DiscountedSalesAsync(
        PharmacyDbContext db,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        var lineDiscounts = await db.SaleItems
            .AsNoTracking()
            .Where(i => i.BasePrice != null && i.BasePrice > i.UnitPrice)
            .GroupBy(i => i.SaleId)
            .Select(g => new { SaleId = g.Key, LineDiscount = g.Sum(i => (i.BasePrice!.Value - i.UnitPrice) * i.Quantity) })
            .ToDictionaryAsync(g => g.SaleId, g => g.LineDiscount, cancellationToken);

        var sales = await db.Sales
            .AsNoTracking()
            .Include(s => s.User)
            .Where(s => SaleStatuses.Transacted.Contains(s.Status) && s.CreatedAt >= from && s.CreatedAt < to)
            .ToListAsync(cancellationToken);

        return sales
            .Select(s => (Sale: s, LineDiscount: lineDiscounts.GetValueOrDefault(s.Id)))
            .Where(x => x.Sale.DiscountAmount > 0 || x.LineDiscount > 0)
            .ToList();
    }
}
