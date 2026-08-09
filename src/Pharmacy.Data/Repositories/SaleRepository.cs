using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Sales;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for orders and their returns — port of
/// <c>SaleRepository::ordersQuery()</c> / <c>findWithItems()</c> and of the
/// reads and writes <c>SaleReturnService::processReturn()</c> performs.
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
                s.CreatedAt,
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
                i.LineTotal))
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
                .ToList());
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
}
