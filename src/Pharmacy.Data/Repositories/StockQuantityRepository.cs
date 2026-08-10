using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Stock;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for the Add-quantities builder. Port of
/// <c>App\Repositories\ProductRepository::searchForPurchase/addStock</c> as
/// <c>StockQuantityService</c> calls them — kept here rather than split
/// across a product repository so the whole write stays in one transaction,
/// same reasoning as <c>PurchaseRepository.SaveToStockAsync</c>.
/// </summary>
public sealed class StockQuantityRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IStockQuantityRepository
{
    public async Task<IReadOnlyList<StockQuantityProductOption>> SearchAsync(
        string? term, ulong? companyId, CancellationToken cancellationToken = default)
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

        if (!string.IsNullOrWhiteSpace(term))
        {
            var like = $"%{term}%";
            query = query.Where(p => EF.Functions.Like(p.Name, like) || (p.Code != null && EF.Functions.Like(p.Code, like)));
        }

        var hasFilter = !string.IsNullOrWhiteSpace(term) || companyId is not null;
        var limit = hasFilter ? 100000 : 50;

        var products = await query.OrderBy(p => p.Name).Take(limit).ToListAsync(cancellationToken);

        return products.Select(p =>
        {
            var (cost, sell) = DisplayPrices(p.Quantities);
            var upp = p.Quantities.Count == 0 ? (int?)null : DisplayPackSize(p.Quantities);

            return new StockQuantityProductOption(
                p.Id,
                p.Code,
                p.Name,
                p.Formula?.Name,
                p.Company?.Name,
                p.Quantities.Sum(q => q.Remaining),
                cost,
                sell,
                upp,
                p.AllowsLooseSale);
        }).ToList();
    }

    public Task<StockQuantityResult> StoreAsync(
        IReadOnlyList<StockQuantityLineInput> items,
        string invoiceName,
        string? idempotencyKey,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                // A repeated save (double-click, retry) carries the same token.
                // Claiming it up front — check, not insert-then-catch — is the
                // simpler shape in EF and good enough: a true race needs two
                // processes minting the same random token at once.
                if (idempotencyKey is { Length: > 0 } key &&
                    await db.IdempotencyKeys.AnyAsync(k => k.Key == key, token))
                {
                    return new StockQuantityResult(0, [], [], Duplicate: true);
                }

                if (idempotencyKey is { Length: > 0 } claim)
                {
                    db.IdempotencyKeys.Add(new IdempotencyKey
                    {
                        Key = claim,
                        Scope = "products.quantities",
                        CreatedAt = DateTime.Now,
                        UpdatedAt = DateTime.Now,
                    });
                }

                var invoice = new StockInvoice
                {
                    Name = invoiceName,
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now,
                };
                db.StockInvoices.Add(invoice);
                await db.SaveChangesAsync(token);

                var batches = 0;
                var looseEnabled = new List<string>();
                var uppWarnings = new List<string>();

                foreach (var item in items)
                {
                    var product = await db.Products
                        .Include(p => p.Quantities)
                        .FirstOrDefaultAsync(p => p.Id == item.ProductId, token);

                    if (product is null)
                    {
                        continue;
                    }

                    var qty = item.Quantity;
                    var cost = Money.Round(item.CostPrice);
                    var sell = Money.Round(item.SellingPrice);
                    var tax = Money.Round(item.Tax);
                    var discount = Money.Round(item.Discount);

                    // Read fresh from the stored batches, not whatever the grid
                    // showed when the product was picked — another till could
                    // have added stock since.
                    var established = product.Quantities.Count == 0 ? 1 : DisplayPackSize(product.Quantities);
                    var typed = item.UnitsPerPack;
                    var unitsPerPack = Math.Max(1, typed ?? established);

                    // Not blocking — a genuine repack can legitimately have a
                    // very different pack size — just flagged in case of a typo.
                    if (typed is { } t && established > 1 && (t > established * 3 || t * 3 < established))
                    {
                        uppWarnings.Add(product.Name);
                    }

                    var amount = Money.Round(sell * qty);
                    var costAmount = Money.Round(cost * qty);
                    var unitSellingPrice = Money.Round(sell / unitsPerPack);

                    // An oversell "debt" batch (negative remaining from a sale
                    // rung before this stock was keyed in) is filled by the
                    // incoming lot instead of getting a new batch alongside it.
                    var debt = product.Quantities
                        .Where(q => q.Remaining < 0 || q.LooseRemaining < 0)
                        .OrderBy(q => q.Id)
                        .FirstOrDefault();

                    if (debt is null)
                    {
                        db.Quantities.Add(new Quantity
                        {
                            ProductId = product.Id,
                            StockInvoiceId = invoice.Id,
                            Quantity1 = qty,
                            Remaining = qty,
                            UnitsPerPack = unitsPerPack,
                            LooseRemaining = 0,
                            CostPrice = cost,
                            Tax = tax,
                            Discount = discount,
                            RetailPrice = sell,
                            UnitSellingPrice = unitSellingPrice,
                            Amount = amount,
                            CostAmount = costAmount,
                            CreatedAt = DateTime.Now,
                            UpdatedAt = DateTime.Now,
                        });
                    }
                    else
                    {
                        debt.Quantity1 += qty;
                        debt.Remaining += qty;
                        debt.StockInvoiceId = invoice.Id;
                        debt.UnitsPerPack = unitsPerPack;
                        debt.CostPrice = cost;
                        debt.Tax = tax;
                        debt.Discount = discount;
                        debt.RetailPrice = sell;
                        debt.UnitSellingPrice = unitSellingPrice;
                        debt.Amount = Money.Round(debt.Amount + amount);
                        debt.CostAmount = Money.Round(debt.CostAmount + costAmount);
                        debt.UpdatedAt = DateTime.Now;
                    }

                    batches++;

                    // First pack size this product has ever had → it can now be
                    // sold loose, so turn the flag on for the till.
                    if (typed is > 1 && established <= 1 && !product.AllowsLooseSale)
                    {
                        product.AllowsLooseSale = true;
                        looseEnabled.Add(product.Name);
                    }
                }

                await db.SaveChangesAsync(token);

                return new StockQuantityResult(batches, looseEnabled, uppWarnings, Duplicate: false);
            },
            cancellationToken);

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
