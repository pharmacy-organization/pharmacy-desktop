using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Catalog;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for the bulk product importer. Port of the
/// <c>ProductRepository::findByCode/create/addBatch</c> calls
/// <c>ImportProductsService</c> makes, plus the category/company/formula
/// lookups it caches per run.
/// </summary>
public sealed class ImportProductsRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IImportProductsRepository
{
    public async Task<IReadOnlySet<ulong>> ExistingCategoryIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return (await db.Categories.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<IReadOnlySet<ulong>> ExistingCompanyIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return (await db.Companies.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<IReadOnlyDictionary<string, ulong>> ExistingFormulaIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var formulas = await db.Formulas.AsNoTracking()
            .Select(f => new { f.Id, f.Name })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);

        foreach (var formula in formulas)
        {
            map[formula.Name] = formula.Id;
        }

        return map;
    }

    public Task<ImportRowOutcome> ImportRowAsync(
        ImportRow row, ulong? formulaId, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                ulong? resolvedFormulaId = null;

                if (formulaId is null && row.Formula is { } name)
                {
                    var formula = await db.Formulas.FirstOrDefaultAsync(f => f.Name == name, token);

                    if (formula is null)
                    {
                        formula = new Formula { Name = name, CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now };
                        db.Formulas.Add(formula);
                        await db.SaveChangesAsync(token);
                    }

                    formulaId = formula.Id;
                    resolvedFormulaId = formula.Id;
                }

                var existing = row.Code.Length > 0
                    ? await db.Products.FirstOrDefaultAsync(p => p.Code == row.Code, token)
                    : null;

                if (existing is not null)
                {
                    db.Quantities.Add(BuildBatch(existing.Id, row));
                    await db.SaveChangesAsync(token);

                    return new ImportRowOutcome(false, resolvedFormulaId, existing.Code ?? row.Code, existing.Name, row.Quantity);
                }

                var product = new Product
                {
                    Name = row.Name.Length > 0 ? row.Name : row.Code,
                    Code = row.Code.Length > 0 ? row.Code : null,
                    FormulaId = formulaId,
                    CategoryId = row.CategoryId,
                    CompanyId = row.CompanyId,
                    LowStockThreshold = row.LowStockThreshold is { } t ? (uint)t : null,
                    AllowsLooseSale = false,
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now,
                };
                db.Products.Add(product);
                await db.SaveChangesAsync(token);

                db.Quantities.Add(BuildBatch(product.Id, row));
                await db.SaveChangesAsync(token);

                return new ImportRowOutcome(true, resolvedFormulaId, product.Code ?? string.Empty, product.Name, row.Quantity);
            },
            cancellationToken);

    /// <summary>
    /// A fresh batch, not a debt-offsetting <c>addStock</c> — the importer
    /// always inserts, matching <c>ProductRepository::addBatch</c>. No stock
    /// invoice groups it; imported batches carry a null
    /// <c>stock_invoice_id</c>, same as on the web.
    /// </summary>
    private static Quantity BuildBatch(ulong productId, ImportRow row) => new()
    {
        ProductId = productId,
        Quantity1 = row.Quantity,
        Remaining = row.Quantity,
        UnitsPerPack = 1,
        LooseRemaining = 0,
        CostPrice = row.CostPrice,
        Tax = 0,
        Discount = 0,
        RetailPrice = row.RetailPrice,
        UnitSellingPrice = row.RetailPrice,
        Amount = row.Amount,
        CostAmount = row.CostAmount,
        ExpiryDate = row.ExpiryDate,
        CreatedAt = DateTime.Now,
        UpdatedAt = DateTime.Now,
    };
}
