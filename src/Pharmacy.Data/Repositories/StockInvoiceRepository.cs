using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Stock;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for stock invoices — the two reads behind
/// <c>StockInvoiceController</c>.
/// </summary>
public sealed class StockInvoiceRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IStockInvoiceRepository
{
    public async Task<IReadOnlyList<StockInvoiceRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.StockInvoices
            .AsNoTracking()
            // The web table opens on created_at descending; ordering here means
            // the first page is right even before the user touches a header.
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new StockInvoiceRow(i.Id, i.Name, i.Quantities.Count, i.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<StockInvoiceDetail?> DetailAsync(
        ulong invoiceId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var invoice = await db.StockInvoices
            .AsNoTracking()
            .Where(i => i.Id == invoiceId)
            .Select(i => new StockInvoiceRow(i.Id, i.Name, i.Quantities.Count, i.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        var lines = await db.Quantities
            .AsNoTracking()
            .Where(q => q.StockInvoiceId == invoiceId)
            .OrderBy(q => q.Id)
            .Select(q => new StockInvoiceLine(
                // The web view falls back to an em dash when the product is
                // gone; a soft-deleted product still resolves through the FK,
                // so this only fires on a genuinely missing row.
                q.Product.Name ?? "—",
                q.Quantity1,
                q.CostPrice,
                q.Tax,
                q.Discount,
                q.RetailPrice))
            .ToListAsync(cancellationToken);

        return new StockInvoiceDetail(invoice, lines);
    }
}
