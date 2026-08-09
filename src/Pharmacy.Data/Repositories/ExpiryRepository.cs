using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Expiry;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for expiry management. Port of the queries inline in
/// <c>QuantityRepository::expiryQuery/countByStatus</c> on the web side.
/// </summary>
public sealed class ExpiryRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IExpiryRepository
{
    public async Task<IReadOnlyList<ExpiryBatchRow>> ListAsync(
        ExpiryStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var query = Scoped(db.Quantities.AsNoTracking(), status);

        var rows = await query
            .Select(q => new
            {
                q.Id,
                ProductName = q.Product.Name,
                q.Remaining,
                q.ExpiryDate,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new ExpiryBatchRow(
                r.Id,
                r.ProductName,
                r.Remaining,
                r.ExpiryDate,
                ExpiryStatuses.ForDate(r.ExpiryDate)))
            .ToList();
    }

    public async Task<ExpirySummary> SummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.Now);
        var soon = today.AddDays(ExpiryStatuses.SoonDays);

        var expired = await Scoped(db.Quantities.AsNoTracking(), ExpiryStatus.Expired, today, soon)
            .CountAsync(cancellationToken);
        var expiringSoon = await Scoped(db.Quantities.AsNoTracking(), ExpiryStatus.ExpiringSoon, today, soon)
            .CountAsync(cancellationToken);
        var ok = await Scoped(db.Quantities.AsNoTracking(), ExpiryStatus.Ok, today, soon)
            .CountAsync(cancellationToken);
        var unset = await Scoped(db.Quantities.AsNoTracking(), ExpiryStatus.Unset, today, soon)
            .CountAsync(cancellationToken);

        return new ExpirySummary(expired, expiringSoon, ok, unset);
    }

    public async Task SetExpiryAsync(
        ulong quantityId,
        DateOnly? expiryDate,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Quantities
            .Where(q => q.Id == quantityId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(q => q.ExpiryDate, expiryDate)
                    .SetProperty(q => q.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    /// <summary>Constrains a query to batches matching the given expiry status, mirroring <c>scopeStatus</c>.</summary>
    private static IQueryable<Entities.Quantity> Scoped(
        IQueryable<Entities.Quantity> query,
        ExpiryStatus? status)
    {
        if (status is null)
        {
            return query;
        }

        var today = DateOnly.FromDateTime(DateTime.Now);
        var soon = today.AddDays(ExpiryStatuses.SoonDays);

        return Scoped(query, status.Value, today, soon);
    }

    private static IQueryable<Entities.Quantity> Scoped(
        IQueryable<Entities.Quantity> query,
        ExpiryStatus status,
        DateOnly today,
        DateOnly soon) => status switch
        {
            ExpiryStatus.Expired => query.Where(q => q.ExpiryDate != null && q.ExpiryDate < today),
            ExpiryStatus.ExpiringSoon => query.Where(
                q => q.ExpiryDate != null && q.ExpiryDate >= today && q.ExpiryDate <= soon),
            ExpiryStatus.Ok => query.Where(q => q.ExpiryDate != null && q.ExpiryDate > soon),
            ExpiryStatus.Unset => query.Where(q => q.ExpiryDate == null),
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}
