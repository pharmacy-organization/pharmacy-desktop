using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Pharmacy.Core;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Sales;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for orders and their returns — port of
/// <c>SaleRepository::ordersQuery()</c> / <c>findWithItems()</c> and of the
/// reads and writes <c>SaleReturnService::processReturn()</c> performs — plus
/// the till itself: live search, held sales, and checkout (port of
/// <c>PosService</c> + the FIFO/pricing half of the web
/// <c>SaleRepository</c>).
/// </summary>
public sealed class SaleRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : ISaleRepository
{
    public async Task<IReadOnlyList<OrderRow>> ListAsync(
        OrderFilter filter,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Sales
            .AsNoTracking()
            .Where(s => s.Status != SaleStatuses.Held);

        if (filter.Period is { } period)
        {
            // A preset anchors on the picked date, or on today when none is
            // picked — same as the web query's `$date ?? Carbon::now()`.
            var (from, to) = period.Window(filter.Date ?? DateOnly.FromDateTime(DateTime.Now));

            query = query.Where(s => s.CreatedAt >= from && s.CreatedAt < to);
        }
        else if (filter.Date is { } date)
        {
            var from = date.ToDateTime(TimeOnly.MinValue);
            var to = from.AddDays(1);

            query = query.Where(s => s.CreatedAt >= from && s.CreatedAt < to);
        }

        // Projected flat and deduped below rather than with a Distinct() inside
        // the projection, which the provider would have to turn into a
        // correlated DISTINCT sub-select.
        var rows = await query
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new
            {
                s.Id,
                s.Reference,
                s.CustomerName,
                Cashier = (string?)s.User.Name,
                s.Total,
                ItemCount = s.SaleItems.Count,
                ReturnCount = s.SaleReturns.Count,
                s.Status,
                s.IsOnlinePayment,
                s.OnlineAmount,
                s.CreatedAt,
                ProductNames = s.SaleItems.Select(i => i.ProductName).ToList(),
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new OrderRow(
                r.Id,
                r.Reference,
                r.CustomerName,
                r.Cashier,
                r.Total,
                r.ItemCount,
                r.ReturnCount,
                r.Status,
                r.IsOnlinePayment,
                r.OnlineAmount,
                r.CreatedAt,
                r.ProductNames
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.Ordinal)
                    .ToList()))
            .ToList();
    }

    public async Task<OrderDetail?> DetailAsync(
        ulong saleId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .AsNoTracking()
            .Where(s => s.Id == saleId)
            .Select(s => new
            {
                s.Id,
                s.Reference,
                s.CustomerName,
                Cashier = (string?)s.User.Name,
                s.Subtotal,
                s.DiscountType,
                s.DiscountValue,
                s.DiscountAmount,
                s.TaxRate,
                s.TaxAmount,
                s.Total,
                ItemCount = s.SaleItems.Count,
                ReturnCount = s.SaleReturns.Count,
                s.Status,
                s.IsOnlinePayment,
                s.OnlineAmount,
                s.CreatedAt,
                s.IsCredit,
                s.AmountPaid,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (sale is null)
        {
            return null;
        }

        var items = await db.SaleItems
            .AsNoTracking()
            .Where(i => i.SaleId == saleId)
            .OrderBy(i => i.Id)
            .Select(i => new OrderItemRow(
                i.Id,
                i.ProductName,
                i.SaleMode,
                i.UnitPrice,
                (int)i.Quantity,
                (int)i.ReturnedQuantity,
                i.LineTotal,
                i.BasePrice))
            .ToListAsync(cancellationToken);

        var returns = await db.SaleReturns
            .AsNoTracking()
            .Where(r => r.SaleId == saleId)
            .OrderBy(r => r.Id)
            .Select(r => new
            {
                r.Reference,
                UserName = r.User != null ? r.User.Name : null,
                r.CreatedAt,
                r.Reason,
                r.TotalAmount,
                Lines = r.SaleReturnItems
                    .OrderBy(ri => ri.Id)
                    .Select(ri => new OrderReturnLine((int)ri.Quantity, ri.ProductName, ri.SaleMode))
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var header = new OrderRow(
            sale.Id,
            sale.Reference,
            sale.CustomerName,
            sale.Cashier,
            sale.Total,
            sale.ItemCount,
            sale.ReturnCount,
            sale.Status,
            sale.IsOnlinePayment,
            sale.OnlineAmount,
            sale.CreatedAt,
            items.Select(i => i.ProductName).Distinct(StringComparer.Ordinal).ToList());

        return new OrderDetail(
            header,
            sale.Subtotal,
            sale.DiscountType,
            sale.DiscountValue,
            sale.DiscountAmount,
            sale.TaxRate,
            sale.TaxAmount,
            items,
            returns
                .Select(r => new OrderReturnRow(
                    r.Reference,
                    r.UserName,
                    r.CreatedAt,
                    r.Reason,
                    r.TotalAmount,
                    r.Lines))
                .ToList(),
            sale.IsCredit,
            sale.AmountPaid,
            sale.OnlineAmount);
    }

    /// <summary>The most recently completed sale, for the till's "Return last sale" shortcut. Port of <c>SaleRepository::latestCompletedSale()</c>.</summary>
    public async Task<LastSaleResult> LatestCompletedSaleAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatuses.Completed)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new { s.Id, s.Reference })
            .FirstOrDefaultAsync(cancellationToken);

        return sale is null ? LastSaleResult.NotFound() : new LastSaleResult(true, sale.Id, sale.Reference);
    }

    /// <summary>
    /// Corrects a completed, non-credit sale's cash/online split. Caps the
    /// online portion at what was actually paid, exactly as
    /// <c>PosService::updatePaymentMethod()</c> does. Port of
    /// <c>SaleRepository::updatePayment()</c>.
    /// </summary>
    public async Task<OrderDetail?> UpdatePaymentMethodAsync(
        ulong saleId,
        bool isOnline,
        decimal onlineAmount,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .FirstOrDefaultAsync(
                s => s.Id == saleId && s.Status == SaleStatuses.Completed && !s.IsCredit,
                cancellationToken);

        if (sale is null)
        {
            return null;
        }

        var clamped = isOnline ? Math.Clamp(Money.Round(onlineAmount), 0m, sale.AmountPaid) : 0m;

        sale.IsOnlinePayment = isOnline && clamped > 0;
        sale.OnlineAmount = clamped;
        sale.UpdatedAt = DateTime.Now;

        await db.SaveChangesAsync(cancellationToken);

        return await DetailAsync(saleId, cancellationToken);
    }

    public Task<ReturnOutcome> ProcessReturnAsync(
        ulong saleId,
        IReadOnlyList<ReturnLineInput> lines,
        ulong userId,
        string? reason,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            (db, token) => ProcessReturnAsync(db, saleId, lines, userId, reason, token),
            cancellationToken);

    private static async Task<ReturnOutcome> ProcessReturnAsync(
        PharmacyDbContext db,
        ulong saleId,
        IReadOnlyList<ReturnLineInput> lines,
        ulong userId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var sale = await db.Sales
            .Include(s => s.SaleItems)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        // Both halves of the web app's isRefundable() check, and both give the
        // same message it does.
        if (sale is null
            || sale.Status != SaleStatuses.Completed
            || !sale.SaleItems.Any(i => Returnable(i) > 0))
        {
            return ReturnOutcome.Failed("sale", "This order cannot be returned.");
        }

        var factor = sale.Subtotal > 0 ? sale.Total / sale.Subtotal : 1m;
        var byId = sale.SaleItems.ToDictionary(i => i.Id);
        var now = DateTime.Now;

        var returnItems = new List<SaleReturnItem>(lines.Count);
        var gross = 0m;

        foreach (var line in lines)
        {
            if (line.Quantity <= 0)
            {
                continue;
            }

            if (!byId.TryGetValue(line.SaleItemId, out var item))
            {
                return ReturnOutcome.Failed("items", "A selected line is not part of this order.");
            }

            if (line.Quantity > Returnable(item))
            {
                return ReturnOutcome.Failed(
                    "items",
                    $"Cannot return more than was sold for {item.ProductName}.");
            }

            var lineTotal = Money.Round(item.UnitPrice * line.Quantity);
            gross += lineTotal;

            await RestockAsync(
                db,
                item.ProductId,
                item.BatchId,
                SaleUnits.IsLoose(item.SaleMode),
                line.Quantity,
                now,
                cancellationToken);

            item.ReturnedQuantity += (uint)line.Quantity;
            item.UpdatedAt = now;

            returnItems.Add(new SaleReturnItem
            {
                SaleItemId = item.Id,
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                SaleMode = item.SaleMode,
                UnitPrice = item.UnitPrice,
                Quantity = (uint)line.Quantity,
                LineTotal = lineTotal,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        if (returnItems.Count == 0)
        {
            return ReturnOutcome.Failed("items", "Select at least one item to return.");
        }

        gross = Money.Round(gross);
        var refund = Money.Round(gross * factor);

        var saleReturn = new SaleReturn
        {
            Reference = await NextReferenceAsync(db, cancellationToken),
            SaleId = sale.Id,
            UserId = userId,
            Subtotal = gross,
            TotalAmount = refund,
            Reason = reason,
            CreatedAt = now,
            UpdatedAt = now,
            SaleReturnItems = returnItems,
        };

        db.SaleReturns.Add(saleReturn);

        // Every line has now come back, so the order itself is returned. The
        // returned quantities above are still only in memory, which is what
        // the web app's `$sale->fresh('items')` re-reads for.
        if (sale.SaleItems.Count > 0 && sale.SaleItems.All(i => Returnable(i) <= 0))
        {
            sale.Status = SaleStatuses.Returned;
            sale.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);

        return ReturnOutcome.Ok(saleReturn.Reference, refund);
    }

    private static int Returnable(SaleItem item) =>
        Math.Max(0, (int)item.Quantity - (int)item.ReturnedQuantity);

    /// <summary>
    /// Next return reference, e.g. <c>RET-000042</c>. Derived from
    /// <c>max(id)</c> exactly as the web app does — inside the transaction, so
    /// two tills processing returns at once cannot mint the same number.
    /// </summary>
    private static async Task<string> NextReferenceAsync(
        PharmacyDbContext db,
        CancellationToken cancellationToken)
    {
        var last = await db.SaleReturns.MaxAsync(r => (ulong?)r.Id, cancellationToken) ?? 0;

        return "RET-" + (last + 1).ToString().PadLeft(6, '0');
    }

    /// <summary>
    /// Puts returned stock back on the batch it was sold from, so FIFO order
    /// and per-batch stock stay right. Lines with no recorded batch — legacy
    /// rows written before <c>batch_id</c> existed — fall back to the newest
    /// batch. Packs restock <c>remaining</c>, loose units
    /// <c>loose_remaining</c>. A product or batch that has since been deleted
    /// is a no-op, matching the web repository.
    /// </summary>
    private static async Task RestockAsync(
        PharmacyDbContext db,
        ulong? productId,
        ulong? batchId,
        bool loose,
        int quantity,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (productId is not { } product || quantity <= 0)
        {
            return;
        }

        var batch = batchId is { } id
            ? await db.Quantities.FirstOrDefaultAsync(
                q => q.Id == id && q.ProductId == product,
                cancellationToken)
            : null;

        batch ??= await db.Quantities
            .Where(q => q.ProductId == product)
            .OrderByDescending(q => q.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (batch is null)
        {
            return;
        }

        if (loose)
        {
            batch.LooseRemaining += quantity;
        }
        else
        {
            batch.Remaining += quantity;
        }

        batch.UpdatedAt = now;
    }

    // ── till: search + held sales ─────────────────────────────

    public async Task<IReadOnlyList<PosProductOption>> SearchProductsAsync(
        string? term,
        ulong? companyId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Products
            .AsNoTracking()
            .Where(p => p.DeletedAt == null)
            .Include(p => p.Category)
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

        // An untyped, unfiltered grid is the till's initial catalogue — capped
        // small; any filter (a term or a company) asks for the whole match.
        var limit = string.IsNullOrWhiteSpace(term) && companyId is null ? 50 : 100000;

        var products = await query.OrderBy(p => p.Name).Take(limit).ToListAsync(cancellationToken);

        return products.Select(ToProductOption).ToList();
    }

    private static PosProductOption ToProductOption(Product p)
    {
        var batch = DisplayBatch(p.Quantities);
        var remaining = p.Quantities.Sum(q => q.Remaining);

        decimal? unitPrice = null;
        int? unitsPerPack = null;
        int? unitStock = null;

        // The till only advertises a loose (per-unit) price/stock for products
        // that are allowed to sell that way — a pack-only product has no
        // per-unit price worth showing even if a batch technically carries one.
        if (p.AllowsLooseSale)
        {
            unitPrice = batch?.UnitSellingPrice ?? 0m;
            unitsPerPack = Math.Max(1, batch?.UnitsPerPack ?? 1);
            unitStock = p.Quantities.Sum(UnitsRemaining);
        }

        return new PosProductOption(
            p.Id,
            p.Code,
            p.Name,
            p.Formula?.Name,
            p.Company?.Name,
            p.Category?.Name,
            remaining,
            batch?.RetailPrice ?? 0m,
            batch?.CostPrice ?? 0m,
            p.AllowsLooseSale,
            unitPrice,
            unitsPerPack,
            unitStock);
    }

    public async Task<IReadOnlyList<HeldSaleSummary>> HeldSalesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Sales
            .AsNoTracking()
            .Where(s => s.Status == SaleStatuses.Held)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new HeldSaleSummary(s.Id, s.Reference, s.CustomerName, s.Total, s.SaleItems.Count, s.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> DiscardHeldAsync(ulong saleId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .Include(s => s.SaleItems)
            .FirstOrDefaultAsync(s => s.Id == saleId && s.Status == SaleStatuses.Held, cancellationToken);

        if (sale is null)
        {
            return false;
        }

        db.SaleItems.RemoveRange(sale.SaleItems);
        db.Sales.Remove(sale);
        await db.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<ResumeResult> ResumeHeldAsync(ulong saleId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .AsNoTracking()
            .Include(s => s.SaleItems)
            .FirstOrDefaultAsync(s => s.Id == saleId && s.Status == SaleStatuses.Held, cancellationToken);

        if (sale is null)
        {
            return ResumeResult.NotFound();
        }

        var items = new List<ResumeCartLine>();
        var dropped = new List<string>();

        foreach (var line in sale.SaleItems)
        {
            if (line.ProductId is not { } productId)
            {
                continue;
            }

            var product = await db.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Quantities)
                .FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);

            if (product is null)
            {
                dropped.Add($"{line.ProductName} (no longer available)");

                continue;
            }

            var mode = line.SaleMode;
            var loose = SaleUnits.IsLoose(mode);

            // A loose line can only resume if the product still sells loose.
            if (loose && !product.AllowsLooseSale)
            {
                dropped.Add($"{product.Name} (no longer sold loose)");

                continue;
            }

            var stock = loose ? product.Quantities.Sum(UnitsRemaining) : product.Quantities.Sum(q => q.Remaining);

            if (stock <= 0)
            {
                dropped.Add($"{product.Name} (out of stock)");

                continue;
            }

            var price = loose ? UnitPriceFromBatches(product.Quantities) : PriceFromBatches(product.Quantities);
            var cost = loose ? UnitCostPriceFromBatches(product.Quantities) : CostPriceFromBatches(product.Quantities);

            // A line held at a one-off price (under or over catalogue) keeps it on recall.
            var held = line.UnitPrice;
            var overridePrice = held > 0 && Math.Abs(held - price) >= 0.01m ? (decimal?)held : null;

            items.Add(new ResumeCartLine(
                product.Id,
                product.Name,
                product.Category?.Name,
                mode,
                price,
                cost,
                overridePrice,
                stock,
                Math.Min((int)line.Quantity, stock)));
        }

        return new ResumeResult(true, sale.CustomerName, sale.DiscountType, sale.DiscountValue, items, dropped);
    }

    /// <summary>
    /// A regular customer's most recent completed order, re-priced from
    /// today's catalogue for the repeat-order picker. Unlike
    /// <see cref="ResumeHeldAsync"/> this never caps quantity to current
    /// stock and never drops an out-of-stock line — an oversell is a valid
    /// sale here just as it is at checkout. Port of
    /// <c>PosService::repeatOrder()</c> / <c>repriceOrderItems()</c>.
    /// </summary>
    public async Task<RepeatOrderResult> RepeatOrderAsync(ulong customerId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var customer = await db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId && c.DeletedAt == null, cancellationToken);

        if (customer is null)
        {
            return RepeatOrderResult.NotFound();
        }

        var sale = await db.Sales
            .AsNoTracking()
            .Where(s => s.CustomerId == customerId && s.Status == SaleStatuses.Completed)
            .Include(s => s.SaleItems)
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (sale is null)
        {
            return new RepeatOrderResult(true, customer.Id, customer.Name, customer.Phone, 0, [], []);
        }

        // A line split across batches sums back into one cart row.
        var groups = sale.SaleItems
            .Where(i => i.ProductId is not null)
            .GroupBy(i => (ProductId: i.ProductId!.Value, i.SaleMode))
            .Select(g => new { g.Key.ProductId, g.Key.SaleMode, Name = g.First().ProductName, Qty = g.Sum(i => (int)i.Quantity) })
            .ToList();

        var items = new List<ResumeCartLine>();
        var dropped = new List<string>();

        foreach (var g in groups)
        {
            var product = await db.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Quantities)
                .FirstOrDefaultAsync(p => p.Id == g.ProductId, cancellationToken);

            if (product is null)
            {
                dropped.Add($"{g.Name} (no longer available)");

                continue;
            }

            var loose = SaleUnits.IsLoose(g.SaleMode);

            if (loose && !product.AllowsLooseSale)
            {
                dropped.Add($"{product.Name} (no longer sold loose)");

                continue;
            }

            var price = loose ? UnitPriceFromBatches(product.Quantities) : PriceFromBatches(product.Quantities);

            if (price <= 0)
            {
                dropped.Add($"{product.Name} (no price set)");

                continue;
            }

            var cost = loose ? UnitCostPriceFromBatches(product.Quantities) : CostPriceFromBatches(product.Quantities);
            var stock = loose ? product.Quantities.Sum(UnitsRemaining) : product.Quantities.Sum(q => q.Remaining);

            items.Add(new ResumeCartLine(
                product.Id,
                product.Name,
                product.Category?.Name,
                g.SaleMode,
                price,
                cost,
                null,
                stock,
                Math.Max(1, g.Qty)));
        }

        return new RepeatOrderResult(true, customer.Id, customer.Name, customer.Phone, 1, items, dropped);
    }

    // ── till: in-place order edit ────────────────────────────────

    public async Task<IReadOnlyList<EditableOrderSummary>> EditableOrdersAsync(
        DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var query = EditableQuery(db);

        if (date is { } d)
        {
            var from = d.ToDateTime(TimeOnly.MinValue);
            var to = from.AddDays(1);

            query = query.Where(s => s.CreatedAt >= from && s.CreatedAt < to);
        }

        return await query
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new EditableOrderSummary(
                s.Id,
                s.Reference,
                s.CustomerName,
                s.User.Name,
                s.SaleItems.Count,
                s.Total,
                s.IsOnlinePayment,
                s.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<OrderEditResult> OrderForEditAsync(ulong saleId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await EditableQuery(db)
            .Include(s => s.SaleItems)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return OrderEditResult.NotFound();
        }

        // Collapse per-batch segments back to one line per product+mode: sum
        // the sold quantity and remember the lowest sold unit price to detect
        // a one-off discount that was keyed on the original sale.
        var groups = sale.SaleItems
            .Where(i => i.ProductId is not null)
            .GroupBy(i => (ProductId: i.ProductId!.Value, i.SaleMode))
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.SaleMode,
                Name = g.First().ProductName,
                Qty = g.Sum(i => (int)i.Quantity),
                Sold = g.Min(i => i.UnitPrice),
            })
            .ToList();

        var items = new List<ResumeCartLine>();
        var dropped = new List<string>();

        foreach (var g in groups)
        {
            var product = await db.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Quantities)
                .FirstOrDefaultAsync(p => p.Id == g.ProductId, cancellationToken);

            if (product is null)
            {
                dropped.Add($"{g.Name} (no longer available)");

                continue;
            }

            var loose = SaleUnits.IsLoose(g.SaleMode);

            if (loose && !product.AllowsLooseSale)
            {
                dropped.Add($"{product.Name} (no longer sold loose)");

                continue;
            }

            var price = loose ? UnitPriceFromBatches(product.Quantities) : PriceFromBatches(product.Quantities);

            // A one-off till price (under or over the current catalogue price) is kept on edit.
            var overridePrice = g.Sold > 0 && Math.Abs(g.Sold - price) >= 0.01m ? (decimal?)g.Sold : null;

            var cost = loose ? UnitCostPriceFromBatches(product.Quantities) : CostPriceFromBatches(product.Quantities);

            // Editing restocks this order's own lines before re-selling the
            // cart, so the live on-hand count already excludes what this line
            // sold. Add it back — otherwise the cart's stock display
            // double-subtracts it.
            var stock = (loose ? product.Quantities.Sum(UnitsRemaining) : product.Quantities.Sum(q => q.Remaining)) + g.Qty;

            items.Add(new ResumeCartLine(
                product.Id,
                product.Name,
                product.Category?.Name,
                g.SaleMode,
                price,
                cost,
                overridePrice,
                stock,
                g.Qty));
        }

        return new OrderEditResult(true, sale.Id, sale.Reference, sale.CustomerName, sale.DiscountType, sale.DiscountValue, items, dropped);
    }

    public async Task<CheckoutOutcome> UpdateSaleAsync(
        ulong saleId,
        SaleEditInput input,
        ulong cashierId,
        CancellationToken cancellationToken = default)
    {
        ulong updatedId;

        try
        {
            updatedId = await Transactional.RunAsync(
                contextFactory,
                (db, token) => UpdateSaleAsync(db, saleId, input, cashierId, token),
                cancellationToken);
        }
        catch (PosValidationException ex)
        {
            return CheckoutOutcome.Failed(ex.Field, ex.Message);
        }

        return CheckoutOutcome.Ok((await DetailAsync(updatedId, cancellationToken))!);
    }

    private static async Task<ulong> UpdateSaleAsync(
        PharmacyDbContext db,
        ulong saleId,
        SaleEditInput input,
        ulong cashierId,
        CancellationToken cancellationToken)
    {
        var sale = await EditableQuery(db)
            .Include(s => s.SaleItems)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            throw new PosValidationException("sale", "This order can no longer be edited.");
        }

        var now = DateTime.Now;

        // Hand the originally-sold stock back before re-selling the edited
        // cart, so the net stock change is just the delta.
        foreach (var item in sale.SaleItems)
        {
            var qty = (int)item.Quantity - (int)item.ReturnedQuantity;

            await RestockAsync(db, item.ProductId, item.BatchId, SaleUnits.IsLoose(item.SaleMode), qty, now, cancellationToken);
        }

        db.SaleItems.RemoveRange(sale.SaleItems);
        await db.SaveChangesAsync(cancellationToken);

        var (lines, subtotal) = await BuildLinesAsync(db, input.Items, true, now, cancellationToken);

        var discountType = input.DiscountType;
        var discountAmount = DiscountTypes.Parse(discountType).AmountOf(subtotal, input.DiscountValue);
        var taxable = Money.Round(subtotal - discountAmount);
        var taxAmount = Money.Round(taxable * (input.TaxRate / 100m));
        var total = Money.Round(taxable + taxAmount);

        // The buyer may have been named (or renamed) during the edit — keep
        // the customer link and the ledger pointing at the right person.
        var customerName = (input.CustomerName ?? sale.CustomerName ?? string.Empty).Trim();
        Customer? customer = customerName.Length > 0
            ? await ResolveCustomerAsync(db, customerName, null, now, cancellationToken)
            : null;

        // A plain sale stays fully paid. A credit sale keeps whatever cash was
        // actually handed over — editing the cart must not silently mark the
        // rest of the balance as paid — just clamped so it never exceeds the
        // (possibly lower) new total.
        var amountPaid = sale.IsCredit ? Math.Min(sale.AmountPaid, total) : total;

        sale.CustomerId = customer?.Id;
        sale.CustomerName = customer?.Name ?? (customerName.Length > 0 ? customerName : null);
        sale.Subtotal = subtotal;
        sale.DiscountType = discountType;
        sale.DiscountValue = input.DiscountValue;
        sale.DiscountAmount = discountAmount;
        sale.TaxRate = input.TaxRate;
        sale.TaxAmount = taxAmount;
        sale.Total = total;
        sale.AmountPaid = amountPaid;
        sale.UpdatedAt = now;

        foreach (var line in lines)
        {
            line.SaleId = sale.Id;
            db.SaleItems.Add(line);
        }

        await db.SaveChangesAsync(cancellationToken);

        // Re-log the checkout payment at the new total — delete-then-recreate
        // mirrors the web app's syncCheckoutPayment().
        var oldPayments = await db.CustomerPayments.Where(p => p.SaleId == sale.Id).ToListAsync(cancellationToken);
        db.CustomerPayments.RemoveRange(oldPayments);

        if (customer is not null && amountPaid > 0)
        {
            db.CustomerPayments.Add(new CustomerPayment
            {
                CustomerId = customer.Id,
                SaleId = sale.Id,
                UserId = cashierId,
                Amount = amountPaid,
                Note = "Paid at checkout",
                PaidAt = now,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        return sale.Id;
    }

    /// <summary>A completed sale with nothing returned — the only kind either edit query may touch. Credit sales are included; their amount_paid is clamped, never marked fully paid, on save.</summary>
    private static IQueryable<Sale> EditableQuery(PharmacyDbContext db) =>
        db.Sales
            .Where(s => s.Status == SaleStatuses.Completed)
            .Where(s => !s.SaleReturns.Any());

    // ── till: checkout ─────────────────────────────────────────

    public async Task<OrderDetail?> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var id = await db.Sales
            .AsNoTracking()
            .Where(s => s.IdempotencyKey == key)
            .Select(s => (ulong?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return id is { } found ? await DetailAsync(found, cancellationToken) : null;
    }

    public async Task<CheckoutOutcome> RecordSaleAsync(
        CheckoutInput input,
        ulong cashierId,
        CancellationToken cancellationToken = default)
    {
        // Fast path: a resubmit of the same checkout (double-click, reload, two
        // tabs) returns the sale already recorded for this token instead of
        // creating a duplicate.
        if (input.IdempotencyKey is { Length: > 0 } key)
        {
            var existing = await FindByIdempotencyKeyAsync(key, cancellationToken);

            if (existing is not null)
            {
                return CheckoutOutcome.Ok(existing);
            }
        }

        ulong newSaleId;

        try
        {
            newSaleId = await Transactional.RunAsync(
                contextFactory,
                (db, token) => PersistSaleAsync(db, input, cashierId, token),
                cancellationToken);
        }
        catch (PosValidationException ex)
        {
            return CheckoutOutcome.Failed(ex.Field, ex.Message);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex) && input.IdempotencyKey is { Length: > 0 } raced)
        {
            // Two identical submits raced past the fast-path check: the second
            // insert trips the unique index. Return the winner's sale.
            var existing = await FindByIdempotencyKeyAsync(raced, cancellationToken);

            if (existing is not null)
            {
                return CheckoutOutcome.Ok(existing);
            }

            throw;
        }

        return CheckoutOutcome.Ok((await DetailAsync(newSaleId, cancellationToken))!);
    }

    private static bool IsDuplicateKey(DbUpdateException ex) =>
        ex.InnerException is MySqlException { Number: 1062 };

    private static async Task<ulong> PersistSaleAsync(
        PharmacyDbContext db,
        CheckoutInput input,
        ulong cashierId,
        CancellationToken cancellationToken)
    {
        // Recording a sale that was recalled from the hold bar consumes the
        // original held record (whether paid out or re-held as a new order).
        if (input.ResumeId is { } resumeId)
        {
            var held = await db.Sales
                .Include(s => s.SaleItems)
                .FirstOrDefaultAsync(s => s.Id == resumeId && s.Status == SaleStatuses.Held, cancellationToken);

            if (held is not null)
            {
                db.SaleItems.RemoveRange(held.SaleItems);
                db.Sales.Remove(held);
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        var status = input.Status;
        var affectsStock = status == SaleStatuses.Completed;
        var now = DateTime.Now;

        var (lines, subtotal) = await BuildLinesAsync(db, input.Items, affectsStock, now, cancellationToken);

        var discountType = input.DiscountType;
        var discountAmount = DiscountTypes.Parse(discountType).AmountOf(subtotal, input.DiscountValue);
        var taxable = Money.Round(subtotal - discountAmount);
        var taxAmount = Money.Round(taxable * (input.TaxRate / 100m));
        var total = Money.Round(taxable + taxAmount);

        // Any named sale is tied to a Customer record — that is what makes the
        // buyer a "regular" the repeat-order picker can find. Only a credit
        // (pay-later) sale captures a part payment; everything else is treated
        // as fully paid at checkout. A held sale is only a parked cart — it
        // never earns the buyer a customer record.
        Customer? customer = null;
        var amountPaid = total;
        var isCredit = input.IsCredit;
        var isOnline = input.IsOnlinePayment && !isCredit;
        var onlineAmount = 0m;
        var customerName = (input.CustomerName ?? string.Empty).Trim();

        if (customerName.Length > 0 && status == SaleStatuses.Completed)
        {
            customer = await ResolveCustomerAsync(db, customerName, input.CustomerPhone?.Trim(), now, cancellationToken);
        }

        if (isCredit)
        {
            amountPaid = Math.Min(Money.Round(input.AmountPaid ?? 0m), total);
        }

        // No online_amount sent (older client) defaults to "paid in full online".
        if (isOnline)
        {
            var requested = input.OnlineAmount ?? total;
            onlineAmount = Math.Clamp(Money.Round(requested), 0m, total);
            isOnline = onlineAmount > 0;
        }

        var sale = new Sale
        {
            // A throwaway unique placeholder satisfies the NOT NULL/unique
            // reference column for the initial insert; replaced below once the
            // row's own auto-increment id is known — never derived from
            // max(id), so two concurrent checkouts can't mint the same INV
            // number.
            Reference = "PENDING-" + Guid.NewGuid(),
            IdempotencyKey = input.IdempotencyKey,
            UserId = cashierId,
            CustomerId = customer?.Id,
            CustomerName = customer?.Name ?? (input.CustomerName is { Length: > 0 } n ? n : null),
            Subtotal = subtotal,
            DiscountType = discountType,
            DiscountValue = input.DiscountValue,
            DiscountAmount = discountAmount,
            TaxRate = input.TaxRate,
            TaxAmount = taxAmount,
            Total = total,
            AmountPaid = amountPaid,
            IsOnlinePayment = isOnline,
            OnlineAmount = onlineAmount,
            IsCredit = isCredit,
            Status = status,
            CreatedAt = now,
            UpdatedAt = now,
            SaleItems = lines,
        };

        db.Sales.Add(sale);
        await db.SaveChangesAsync(cancellationToken);

        sale.Reference = "INV-" + sale.Id.ToString().PadLeft(6, '0');
        await db.SaveChangesAsync(cancellationToken);

        // Log the checkout payment to the customer ledger so dues + monthly
        // totals stay consistent with later payments. A held sale is not a
        // sale yet, so it stays out of the ledger.
        if (customer is not null && amountPaid > 0 && status == SaleStatuses.Completed)
        {
            db.CustomerPayments.Add(new CustomerPayment
            {
                CustomerId = customer.Id,
                SaleId = sale.Id,
                UserId = cashierId,
                Amount = amountPaid,
                Note = "Paid at checkout",
                PaidAt = now,
                CreatedAt = now,
                UpdatedAt = now,
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return sale.Id;
    }

    /// <summary>
    /// The customer behind a named sale: the row matching name+phone exactly,
    /// or a new one. Runs inside the sale's own transaction (not
    /// <c>CustomerRepository</c>, which owns its own <c>DbContext</c>) so a
    /// customer created for a cart that then fails validation rolls back with
    /// it — port of <c>CustomerRepository::firstOrCreate()</c>.
    /// </summary>
    private static async Task<Customer> ResolveCustomerAsync(
        PharmacyDbContext db,
        string name,
        string? phone,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var existing = await db.Customers
            .FirstOrDefaultAsync(c => c.Name == name && c.Phone == phone, cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var customer = new Customer
        {
            Name = name,
            Phone = phone,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);

        return customer;
    }

    /// <summary>
    /// Build the priced line rows (+ running subtotal) for a checkout.
    /// Completed/affecting-stock sales deduct stock (FIFO, may split into
    /// per-batch segments, row-locked for the transaction); a held sale just
    /// quotes the current price. Port of <c>PosService::buildLines()</c>.
    /// </summary>
    private static async Task<(List<SaleItem> Lines, decimal Subtotal)> BuildLinesAsync(
        PharmacyDbContext db,
        IReadOnlyList<CartLineInput> items,
        bool affectsStock,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var lines = new List<SaleItem>();
        var subtotal = 0m;

        // Load each product (+ its batches) once so pack + loose lines of the
        // same product share one lock and their stock deductions accumulate.
        var loadedProducts = new Dictionary<ulong, Product>();
        var loadedBatches = new Dictionary<ulong, List<Quantity>>();

        foreach (var row in items)
        {
            if (!loadedProducts.TryGetValue(row.ProductId, out var product))
            {
                var loaded = affectsStock
                    ? await LoadForUpdateAsync(db, row.ProductId, cancellationToken)
                    : await LoadPlainAsync(db, row.ProductId, cancellationToken);

                if (loaded is null)
                {
                    throw new PosValidationException("items", "A selected product no longer exists.");
                }

                (product, var batches) = loaded.Value;
                loadedProducts[row.ProductId] = product;
                loadedBatches[row.ProductId] = batches;
            }

            var productBatches = loadedBatches[row.ProductId];
            var loose = SaleUnits.IsLoose(row.SaleMode);

            if (loose && !product.AllowsLooseSale)
            {
                throw new PosValidationException("items", $"{product.Name} cannot be sold loose.");
            }

            var overridePrice = row.UnitPrice is { } up ? Money.Round(up) : (decimal?)null;

            // Selling below what the stock cost would book a loss — refuse it
            // here too, not only in the till UI.
            if (overridePrice is { } ov)
            {
                var cost = loose ? UnitCostPriceFromBatches(productBatches) : CostPriceFromBatches(productBatches);

                if (cost > 0 && ov < cost)
                {
                    throw new PosValidationException(
                        "items",
                        $"{product.Name} cannot be sold below its cost price ({cost:0.00}).");
                }
            }

            var segments = await ResolveSegmentsAsync(
                db, product, productBatches, row.Quantity, row.SaleMode, affectsStock, overridePrice, now, cancellationToken);

            foreach (var seg in segments)
            {
                subtotal += seg.LineTotal;

                // unit_cost/units_per_pack_at_sale are frozen at the moment of
                // sale, so a later edit to the batch's pack size or cost never
                // re-values this sale in the COGS/profit reports.
                lines.Add(new SaleItem
                {
                    ProductId = product.Id,
                    BatchId = seg.BatchId,
                    ProductName = product.Name,
                    SaleMode = row.SaleMode,
                    UnitPrice = seg.UnitPrice,
                    BasePrice = seg.BasePrice,
                    UnitCost = seg.UnitCost,
                    UnitsPerPackAtSale = seg.UnitsPerPackAtSale,
                    Quantity = (uint)seg.Quantity,
                    LineTotal = seg.LineTotal,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }
        }

        return (lines, Money.Round(subtotal));
    }

    /// <summary>
    /// Resolve the priced segments for one cart line. Completed sales deduct
    /// stock (FIFO, per-batch pricing, may split into tiers); held sales just
    /// quote the current price without touching stock. Port of
    /// <c>PosService::resolveSegments()</c>.
    /// </summary>
    private static async Task<List<SoldSegment>> ResolveSegmentsAsync(
        PharmacyDbContext db,
        Product product,
        List<Quantity> batches,
        int qty,
        string mode,
        bool affectsStock,
        decimal? overridePrice,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var loose = SaleUnits.IsLoose(mode);

        if (affectsStock)
        {
            // Overselling (qty 0) is allowed: on-hand stock can lag behind
            // reality when a purchase invoice hasn't been keyed in yet. The
            // FIFO helpers draw real stock first, then drive the newest batch
            // negative for the shortfall. But a product with no price set has
            // nothing to charge — block it.
            var price = loose ? UnitPriceFromBatches(batches) : PriceFromBatches(batches);

            if (price <= 0)
            {
                throw new PosValidationException(
                    "items",
                    $"{product.Name} has no price set — add a price before selling it.");
            }

            var segments = loose
                ? await SellUnitsFromBatchesAsync(db, product, batches, qty, now, cancellationToken)
                : await SellFromBatchesAsync(db, product, batches, qty, now, cancellationToken);

            return ApplyOverride(segments, overridePrice);
        }

        // Held sale: don't touch stock; quote the current price.
        var quotePrice = loose ? UnitPriceFromBatches(batches) : PriceFromBatches(batches);

        var quoted = new List<SoldSegment>
        {
            new(null, quotePrice, null, null, null, qty, Money.Round(quotePrice * qty)),
        };

        return ApplyOverride(quoted, overridePrice);
    }

    /// <summary>
    /// Re-price segments at the cashier's one-off line price. Replaces the
    /// per-segment price outright — under the catalogue price (a discount) or
    /// over it (a markup) — floored at 0. The catalogue price of each segment
    /// is kept in <c>BasePrice</c> so the receipt can still show the list price
    /// it was sold against.
    /// </summary>
    private static List<SoldSegment> ApplyOverride(List<SoldSegment> segments, decimal? overridePrice)
    {
        if (overridePrice is not { } value)
        {
            return segments;
        }

        var clamped = Math.Max(0m, value);

        return segments
            .Select(s => s with
            {
                BasePrice = s.BasePrice ?? s.UnitPrice,
                UnitPrice = clamped,
                LineTotal = Money.Round(clamped * s.Quantity),
            })
            .ToList();
    }

    /// <summary>
    /// Sell <paramref name="quantity"/> of a product, consuming batches
    /// oldest-first (FIFO) and decrementing their remaining stock. Each unit is
    /// charged the higher of the latest in-stock price and the price of the
    /// batch it came from, so the customer is never charged below the current
    /// price and a dearer old batch keeps its higher price. One segment per
    /// batch drawn from. Port of <c>SaleRepository::sellFromBatches()</c>.
    /// </summary>
    private static async Task<List<SoldSegment>> SellFromBatchesAsync(
        PharmacyDbContext db,
        Product product,
        List<Quantity> batches,
        int quantity,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var sorted = batches.OrderBy(b => b.Id).ToList();
        var latest = sorted.Where(b => b.Remaining > 0).OrderByDescending(b => b.Id).FirstOrDefault()
            ?? sorted.OrderByDescending(b => b.Id).FirstOrDefault();
        var latestPrice = latest?.RetailPrice ?? 0m;

        var need = quantity;
        var segments = new List<SoldSegment>();

        foreach (var batch in sorted)
        {
            if (need <= 0)
            {
                break;
            }

            var take = Math.Min(batch.Remaining, need);

            if (take <= 0)
            {
                continue;
            }

            var basePrice = batch.RetailPrice;
            var unit = Math.Max(latestPrice, basePrice);

            segments.Add(new SoldSegment(
                batch.Id, unit, basePrice, UnitCost(batch, false), Math.Max(1, batch.UnitsPerPack), take, Money.Round(unit * take)));

            batch.Remaining -= take;
            batch.UpdatedAt = now;
            need -= take;
        }

        // Oversell: stock ran out but the sale proceeds anyway (a purchase
        // invoice sold on paper, not yet keyed in). Charge the current price
        // and park the shortfall on the product's debt batch (negative
        // remaining) so total stock shows the debt until the missing invoice
        // is added.
        if (need > 0)
        {
            var debt = await DebtBatchAsync(db, product, batches, now, cancellationToken);
            var basePrice = debt.RetailPrice;
            var unit = Math.Max(latestPrice, basePrice);

            segments.Add(new SoldSegment(
                debt.Id, unit, basePrice, UnitCost(debt, false), Math.Max(1, debt.UnitsPerPack), need, Money.Round(unit * need)));

            debt.Remaining -= need;
            debt.UpdatedAt = now;
        }

        // Highest price tier first for a stable, readable order.
        return segments.OrderByDescending(s => s.UnitPrice).ToList();
    }

    /// <summary>
    /// Sell <paramref name="units"/> loose units (tablets) of a product,
    /// consuming batches oldest-first (FIFO). Within a batch the loose pool is
    /// drained first; when it runs dry, whole packs are opened. Per-unit
    /// pricing mirrors <see cref="SellFromBatchesAsync"/>. Port of
    /// <c>SaleRepository::sellUnitsFromBatches()</c>.
    /// </summary>
    private static async Task<List<SoldSegment>> SellUnitsFromBatchesAsync(
        PharmacyDbContext db,
        Product product,
        List<Quantity> batches,
        int units,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var sorted = batches.OrderBy(b => b.Id).ToList();
        var latest = sorted.Where(b => UnitsRemaining(b) > 0).OrderByDescending(b => b.Id).FirstOrDefault()
            ?? sorted.OrderByDescending(b => b.Id).FirstOrDefault();
        var latestPrice = latest?.UnitSellingPrice ?? 0m;

        var need = units;
        var segments = new List<SoldSegment>();

        foreach (var batch in sorted)
        {
            if (need <= 0)
            {
                break;
            }

            var take = Math.Min(UnitsRemaining(batch), need);

            if (take <= 0)
            {
                continue;
            }

            // Open as many whole packs as needed to cover the shortfall in the
            // loose pool, then draw the whole take from loose stock. Uses this
            // batch's units_per_pack as it stands right now.
            var unitsPerPack = Math.Max(1, batch.UnitsPerPack);
            var shortfall = take - batch.LooseRemaining;

            if (shortfall > 0)
            {
                var packsToOpen = (int)Math.Ceiling(shortfall / (double)unitsPerPack);
                batch.Remaining -= packsToOpen;
                batch.LooseRemaining += packsToOpen * unitsPerPack;
            }

            batch.LooseRemaining -= take;
            batch.UpdatedAt = now;

            var basePrice = batch.UnitSellingPrice;
            var unit = Math.Max(latestPrice, basePrice);

            segments.Add(new SoldSegment(
                batch.Id, unit, basePrice, UnitCost(batch, true), unitsPerPack, take, Money.Round(unit * take)));

            need -= take;
        }

        // Oversell (loose): same as packs — charge the current unit price and
        // park the shortfall on the debt batch's loose pool (negative
        // loose_remaining) so unit stock shows the debt until stock is added.
        if (need > 0)
        {
            var debt = await DebtBatchAsync(db, product, batches, now, cancellationToken);
            var unitsPerPack = Math.Max(1, debt.UnitsPerPack);
            var basePrice = debt.UnitSellingPrice;
            var unit = Math.Max(latestPrice, basePrice);

            segments.Add(new SoldSegment(
                debt.Id, unit, basePrice, UnitCost(debt, true), unitsPerPack, need, Money.Round(unit * need)));

            debt.LooseRemaining -= need;
            debt.UpdatedAt = now;
        }

        return segments.OrderByDescending(s => s.UnitPrice).ToList();
    }

    /// <summary>
    /// The product's oversell "debt" batch: a placeholder holding negative
    /// stock for sales made before the matching purchase invoice is keyed in.
    /// Reused while a debt is outstanding (at most one per product) and
    /// cleared when stock is added back. Created copying prices from the
    /// newest real batch so the oversold units are charged — and later
    /// reconciled — at a sensible price. Inserted immediately (not just
    /// added to the change tracker) so its id is available to the segment
    /// being built, and pushed into <paramref name="batches"/> so a second
    /// line of the same sale (a pack line and a loose line of one product)
    /// reuses it instead of creating another.
    /// </summary>
    private static async Task<Quantity> DebtBatchAsync(
        PharmacyDbContext db,
        Product product,
        List<Quantity> batches,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var existing = batches.FirstOrDefault(q => q.Remaining < 0 || q.LooseRemaining < 0);

        if (existing is not null)
        {
            return existing;
        }

        var src = batches.OrderByDescending(b => b.Id).FirstOrDefault();

        var batch = new Quantity
        {
            ProductId = product.Id,
            UnitsPerPack = src?.UnitsPerPack ?? 1,
            CostPrice = src?.CostPrice ?? 0m,
            RetailPrice = src?.RetailPrice ?? 0m,
            UnitSellingPrice = src?.UnitSellingPrice ?? 0m,
            Quantity1 = 0,
            Remaining = 0,
            LooseRemaining = 0,
            Tax = 0,
            Discount = 0,
            Amount = 0,
            CostAmount = 0,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Quantities.Add(batch);
        await db.SaveChangesAsync(cancellationToken);

        batches.Add(batch);

        return batch;
    }

    /// <summary>
    /// Loads a product with its batches, row-locking the batches
    /// (<c>SELECT … FOR UPDATE</c>) for the life of the caller's transaction so
    /// two concurrent checkouts of the same product can't both read the same
    /// <c>remaining</c> and oversell. Must be called inside a transaction
    /// (<see cref="Transactional"/>). Port of
    /// <c>ProductRepository::withBatchesForUpdate()</c>.
    /// </summary>
    private static async Task<(Product Product, List<Quantity> Batches)?> LoadForUpdateAsync(
        PharmacyDbContext db,
        ulong productId,
        CancellationToken cancellationToken)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);

        if (product is null)
        {
            return null;
        }

        var batches = await db.Quantities
            .FromSqlInterpolated($"SELECT * FROM quantities WHERE product_id = {productId} ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);

        return (product, batches);
    }

    /// <summary>Same as <see cref="LoadForUpdateAsync"/> but unlocked — for a held sale's price-only quote.</summary>
    private static async Task<(Product Product, List<Quantity> Batches)?> LoadPlainAsync(
        PharmacyDbContext db,
        ulong productId,
        CancellationToken cancellationToken)
    {
        var product = await db.Products
            .Include(p => p.Quantities)
            .FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);

        return product is null ? null : (product, product.Quantities.OrderBy(q => q.Id).ToList());
    }

    /// <summary>Total loose units available in a batch (loose pool + unopened packs).</summary>
    private static int UnitsRemaining(Quantity batch) =>
        batch.LooseRemaining + (batch.Remaining * Math.Max(1, batch.UnitsPerPack));

    /// <summary>
    /// Cost of one whole pack: the recorded batch cost (<c>cost_amount ÷
    /// quantity</c>) falling back to the flat <c>cost_price</c> when the batch
    /// has no amount/qty — then, for a loose unit, split across the pack size.
    /// Port of <c>Quantity::packCost()</c>/<c>unitCost()</c>.
    /// </summary>
    private static decimal UnitCost(Quantity batch, bool loose)
    {
        var packCost = batch.CostAmount > 0 && batch.Quantity1 > 0
            ? batch.CostAmount / batch.Quantity1
            : batch.CostPrice;

        return Money.Round(loose ? packCost / Math.Max(1, batch.UnitsPerPack) : packCost, 6);
    }

    /// <summary>
    /// The batch the till would quote from: newest with stock, else newest
    /// overall. Twin of the web repository's private <c>displayBatch()</c>.
    /// </summary>
    private static Quantity? DisplayBatch(IEnumerable<Quantity> batches) =>
        batches.Where(q => q.Remaining > 0).OrderByDescending(q => q.Id).FirstOrDefault()
        ?? batches.Where(q => q.LooseRemaining > 0).OrderByDescending(q => q.Id).FirstOrDefault()
        ?? batches.OrderByDescending(q => q.Id).FirstOrDefault();

    private static decimal PriceFromBatches(IEnumerable<Quantity> batches) => DisplayBatch(batches)?.RetailPrice ?? 0m;

    private static decimal CostPriceFromBatches(IEnumerable<Quantity> batches) => DisplayBatch(batches)?.CostPrice ?? 0m;

    private static decimal UnitPriceFromBatches(IEnumerable<Quantity> batches) => DisplayBatch(batches)?.UnitSellingPrice ?? 0m;

    private static decimal UnitCostPriceFromBatches(IEnumerable<Quantity> batches)
    {
        var batch = DisplayBatch(batches);

        return batch is null ? 0m : Money.Round(batch.CostPrice / Math.Max(1, batch.UnitsPerPack));
    }

    /// <summary>One priced, batch-sourced slice of a cart line — the unit shared by every FIFO sell path.</summary>
    private sealed record SoldSegment(
        ulong? BatchId,
        decimal UnitPrice,
        decimal? BasePrice,
        decimal? UnitCost,
        int? UnitsPerPackAtSale,
        int Quantity,
        decimal LineTotal);
}
