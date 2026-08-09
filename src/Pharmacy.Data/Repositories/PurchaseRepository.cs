using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Purchases;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for purchase invoices. Port of <c>App\Repositories\PurchaseRepository</c>
/// plus the batch-writing half of <c>PurchaseService::saveToStock()</c> and the
/// debt-offsetting <c>ProductRepository::addStock()</c> it calls on the web
/// side — kept here rather than split across a product repository so the whole
/// write stays in one transaction.
/// </summary>
public sealed class PurchaseRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IPurchaseRepository
{
    public async Task<IReadOnlyList<PurchaseInvoiceRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.PurchaseInvoices
            .AsNoTracking()
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new PurchaseInvoiceRow(
                i.Id,
                i.Reference,
                i.Supplier != null ? i.Supplier.Name : null,
                i.PurchaseInvoiceItems.Count,
                i.Total,
                i.StockSavedAt,
                i.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<PurchaseInvoiceDetail?> DetailAsync(
        ulong id,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await LoadDetailAsync(db, id, cancellationToken);
    }

    public async Task<PurchaseInvoiceDetail?> FindByIdempotencyKeyAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var id = await db.PurchaseInvoices
            .AsNoTracking()
            .Where(i => i.IdempotencyKey == key)
            .Select(i => (ulong?)i.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return id is { } found ? await LoadDetailAsync(db, found, cancellationToken) : null;
    }

    public Task<PurchaseInvoiceDetail> CreateAsync(
        PurchaseInvoiceInput input,
        ulong userId,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var seq = (await db.PurchaseInvoices.MaxAsync(i => (ulong?)i.Id, token) ?? 0) + 1;
                var reference = "PI-" + seq.ToString().PadLeft(6, '0');

                // Snapshot names from the catalogue, not the caller.
                var productIds = input.Items.Select(i => i.ProductId).ToList();
                var names = await db.Products
                    .Where(p => productIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.Name })
                    .ToDictionaryAsync(p => p.Id, p => p.Name, token);

                var now = DateTime.Now;
                var lines = input.Items.Select(line =>
                {
                    var cost = Money.Round(line.CostPrice);
                    var lineTotal = Money.Round(cost * line.Quantity);

                    return new PurchaseInvoiceItem
                    {
                        ProductId = line.ProductId,
                        ProductName = names.GetValueOrDefault(line.ProductId, "Unknown product"),
                        Quantity = line.Quantity,
                        CostPrice = cost,
                        SellingPrice = Money.Round(line.SellingPrice),
                        UnitsPerPack = null,
                        LineTotal = lineTotal,
                        CreatedAt = now,
                        UpdatedAt = now,
                    };
                }).ToList();

                var subtotal = Money.Round(lines.Sum(l => l.LineTotal));

                var invoice = new PurchaseInvoice
                {
                    Reference = reference,
                    IdempotencyKey = input.IdempotencyKey,
                    UserId = userId,
                    SupplierId = input.SupplierId,
                    CompanyId = input.CompanyId,
                    Subtotal = subtotal,
                    Total = subtotal,
                    CreatedAt = now,
                    UpdatedAt = now,
                    PurchaseInvoiceItems = lines,
                };

                db.PurchaseInvoices.Add(invoice);
                await db.SaveChangesAsync(token);

                return (await LoadDetailAsync(db, invoice.Id, token))!;
            },
            cancellationToken);

    public Task<PurchaseInvoiceDetail?> UpdateItemAsync(
        ulong itemId,
        PurchaseItemUpdateInput input,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var item = await db.PurchaseInvoiceItems.FirstOrDefaultAsync(i => i.Id == itemId, token);

                if (item is null)
                {
                    return null;
                }

                var cost = Money.Round(input.CostPrice);

                item.Quantity = input.Quantity;
                item.CostPrice = cost;
                item.SellingPrice = Money.Round(input.SellingPrice);
                item.UnitsPerPack = input.UnitsPerPack is { } upp ? Math.Max(1, upp) : null;
                item.LineTotal = Money.Round(cost * input.Quantity);
                item.UpdatedAt = DateTime.Now;

                await RecomputeTotalsAsync(db, item.PurchaseInvoiceId, token);
                await db.SaveChangesAsync(token);

                return await LoadDetailAsync(db, item.PurchaseInvoiceId, token);
            },
            cancellationToken);

    public Task<PurchaseInvoiceDetail?> DeleteItemAsync(
        ulong itemId,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var item = await db.PurchaseInvoiceItems.FirstOrDefaultAsync(i => i.Id == itemId, token);

                if (item is null)
                {
                    return null;
                }

                var invoiceId = item.PurchaseInvoiceId;
                db.PurchaseInvoiceItems.Remove(item);
                await db.SaveChangesAsync(token);

                var remaining = await db.PurchaseInvoiceItems.CountAsync(i => i.PurchaseInvoiceId == invoiceId, token);

                if (remaining == 0)
                {
                    await db.PurchaseInvoices.Where(i => i.Id == invoiceId).ExecuteDeleteAsync(token);

                    return null;
                }

                await RecomputeTotalsAsync(db, invoiceId, token);
                await db.SaveChangesAsync(token);

                return await LoadDetailAsync(db, invoiceId, token);
            },
            cancellationToken);

    public Task<PurchaseInvoiceDetail> SaveToStockAsync(
        ulong id,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var invoice = await db.PurchaseInvoices
                    .Include(i => i.PurchaseInvoiceItems)
                    .FirstAsync(i => i.Id == id, token);

                // Groups these batches under a stock invoice too, so purchase-sourced
                // stock shares the same trail as an "Add quantities" save. Named
                // after the purchase reference (e.g. PI-000042).
                var stockInvoice = new StockInvoice
                {
                    Name = invoice.Reference,
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now,
                };
                db.StockInvoices.Add(stockInvoice);
                await db.SaveChangesAsync(token);

                foreach (var item in invoice.PurchaseInvoiceItems)
                {
                    if (item.ProductId is not { } productId)
                    {
                        continue;
                    }

                    var product = await db.Products
                        .Include(p => p.Quantities)
                        .FirstOrDefaultAsync(p => p.Id == productId, token);

                    if (product is null)
                    {
                        continue;
                    }

                    var qty = item.Quantity;
                    var cost = item.CostPrice;
                    var sell = item.SellingPrice;
                    var amount = Money.Round(sell * qty);
                    var costAmount = Money.Round(cost * qty);

                    int? unitsPerPack = null;
                    decimal? unitSellingPrice = null;

                    // Loose-sale products carry a per-unit price: pack selling ÷
                    // the pack size. A staff-typed override on the invoice line
                    // wins; otherwise fall back to the product's established
                    // pack size (the newest batch that still has stock).
                    if (product.AllowsLooseSale)
                    {
                        var established = item.UnitsPerPack ?? DisplayPackSize(product.Quantities);
                        unitsPerPack = Math.Max(1, established);
                        unitSellingPrice = Money.Round(sell / unitsPerPack.Value);
                    }

                    // An oversell "debt" batch (negative remaining from a sale
                    // rung before this stock was keyed in) is filled by the
                    // incoming lot instead of getting a new batch alongside it.
                    var debt = product.Quantities
                        .Where(q => q.Remaining < 0 || q.LooseRemaining < 0)
                        .OrderBy(q => q.Id)
                        .FirstOrDefault();

                    if (debt is null)
                    {
                        var batch = new Quantity
                        {
                            ProductId = product.Id,
                            StockInvoiceId = stockInvoice.Id,
                            Quantity1 = qty,
                            Remaining = qty,
                            UnitsPerPack = unitsPerPack ?? 1,
                            LooseRemaining = 0,
                            CostPrice = cost,
                            Tax = 0,
                            Discount = 0,
                            RetailPrice = sell,
                            UnitSellingPrice = unitSellingPrice ?? 0,
                            Amount = amount,
                            CostAmount = costAmount,
                            CreatedAt = DateTime.Now,
                            UpdatedAt = DateTime.Now,
                        };
                        db.Quantities.Add(batch);
                    }
                    else
                    {
                        debt.Quantity1 += qty;
                        debt.Remaining += qty;
                        debt.StockInvoiceId = stockInvoice.Id;
                        debt.CostPrice = cost;
                        debt.RetailPrice = sell;

                        if (unitsPerPack is { } upp)
                        {
                            debt.UnitsPerPack = upp;
                        }

                        if (unitSellingPrice is { } usp)
                        {
                            debt.UnitSellingPrice = usp;
                        }

                        debt.Amount = Money.Round(debt.Amount + amount);
                        debt.CostAmount = Money.Round(debt.CostAmount + costAmount);
                        debt.UpdatedAt = DateTime.Now;
                    }
                }

                invoice.StockSavedAt = DateTime.Now;
                invoice.UpdatedAt = DateTime.Now;

                await db.SaveChangesAsync(token);

                return (await LoadDetailAsync(db, id, token))!;
            },
            cancellationToken);

    public async Task<IReadOnlyList<PurchaseProductOption>> SearchProductsAsync(
        string? term,
        ulong? companyId,
        ulong? supplierId,
        bool zeroStock,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Products
            .AsNoTracking()
            .Where(p => p.DeletedAt == null)
            .Include(p => p.Company)
            .Include(p => p.Formula)
            .Include(p => p.Quantities)
            .AsQueryable();

        if (companyId is { } cid)
        {
            query = query.Where(p => p.CompanyId == cid);
        }

        // Out-of-stock only: no batch has any remaining (also matches products
        // that have never had a batch).
        if (zeroStock)
        {
            query = query.Where(p => !p.Quantities.Any(q => q.Remaining > 0));
        }

        // A supplier with no linked companies supplies nothing → empty grid.
        if (supplierId is { } sid)
        {
            var supplierCompanyIds = await db.CompanySuppliers
                .Where(cs => cs.SupplierId == sid)
                .Select(cs => cs.CompanyId)
                .ToListAsync(cancellationToken);

            query = supplierCompanyIds.Count > 0
                ? query.Where(p => p.CompanyId != null && supplierCompanyIds.Contains(p.CompanyId.Value))
                : query.Where(p => false);
        }

        if (!string.IsNullOrWhiteSpace(term))
        {
            var like = $"%{term}%";
            query = query.Where(p => EF.Functions.Like(p.Name, like) || (p.Code != null && EF.Functions.Like(p.Code, like)));
        }

        var hasFilter = !string.IsNullOrWhiteSpace(term) || companyId is not null || supplierId is not null || zeroStock;
        var limit = hasFilter ? 100000 : 50;

        var products = await query.OrderBy(p => p.Name).Take(limit).ToListAsync(cancellationToken);

        return products.Select(p =>
        {
            var (cost, sell) = DisplayPrices(p.Quantities);

            return new PurchaseProductOption(
                p.Id,
                p.Code,
                p.Name,
                p.Formula?.Name,
                p.Company?.Name,
                p.Quantities.Sum(q => q.Remaining),
                cost,
                sell);
        }).ToList();
    }

    public async Task<IReadOnlyList<SupplierOption>> SuppliersAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Suppliers
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new SupplierOption(s.Id, s.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CompanyOption>> CompaniesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Companies
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CompanyOption(c.Id, c.Name))
            .ToListAsync(cancellationToken);
    }

    // ── shared helpers ────────────────────────────────────────

    private static async Task<PurchaseInvoiceDetail?> LoadDetailAsync(
        PharmacyDbContext db,
        ulong id,
        CancellationToken cancellationToken)
    {
        var invoice = await db.PurchaseInvoices
            .AsNoTracking()
            .Include(i => i.Supplier)
            .Include(i => i.Company)
            .Include(i => i.PurchaseInvoiceItems)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        var items = invoice.PurchaseInvoiceItems
            .OrderBy(i => i.Id)
            .Select(i => new PurchaseInvoiceItemRow(
                i.Id,
                i.ProductId,
                i.ProductName,
                i.Quantity,
                i.CostPrice,
                i.SellingPrice,
                i.UnitsPerPack,
                i.LineTotal))
            .ToList();

        return new PurchaseInvoiceDetail(
            invoice.Id,
            invoice.Reference,
            invoice.SupplierId,
            invoice.Supplier?.Name,
            invoice.CompanyId,
            invoice.Company?.Name,
            invoice.Subtotal,
            invoice.Total,
            invoice.StockSavedAt,
            invoice.CreatedAt,
            items);
    }

    private static async Task RecomputeTotalsAsync(PharmacyDbContext db, ulong invoiceId, CancellationToken cancellationToken)
    {
        var subtotal = Money.Round(await db.PurchaseInvoiceItems
            .Where(i => i.PurchaseInvoiceId == invoiceId)
            .SumAsync(i => i.LineTotal, cancellationToken));

        var invoice = await db.PurchaseInvoices.FirstAsync(i => i.Id == invoiceId, cancellationToken);
        invoice.Subtotal = subtotal;
        invoice.Total = subtotal;
        invoice.UpdatedAt = DateTime.Now;
    }

    /// <summary>
    /// The batch the till would quote from: newest with stock, else newest
    /// overall. Twin of the web repository's private <c>displayBatch()</c>.
    /// </summary>
    private static Quantity? DisplayBatch(ICollection<Quantity> batches) =>
        batches.Where(q => q.Remaining > 0).OrderByDescending(q => q.Id).FirstOrDefault()
        ?? batches.Where(q => q.LooseRemaining > 0).OrderByDescending(q => q.Id).FirstOrDefault()
        ?? batches.OrderByDescending(q => q.Id).FirstOrDefault();

    private static (decimal Cost, decimal Sell) DisplayPrices(ICollection<Quantity> batches)
    {
        var batch = DisplayBatch(batches);

        return (batch?.CostPrice ?? 0m, batch?.RetailPrice ?? 0m);
    }

    private static int DisplayPackSize(ICollection<Quantity> batches) =>
        Math.Max(1, DisplayBatch(batches)?.UnitsPerPack ?? 1);
}
