using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Catalog;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for products and their stock batches.
///
/// Soft deletes are not configured as an EF global query filter (the scaffold
/// does not generate one), so every read here spells out
/// <c>DeletedAt == null</c> — the same rows Laravel's <c>SoftDeletes</c> scope
/// would return. Leaving it off one query silently resurrects deleted products
/// on this client only.
/// </summary>
public sealed class ProductRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IProductRepository
{
    public async Task<IReadOnlyList<ProductRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products
            .AsNoTracking()
            .Where(p => p.DeletedAt == null)
            .OrderBy(p => p.Name)
            .Select(p => new ProductRow(
                p.Id,
                p.Name,
                p.Code,
                p.Image,
                p.FormulaId,
                p.Formula!.Name,
                p.CompanyId,
                p.Company!.Name,
                p.AllowsLooseSale,
                p.LowStockThreshold,
                p.Quantities.Count,
                // withSum over an empty relation is null on the web and 0 here;
                // both render as 0, and Sum on an empty set is already 0.
                p.Quantities.Sum(q => q.Quantity1),
                p.Quantities.Sum(q => q.Remaining),
                p.Quantities.Sum(q => q.Amount),
                p.Quantities.Sum(q => q.CostAmount)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BatchRow>> BatchesAsync(
        ulong productId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Quantities
            .AsNoTracking()
            .Where(q => q.ProductId == productId)
            // Ascending id is the FIFO order the till consumes batches in, so
            // the edit screen lists them the way stock actually moves.
            .OrderBy(q => q.Id)
            .Select(q => new BatchRow(
                q.Id,
                q.Quantity1,
                q.Remaining,
                q.UnitsPerPack,
                q.LooseRemaining,
                q.CostPrice,
                q.RetailPrice,
                q.UnitSellingPrice,
                q.Amount,
                q.CostAmount,
                q.ExpiryDate,
                q.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> CodeExistsAsync(
        string code,
        ulong? ignoreId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Laravel's unique rule ignores soft-deleted rows only if the model
        // scopes them out, which it does not for a raw Rule::unique — so a
        // trashed product's code stays reserved. Matched here.
        return await db.Products
            .AsNoTracking()
            .AnyAsync(p => p.Code == code && (ignoreId == null || p.Id != ignoreId), cancellationToken);
    }

    public async Task<ulong> CreateAsync(
        ProductInput input,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        var product = new Product
        {
            Name = input.Name,
            Code = input.Code,
            Image = input.Image,
            FormulaId = input.FormulaId,
            CompanyId = input.CompanyId,
            LowStockThreshold = input.LowStockThreshold,
            AllowsLooseSale = input.AllowsLooseSale,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);

        return product.Id;
    }

    public Task CreateManyAsync(
        IReadOnlyList<NewProductInput> rows,
        string? idempotencyKey,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            (db, token) => CreateManyAsync(db, rows, idempotencyKey, token),
            cancellationToken);

    private static async Task CreateManyAsync(
        PharmacyDbContext db,
        IReadOnlyList<NewProductInput> rows,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        // A repeated submit (double-click, retry) carries the same token;
        // claiming it first — check, not insert-then-catch — rolls the whole
        // transaction back to a no-op if it is already spent.
        if (idempotencyKey is { Length: > 0 } key &&
            await db.IdempotencyKeys.AnyAsync(k => k.Key == key, cancellationToken))
        {
            return;
        }

        if (idempotencyKey is { Length: > 0 } claim)
        {
            db.IdempotencyKeys.Add(new IdempotencyKey
            {
                Key = claim,
                Scope = "products.store",
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now,
            });
        }

        var now = DateTime.Now;

        foreach (var row in rows)
        {
            var product = new Product
            {
                Name = row.Name,
                Code = row.Code,
                FormulaId = row.FormulaId,
                CompanyId = row.CompanyId,
                LowStockThreshold = row.LowStockThreshold,
                AllowsLooseSale = row.AllowsLooseSale,
                CreatedAt = now,
                UpdatedAt = now,
            };

            db.Products.Add(product);
            await db.SaveChangesAsync(cancellationToken);

            // Name-only product: none of these were filled → no starting batch,
            // same as the web form (units_per_pack alone never signals intent —
            // the form defaults it to 1 on every row).
            var hasBatch = row.Quantity is not null || row.CostPrice is not null
                || row.RetailPrice is not null || row.ExpiryDate is not null;

            if (!hasBatch)
            {
                continue;
            }

            var quantity = row.Quantity ?? 0;
            var costPrice = row.CostPrice ?? 0m;
            var retailPrice = row.RetailPrice ?? 0m;
            var unitsPerPack = Math.Max(1, row.UnitsPerPack ?? 1);

            db.Quantities.Add(new Quantity
            {
                ProductId = product.Id,
                Quantity1 = quantity,
                Remaining = quantity,
                UnitsPerPack = unitsPerPack,
                LooseRemaining = 0,
                CostPrice = costPrice,
                RetailPrice = retailPrice,
                // Unit price is derived from the pack price ÷ units per pack.
                UnitSellingPrice = Money.Round(retailPrice / unitsPerPack),
                Amount = Money.Round(retailPrice * quantity),
                CostAmount = Money.Round(costPrice * quantity),
                ExpiryDate = row.ExpiryDate,
                Tax = 0,
                Discount = 0,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        ulong id,
        ProductInput input,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // ExecuteUpdate writes only these columns, so category_id — which this
        // client does not edit — survives untouched.
        await db.Products
            .Where(p => p.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(p => p.Name, input.Name)
                    .SetProperty(p => p.Code, input.Code)
                    .SetProperty(p => p.Image, input.Image)
                    .SetProperty(p => p.FormulaId, input.FormulaId)
                    .SetProperty(p => p.CompanyId, input.CompanyId)
                    .SetProperty(p => p.LowStockThreshold, input.LowStockThreshold)
                    .SetProperty(p => p.AllowsLooseSale, input.AllowsLooseSale)
                    .SetProperty(p => p.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public Task SaveBatchesAsync(
        ulong productId,
        IReadOnlyList<BatchWrite> batches,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            (db, token) => SaveBatchesAsync(db, productId, batches, token),
            cancellationToken);

    private static async Task SaveBatchesAsync(
        PharmacyDbContext db,
        ulong productId,
        IReadOnlyList<BatchWrite> batches,
        CancellationToken cancellationToken)
    {
        // Read inside the transaction: `remaining` is derived from how much has
        // already been sold, and a sale landing between this read and the write
        // below would otherwise be undone.
        var stored = await db.Quantities
            .Where(q => q.ProductId == productId)
            .ToDictionaryAsync(q => q.Id, cancellationToken);

        var now = DateTime.Now;
        var kept = new List<ulong>(batches.Count);

        foreach (var write in batches)
        {
            var existing = write.Id is { } id && stored.TryGetValue(id, out var found) ? found : null;

            // Preserve sold stock: remaining follows the new pack quantity minus
            // however many packs were already sold from this batch. Not floored
            // at zero — an oversold "debt" batch keeps its negative remaining,
            // and adding quantity here is what fills it.
            var sold = existing is null ? 0 : Math.Max(0, existing.Quantity1 - existing.Remaining);
            var remaining = write.Quantity - sold;

            if (existing is null)
            {
                var inserted = new Quantity
                {
                    ProductId = productId,
                    Quantity1 = write.Quantity,
                    Remaining = remaining,
                    UnitsPerPack = write.UnitsPerPack,
                    LooseRemaining = write.LooseRemaining ?? 0,
                    CostPrice = write.CostPrice,
                    RetailPrice = write.RetailPrice,
                    UnitSellingPrice = write.UnitSellingPrice,
                    Amount = write.Amount,
                    CostAmount = write.CostAmount,
                    ExpiryDate = write.ExpiryDate,
                    Tax = 0,
                    Discount = 0,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                db.Quantities.Add(inserted);
                await db.SaveChangesAsync(cancellationToken);

                kept.Add(inserted.Id);
                continue;
            }

            existing.Quantity1 = write.Quantity;
            existing.Remaining = remaining;
            existing.UnitsPerPack = write.UnitsPerPack;
            // Null leaves the stored pool alone, so a debt batch keeps its
            // negative value rather than being reset to zero.
            existing.LooseRemaining = write.LooseRemaining ?? existing.LooseRemaining;
            existing.CostPrice = write.CostPrice;
            existing.RetailPrice = write.RetailPrice;
            existing.UnitSellingPrice = write.UnitSellingPrice;
            existing.Amount = write.Amount;
            existing.CostAmount = write.CostAmount;
            existing.ExpiryDate = write.ExpiryDate;
            existing.UpdatedAt = now;

            if (write.ClearTaxDiscount)
            {
                existing.Tax = 0;
                existing.Discount = 0;
            }

            kept.Add(existing.Id);
        }

        await db.SaveChangesAsync(cancellationToken);

        // Drop batches the user removed from the form.
        var dropped = stored.Keys.Where(id => !kept.Contains(id)).ToList();

        if (dropped.Count > 0)
        {
            await db.Quantities
                .Where(q => q.ProductId == productId && dropped.Contains(q.Id))
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    public async Task DeleteAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Soft delete: stamp deleted_at, exactly as Eloquent's SoftDeletes does,
        // so the product's batches and sale history stay intact.
        await db.Products
            .Where(p => p.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(p => p.DeletedAt, DateTime.Now)
                    .SetProperty(p => p.UpdatedAt, DateTime.Now),
                cancellationToken);
    }
}
