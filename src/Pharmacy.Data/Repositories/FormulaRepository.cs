using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Catalog;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for formulas. The web app keeps these queries inline in
/// <c>FormulaController</c>; on this side they belong in a repository.
/// </summary>
public sealed class FormulaRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IFormulaRepository
{
    public async Task<IReadOnlyList<FormulaRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Formulas
            .AsNoTracking()
            .OrderBy(f => f.Name)
            .Select(f => new FormulaRow(
                f.Id,
                f.Name,
                f.Products.Count(p => p.DeletedAt == null)))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> NameExistsAsync(
        string name,
        ulong? ignoreId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // MariaDB's default collation is case-insensitive, so this matches the
        // same rows Laravel's unique rule would — and the same rows the unique
        // index itself protects.
        return await db.Formulas
            .AsNoTracking()
            .AnyAsync(f => f.Name == name && (ignoreId == null || f.Id != ignoreId), cancellationToken);
    }

    public async Task<FormulaRow?> FindByNameAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Formulas
            .AsNoTracking()
            .Where(f => f.Name == name)
            .Select(f => new FormulaRow(
                f.Id,
                f.Name,
                f.Products.Count(p => p.DeletedAt == null)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ulong> CreateAsync(
        FormulaInput input,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        var formula = new Formula
        {
            Name = input.Name,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Formulas.Add(formula);
        await db.SaveChangesAsync(cancellationToken);

        return formula.Id;
    }

    public async Task UpdateAsync(
        ulong id,
        FormulaInput input,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Formulas
            .Where(f => f.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(f => f.Name, input.Name)
                    .SetProperty(f => f.UpdatedAt, DateTime.Now),
                cancellationToken);
    }
}
