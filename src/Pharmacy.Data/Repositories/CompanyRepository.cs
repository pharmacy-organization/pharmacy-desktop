using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Catalog;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for companies. The web app keeps these queries inline in
/// <c>CompanyController</c>; on this side they belong in a repository.
/// </summary>
public sealed class CompanyRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : ICompanyRepository
{
    public async Task<IReadOnlyList<CompanyRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Companies
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CompanyRow(
                c.Id,
                c.Name,
                c.Products.Count(p => p.DeletedAt == null),
                c.CompanySuppliers.Count))
            .ToListAsync(cancellationToken);
    }

    public async Task<CompanyRow?> FindByNameAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // The web app compares LOWER(name) explicitly; MariaDB's default
        // collation is case-insensitive anyway, so a plain equality match here
        // resolves to the same rows.
        return await db.Companies
            .AsNoTracking()
            .Where(c => c.Name == name)
            .Select(c => new CompanyRow(
                c.Id,
                c.Name,
                c.Products.Count(p => p.DeletedAt == null),
                c.CompanySuppliers.Count))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ulong> CreateAsync(
        CompanyInput input,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        var company = new Company
        {
            Name = input.Name,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Companies.Add(company);
        await db.SaveChangesAsync(cancellationToken);

        return company.Id;
    }

    public async Task UpdateAsync(
        ulong id,
        CompanyInput input,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Companies
            .Where(c => c.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(c => c.Name, input.Name)
                    .SetProperty(c => c.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task<bool> HasProductsAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Twin of $company->products()->exists() — Product uses SoftDeletes, so
        // a trashed product does not hold the company hostage.
        return await db.Products
            .AsNoTracking()
            .AnyAsync(p => p.CompanyId == id && p.DeletedAt == null, cancellationToken);
    }

    // One transaction so a company can never be left half-detached if the
    // connection drops between the two statements.
    public Task DeleteAsync(ulong id, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                await db.CompanySuppliers
                    .Where(cs => cs.CompanyId == id)
                    .ExecuteDeleteAsync(token);

                await db.Companies
                    .Where(c => c.Id == id)
                    .ExecuteDeleteAsync(token);
            },
            cancellationToken);
}
