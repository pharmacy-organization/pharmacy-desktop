using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Suppliers;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for suppliers and their supply/payment ledger. Port of
/// <c>SupplierController</c> and <c>SupplierSupplyController</c>'s queries,
/// plus <c>SupplierSupply::recordPayment()</c>.
/// </summary>
public sealed class SupplierRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : ISupplierRepository
{
    public async Task<IReadOnlyList<SupplierRow>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Suppliers
            .AsNoTracking()
            .Where(s => s.DeletedAt == null)
            .OrderBy(s => s.Name)
            .Select(s => new SupplierRow(s.Id, s.Name, s.Phone, s.Email, s.IsActive ?? false))
            .ToListAsync(cancellationToken);
    }

    public async Task<SupplierProfile?> FindAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var supplier = await db.Suppliers
            .AsNoTracking()
            .Where(s => s.Id == id && s.DeletedAt == null)
            .FirstOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return null;
        }

        var companies = await db.CompanySuppliers
            .AsNoTracking()
            .Where(cs => cs.SupplierId == id)
            .Include(cs => cs.Company)
            .OrderBy(cs => cs.Company.Name)
            .Select(cs => new { cs.CompanyId, cs.Company.Name })
            .ToListAsync(cancellationToken);

        return new SupplierProfile(
            supplier.Id,
            supplier.Name,
            supplier.Phone,
            supplier.Email,
            supplier.Address,
            supplier.Notes,
            supplier.IsActive ?? false,
            companies.Select(c => c.CompanyId).ToList(),
            companies.Select(c => c.Name).ToList());
    }

    public async Task<IReadOnlyList<SupplierSupplyRow>> SuppliesForAsync(
        ulong supplierId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var supplies = await db.SupplierSupplies
            .AsNoTracking()
            .Where(s => s.SupplierId == supplierId && s.DeletedAt == null)
            .Include(s => s.SupplierSupplyPayments.Where(p => p.DeletedAt == null))
            .OrderByDescending(s => s.SuppliedAt)
            .ThenByDescending(s => s.Id)
            .ToListAsync(cancellationToken);

        return supplies.Select(s => new SupplierSupplyRow(
            s.Id,
            s.Reference,
            s.Description,
            s.TotalAmount,
            s.PaidAmount,
            s.RemainingAmount,
            s.ReceiptImage,
            s.SuppliedAt,
            s.SupplierSupplyPayments
                .OrderByDescending(p => p.PaidAt)
                .ThenByDescending(p => p.Id)
                .Select(p => new SupplierPaymentRow(p.Id, p.Amount, p.Note, p.PaidAt))
                .ToList()))
            .ToList();
    }

    public async Task<bool> HasSuppliesAsync(ulong supplierId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.SupplierSupplies
            .AsNoTracking()
            .AnyAsync(s => s.SupplierId == supplierId && s.DeletedAt == null, cancellationToken);
    }

    public Task<ulong> CreateAsync(SupplierInput input, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var now = DateTime.Now;

                var supplier = new Supplier
                {
                    Name = input.Name,
                    Phone = input.Phone,
                    Email = input.Email,
                    Address = input.Address,
                    Notes = input.Notes,
                    IsActive = input.IsActive,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                db.Suppliers.Add(supplier);
                await db.SaveChangesAsync(token);

                AddCompanyLinks(db, supplier.Id, input.CompanyIds, now);
                await db.SaveChangesAsync(token);

                return supplier.Id;
            },
            cancellationToken);

    public Task UpdateAsync(ulong id, SupplierInput input, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var supplier = await db.Suppliers.FirstAsync(s => s.Id == id, token);
                var now = DateTime.Now;

                supplier.Name = input.Name;
                supplier.Phone = input.Phone;
                supplier.Email = input.Email;
                supplier.Address = input.Address;
                supplier.Notes = input.Notes;
                supplier.IsActive = input.IsActive;
                supplier.UpdatedAt = now;

                await db.CompanySuppliers.Where(cs => cs.SupplierId == id).ExecuteDeleteAsync(token);
                AddCompanyLinks(db, id, input.CompanyIds, now);

                await db.SaveChangesAsync(token);
            },
            cancellationToken);

    private static void AddCompanyLinks(PharmacyDbContext db, ulong supplierId, IReadOnlyList<ulong> companyIds, DateTime now)
    {
        foreach (var companyId in companyIds.Distinct())
        {
            db.CompanySuppliers.Add(new CompanySupplier
            {
                SupplierId = supplierId,
                CompanyId = companyId,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }
    }

    public async Task DeleteAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        await db.Suppliers
            .Where(s => s.Id == id)
            .ExecuteUpdateAsync(
                set => set.SetProperty(s => s.DeletedAt, now).SetProperty(s => s.UpdatedAt, now),
                cancellationToken);
    }

    public Task<ulong> AddSupplyAsync(ulong supplierId, SupplyInput input, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var now = DateTime.Now;
                var suppliedAt = input.SuppliedAt ?? DateOnly.FromDateTime(now);
                var total = Money.Round(input.TotalAmount);
                var paid = Money.Round(input.PaidAmount);
                var remaining = Money.Round(Math.Max(0, total - paid));

                var supply = new SupplierSupply
                {
                    SupplierId = supplierId,
                    Reference = input.Reference,
                    Description = input.Description,
                    TotalAmount = total,
                    PaidAmount = paid,
                    RemainingAmount = remaining,
                    SuppliedAt = suppliedAt,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                db.SupplierSupplies.Add(supply);
                await db.SaveChangesAsync(token);

                // The up-front payment is the first ledger entry — paid/remaining
                // on the supply itself are already set above.
                if (paid > 0)
                {
                    db.SupplierSupplyPayments.Add(new SupplierSupplyPayment
                    {
                        SupplierSupplyId = supply.Id,
                        Amount = paid,
                        Note = "Initial payment",
                        PaidAt = suppliedAt,
                        CreatedAt = now,
                        UpdatedAt = now,
                    });

                    await db.SaveChangesAsync(token);
                }

                return supply.Id;
            },
            cancellationToken);

    public async Task<decimal> RemainingAmountAsync(ulong supplyId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.SupplierSupplies
            .AsNoTracking()
            .Where(s => s.Id == supplyId)
            .Select(s => s.RemainingAmount)
            .FirstAsync(cancellationToken);
    }

    public Task RecordSupplyPaymentAsync(
        ulong supplyId,
        decimal amount,
        DateOnly? paidAt,
        string? note,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var supply = await db.SupplierSupplies.FirstAsync(s => s.Id == supplyId, token);
                var now = DateTime.Now;

                db.SupplierSupplyPayments.Add(new SupplierSupplyPayment
                {
                    SupplierSupplyId = supplyId,
                    Amount = amount,
                    Note = note,
                    PaidAt = paidAt ?? DateOnly.FromDateTime(now),
                    CreatedAt = now,
                    UpdatedAt = now,
                });

                supply.PaidAmount = Money.Round(supply.PaidAmount + amount);
                supply.RemainingAmount = Money.Round(Math.Max(0, supply.TotalAmount - supply.PaidAmount));
                supply.UpdatedAt = now;

                await db.SaveChangesAsync(token);
            },
            cancellationToken);

    public async Task DeleteSupplyAsync(ulong supplyId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        await db.SupplierSupplies
            .Where(s => s.Id == supplyId)
            .ExecuteUpdateAsync(
                set => set.SetProperty(s => s.DeletedAt, now).SetProperty(s => s.UpdatedAt, now),
                cancellationToken);
    }
}
