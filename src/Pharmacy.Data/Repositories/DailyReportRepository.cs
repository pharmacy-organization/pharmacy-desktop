using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Reports;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Port of the several web repositories <c>DailyReportService</c> reads from
/// (<c>SaleRepository</c>, <c>ExpenseRepository</c>, <c>ProductRepository</c>,
/// <c>LoanRepository</c>, <c>SaleReturnRepository</c>), consolidated into one
/// class here since the desktop side has no full Loans screen (or repository)
/// of its own yet — only the read queries this report needs.
/// </summary>
public sealed class DailyReportRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IDailyReportRepository
{
    public async Task<IReadOnlyList<SaleOnDateRow>> InvoicesOnDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var (from, to) = DayBounds(date);

        var rows = await db.Sales
            .AsNoTracking()
            .Include(s => s.User)
            .Where(s => SaleStatuses.Transacted.Contains(s.Status) && s.CreatedAt >= from && s.CreatedAt < to)
            .OrderBy(s => s.Id)
            .ToListAsync(cancellationToken);

        return rows
            .Select(s => new SaleOnDateRow(s.Reference, s.CreatedAt!.Value, s.User.Name, s.Total, s.AmountPaid, s.IsOnlinePayment))
            .ToList();
    }

    public async Task<IReadOnlyList<ExpenseOnDateRow>> ExpensesOnDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Expenses
            .AsNoTracking()
            .Include(e => e.User)
            .Where(e => e.SpentOn == date)
            .OrderByDescending(e => e.Id)
            .ToListAsync(cancellationToken);

        return rows
            .Select(e => new ExpenseOnDateRow(e.Title, CategoryLabel(e.Category), e.User?.Name ?? "—", e.Amount))
            .ToList();
    }

    public async Task<IReadOnlyList<StockInvoiceOnDateRow>> StockInvoicesOnDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var (from, to) = DayBounds(date);

        var invoices = await db.StockInvoices
            .AsNoTracking()
            .Include(i => i.Quantities).ThenInclude(q => q.Product)
            .Where(i => i.CreatedAt >= from && i.CreatedAt < to)
            .OrderBy(i => i.Id)
            .ToListAsync(cancellationToken);

        return invoices
            .Select(i =>
            {
                var names = i.Quantities
                    .Select(q => q.Product?.Name ?? "—")
                    .Distinct()
                    .ToList();
                var shown = string.Join(", ", names.Take(4));
                var extra = names.Count - 4;

                return new StockInvoiceOnDateRow(
                    i.Name,
                    i.CreatedAt!.Value,
                    extra > 0 ? $"{shown} +{extra} more" : shown,
                    i.Quantities.Count,
                    Money.Round(i.Quantities.Sum(q => q.CostAmount)),
                    i.Quantities.Select(q => q.Id).ToList());
            })
            .ToList();
    }

    public async Task<IReadOnlyList<LoanGivenRow>> LoansGivenOnAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Loans
            .AsNoTracking()
            .Include(l => l.Borrower)
            .Include(l => l.User)
            .Where(l => l.BorrowedOn == date)
            .OrderBy(l => l.Id)
            .Select(l => new
            {
                l.CreatedAt,
                Borrower = l.Borrower.Name,
                l.Borrower.Phone,
                Staff = l.User != null ? l.User.Name : null,
                l.DueOn,
                l.Amount,
                Paid = l.LoanPayments.Sum(p => (decimal?)p.Amount) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new LoanGivenRow(r.CreatedAt, r.Borrower, r.Phone, r.Staff, r.DueOn, r.Amount, r.Paid))
            .ToList();
    }

    public async Task<IReadOnlyList<LoanPaymentRow>> LoanPaymentsOnAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var (from, to) = DayBounds(date);

        var rows = await db.LoanPayments
            .AsNoTracking()
            .Include(p => p.Loan).ThenInclude(l => l.Borrower)
            .Include(p => p.User)
            .Where(p => p.PaidAt >= from && p.PaidAt < to)
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.PaidAt,
                Borrower = p.Loan.Borrower.Name,
                p.Loan.Borrower.Phone,
                Staff = p.User != null ? p.User.Name : null,
                p.Loan.DueOn,
                p.Amount,
                LoanAmount = p.Loan.Amount,
                LoanPaidTotal = p.Loan.LoanPayments.Sum(x => (decimal?)x.Amount) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new LoanPaymentRow(r.PaidAt, r.Borrower, r.Phone, r.Staff, r.DueOn, r.Amount, r.LoanAmount, r.LoanPaidTotal))
            .ToList();
    }

    public async Task<IReadOnlyList<ReturnOnDateRow>> ReturnsOnDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var (from, to) = DayBounds(date);

        var rows = await db.SaleReturns
            .AsNoTracking()
            .Include(r => r.Sale)
            .Include(r => r.User)
            .Where(r => r.CreatedAt >= from && r.CreatedAt < to)
            .OrderBy(r => r.Id)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new ReturnOnDateRow(
                r.Reference,
                r.CreatedAt!.Value,
                r.Sale?.Reference,
                r.Sale?.Id,
                r.Sale?.CreatedAt,
                r.Sale?.CustomerId is not null,
                r.User?.Name,
                r.TotalAmount))
            .ToList();
    }

    public async Task<decimal> CostSoldFromBatchesOnDateAsync(
        IReadOnlyList<ulong> batchIds,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        if (batchIds.Count == 0)
        {
            return 0m;
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var (from, to) = DayBounds(date);

        const string packCost = "COALESCE(NULLIF(q.cost_amount, 0) / NULLIF(q.quantity, 0), q.cost_price, 0)";
        const string packSize = "CASE WHEN q.units_per_pack < 1 OR q.units_per_pack IS NULL THEN 1 ELSE q.units_per_pack END";
        var unitCostExpr = $"COALESCE(sale_items.unit_cost, ({packCost} / CASE WHEN sale_items.sale_mode = 'unit' THEN {packSize} ELSE 1 END))";

        var statusPlaceholders = string.Join(", ", SaleStatuses.Transacted.Select((_, i) => $"{{{i + 2}}}"));
        var batchPlaceholders = string.Join(", ", batchIds.Select((_, i) => $"{{{i + 2 + SaleStatuses.Transacted.Count}}}"));

        var sql = $$"""
            SELECT COALESCE(SUM(sale_items.quantity * {{unitCostExpr}}), 0) AS Value
            FROM sale_items
            JOIN sales ON sales.id = sale_items.sale_id
            JOIN quantities q ON q.id = sale_items.batch_id
            WHERE sales.created_at >= {0} AND sales.created_at < {1}
              AND sales.status IN ({{statusPlaceholders}})
              AND sale_items.batch_id IN ({{batchPlaceholders}})
            """;

        object[] args = [from, to, .. SaleStatuses.Transacted, .. batchIds.Select(id => (object)id)];

        var value = await db.Database.SqlQueryRaw<decimal>(sql, args).SingleAsync(cancellationToken);

        return Money.Round(value);
    }

    private static (DateTime From, DateTime To) DayBounds(DateOnly date)
    {
        var from = date.ToDateTime(TimeOnly.MinValue);

        return (from, from.AddDays(1));
    }

    private static string CategoryLabel(string category) =>
        category.Length == 0 ? category : char.ToUpperInvariant(category[0]) + category[1..];
}
