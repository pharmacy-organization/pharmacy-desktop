using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Customers;
using Pharmacy.Core.Enums;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for the credit-customer ledger — port of the back-office half
/// of the web app's <c>CustomerRepository</c>.
/// </summary>
public sealed class CustomerRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : ICustomerRepository
{
    public async Task<IReadOnlyList<CustomerRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await Rows(db)
            // The web table opens on Name ascending.
            .OrderBy(c => c.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<CustomerRow?> FindAsync(
        ulong customerId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await Rows(db)
            .FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerSaleRow>> SalesForAsync(
        ulong customerId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Sales
            .AsNoTracking()
            .Where(s => s.CustomerId == customerId)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new CustomerSaleRow(
                s.Id,
                s.Reference,
                s.CreatedAt,
                s.SaleItems.Count,
                s.Total,
                s.AmountPaid,
                s.User.Name,
                s.Status,
                s.SaleReturns.Count))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerPaymentRow>> PaymentsForAsync(
        ulong customerId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.CustomerPayments
            .AsNoTracking()
            .Where(p => p.CustomerId == customerId)
            .OrderByDescending(p => p.PaidAt)
            .Select(p => new CustomerPaymentRow(
                p.PaidAt,
                p.Amount,
                p.Sale != null ? p.Sale.Reference : null,
                p.Note,
                p.User != null ? p.User.Name : null))
            .ToListAsync(cancellationToken);
    }

    public async Task RecordPaymentAsync(
        ulong customerId,
        decimal amount,
        string? note,
        ulong userId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        db.CustomerPayments.Add(new CustomerPayment
        {
            CustomerId = customerId,
            // Null sale_id is what distinguishes a dues collection from the
            // payment logged against a sale at checkout.
            SaleId = null,
            UserId = userId,
            Amount = amount,
            Note = note,
            PaidAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerLookup>> SearchAsync(
        string term,
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var like = $"%{term}%";

        return await db.Customers
            .AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .Where(c => EF.Functions.Like(c.Name, like) || (c.Phone != null && EF.Functions.Like(c.Phone, like)))
            .OrderByDescending(c => c.CreatedAt)
            .Take(limit)
            .Select(c => new CustomerLookup(c.Id, c.Name, c.Phone))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerRegular>> RegularsAsync(
        string? term = null,
        int limit = 25,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var completed = db.Sales.Where(s => s.Status == SaleStatuses.Completed);

        var query = db.Customers
            .AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .Where(c => completed.Any(s => s.CustomerId == c.Id));

        if (!string.IsNullOrWhiteSpace(term))
        {
            var like = $"%{term}%";
            query = query.Where(c => EF.Functions.Like(c.Name, like) || (c.Phone != null && EF.Functions.Like(c.Phone, like)));
        }

        return await query
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Phone,
                OrderCount = completed.Count(s => s.CustomerId == c.Id),
                LastOrderAt = completed.Where(s => s.CustomerId == c.Id).Max(s => (DateTime?)s.CreatedAt),
            })
            .OrderByDescending(c => c.LastOrderAt)
            .Take(limit)
            .Select(c => new CustomerRegular(c.Id, c.Name, c.Phone, c.OrderCount, c.LastOrderAt))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The listing projection, shared by the table and the detail header.
    ///
    /// The sums cover every sale on the customer whatever its status, matching
    /// <c>withSum('sales as billed_sum', 'total')</c> — a customer with no
    /// sales or no payments sums to null in SQL, hence the nullable cast.
    /// Soft-deleted customers are excluded, which Eloquent's SoftDeletes scope
    /// does for the web query.
    /// </summary>
    private static IQueryable<CustomerRow> Rows(PharmacyDbContext db) =>
        db.Customers
            .AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .Select(c => new CustomerRow(
                c.Id,
                c.Name,
                c.Phone,
                c.Sales.Count,
                c.Sales.Sum(s => (decimal?)s.Total) ?? 0m,
                c.CustomerPayments.Sum(p => (decimal?)p.Amount) ?? 0m));
}
