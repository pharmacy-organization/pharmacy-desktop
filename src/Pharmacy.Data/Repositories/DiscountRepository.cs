using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Discounts;
using Pharmacy.Core.Enums;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for discount campaign management. The web app's
/// <c>App\Repositories\DiscountRepository</c> counterpart.
/// </summary>
public sealed class DiscountRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IDiscountRepository
{
    public async Task<IReadOnlyList<DiscountRow>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Discounts
            .AsNoTracking()
            .OrderByDescending(d => d.IsActive ?? true)
            .ThenByDescending(d => d.Id)
            .Select(d => new
            {
                Discount = d,
                HasSales = db.Sales.Any(s => s.DiscountId == d.Id),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(r => ToRow(r.Discount, r.HasSales)).ToList();
    }

    public async Task<DiscountRow?> FindAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var discount = await db.Discounts.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (discount is null)
        {
            return null;
        }

        var hasSales = await db.Sales.AsNoTracking().AnyAsync(s => s.DiscountId == id, cancellationToken);

        return ToRow(discount, hasSales);
    }

    public async Task<ulong> CreateAsync(DiscountInput input, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        var discount = new Discount
        {
            Name = input.Name,
            Type = input.Type.Value(),
            Value = input.Value,
            StartsOn = input.StartsOn,
            EndsOn = input.EndsOn,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Discounts.Add(discount);
        await db.SaveChangesAsync(cancellationToken);

        return discount.Id;
    }

    public async Task UpdateAsync(ulong id, DiscountInput input, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Discounts
            .Where(d => d.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(d => d.Name, input.Name)
                    .SetProperty(d => d.Type, input.Type.Value())
                    .SetProperty(d => d.Value, input.Value)
                    .SetProperty(d => d.StartsOn, input.StartsOn)
                    .SetProperty(d => d.EndsOn, input.EndsOn)
                    .SetProperty(d => d.IsActive, input.IsActive)
                    .SetProperty(d => d.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task ToggleAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var discount = await db.Discounts.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

        if (discount is null)
        {
            return;
        }

        discount.IsActive = !(discount.IsActive ?? true);
        discount.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Discounts.Where(d => d.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    private static DiscountRow ToRow(Discount d, bool hasSales) => new(
        d.Id,
        d.Name,
        DiscountTypes.Parse(d.Type),
        d.Value,
        d.StartsOn,
        d.EndsOn,
        d.IsActive ?? true,
        hasSales);
}
