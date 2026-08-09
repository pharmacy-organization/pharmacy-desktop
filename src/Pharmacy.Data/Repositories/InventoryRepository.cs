using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Inventory;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Port of the web app's <c>InventoryRepository</c>.
///
/// The piece-counting queries are written as raw SQL rather than LINQ on
/// purpose, exactly as <see cref="DashboardRepository"/>'s COGS queries are:
/// they hinge on a per-product <c>MAX(units_per_pack)</c> sub-select and a
/// <c>sale_mode</c> CASE, and the two implementations have to stay comparable
/// by eye. A LINQ rewrite that produced different SQL would be a silent
/// divergence in the stock figures.
///
/// MariaDB returns SUM over integers as DECIMAL, so every piece count is read
/// as <c>decimal</c> and narrowed here.
/// </summary>
public sealed class InventoryRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IInventoryRepository
{
    /// <summary>Per-product representative units_per_pack, for pack→piece conversion.</summary>
    private const string UnitsPerPackSql = """
        SELECT product_id, MAX(units_per_pack) AS upp FROM quantities GROUP BY product_id
        """;

    public async Task<ReceivedTotals> ReceivedPiecesAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Straight LINQ: no sale_mode or pack-size lookup involved, so this one
        // reads the same either way.
        var rows = db.Quantities
            .AsNoTracking()
            .Where(q => q.Product.DeletedAt == null
                && q.CreatedAt >= from && q.CreatedAt <= to);

        var pieces = await rows.SumAsync(q => (decimal)q.Quantity1 * q.UnitsPerPack, cancellationToken);
        var value = await rows.SumAsync(q => q.Quantity1 * q.CostPrice, cancellationToken);

        return new ReceivedTotals((int)pieces, value);
    }

    public async Task<SoldTotals> SoldPiecesAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var pieces = await TransactedScalarAsync(db, $$"""
            SELECT {{PiecesExpr("sale_items")}} AS Value
            FROM sale_items
            JOIN sales ON sales.id = sale_items.sale_id
            LEFT JOIN ({{UnitsPerPackSql}}) u ON u.product_id = sale_items.product_id
            WHERE sales.created_at BETWEEN {0} AND {1}
            """, from, to, cancellationToken);

        var revenue = await TransactedScalarAsync(db, """
            SELECT COALESCE(SUM(sale_items.line_total), 0) AS Value
            FROM sale_items
            JOIN sales ON sales.id = sale_items.sale_id
            WHERE sales.created_at BETWEEN {0} AND {1}
            """, from, to, cancellationToken);

        return new SoldTotals((int)pieces, revenue);
    }

    public async Task<int> ReturnedPiecesAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Returns carry no status filter — a return is a return whatever the
        // sale it came from now reads as.
        //
        // Built into a local first: passing the interpolated literal inline
        // trips EF1002, and the analyser cannot see that every interpolated
        // piece here is a compile-time SQL fragment while the two dates travel
        // as bound parameters.
        var sql = $$"""
            SELECT {{PiecesExpr("sale_return_items")}} AS Value
            FROM sale_return_items
            JOIN sale_returns ON sale_returns.id = sale_return_items.sale_return_id
            LEFT JOIN ({{UnitsPerPackSql}}) u ON u.product_id = sale_return_items.product_id
            WHERE sale_returns.created_at BETWEEN {0} AND {1}
            """;

        var pieces = await db.Database
            .SqlQueryRaw<decimal>(sql, from, to)
            .SingleAsync(cancellationToken);

        return (int)pieces;
    }

    public async Task<int> CurrentPiecesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var pieces = await db.Quantities
            .AsNoTracking()
            .Where(q => q.Product.DeletedAt == null)
            .SumAsync(q => ((decimal)q.Remaining * q.UnitsPerPack) + q.LooseRemaining, cancellationToken);

        return (int)pieces;
    }

    public async Task<StockTotals> TotalsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = db.Quantities
            .AsNoTracking()
            .Where(q => q.Product.DeletedAt == null);

        return new StockTotals(
            (int)await rows.SumAsync(q => (decimal)q.Quantity1, cancellationToken),
            (int)await rows.SumAsync(q => (decimal)q.Remaining, cancellationToken),
            (int)await rows.SumAsync(q => (decimal)(q.Quantity1 - q.Remaining), cancellationToken),
            await rows.SumAsync(q => q.Remaining * q.CostPrice, cancellationToken),
            await rows.SumAsync(q => q.Remaining * q.RetailPrice, cancellationToken));
    }

    public async Task<int> ProductCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products.AsNoTracking().CountAsync(p => p.DeletedAt == null, cancellationToken);
    }

    public async Task<StockLevels> StockLevelsAsync(
        int lowThreshold,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Remaining packs per product, then counted by band. A product with no
        // batches at all sums to zero and counts as out of stock, matching the
        // web app's LEFT JOIN.
        var perProduct = await db.Products
            .AsNoTracking()
            .Where(p => p.DeletedAt == null)
            .Select(p => p.Quantities.Sum(q => (int?)q.Remaining) ?? 0)
            .ToListAsync(cancellationToken);

        return new StockLevels(
            perProduct.Count(r => r == 0),
            perProduct.Count(r => r > 0 && r <= lowThreshold));
    }

    public async Task<IReadOnlyList<InventoryRow>> RollupAsync(
        DateTime? from,
        DateTime? to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (from is null || to is null)
        {
            // All-time: packs straight off the batch table.
            return await db.Products
                .AsNoTracking()
                .Where(p => p.DeletedAt == null)
                .Select(p => new InventoryRow(
                    p.Id,
                    p.Name,
                    p.Category != null ? p.Category.Name : "—",
                    p.Quantities.Sum(q => q.Quantity1),
                    p.Quantities.Sum(q => q.Remaining),
                    p.Quantities.Sum(q => q.Quantity1 - q.Remaining),
                    p.Quantities.Sum(q => q.Remaining * q.CostPrice)))
                .ToListAsync(cancellationToken);
        }

        // Windowed: received and sold are pieces moved in the window, while
        // remaining and stock value stay live. Three per-product aggregates,
        // read separately and stitched in memory — the web app joins three
        // sub-selects for the same result, and this keeps the SQL legible.
        var received = await db.Quantities
            .AsNoTracking()
            .Where(q => q.CreatedAt >= from && q.CreatedAt <= to)
            .GroupBy(q => q.ProductId)
            .Select(g => new { ProductId = g.Key, Pieces = g.Sum(q => (decimal)q.Quantity1 * q.UnitsPerPack) })
            .ToDictionaryAsync(r => r.ProductId, r => (int)r.Pieces, cancellationToken);

        var live = await db.Quantities
            .AsNoTracking()
            .GroupBy(q => q.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Pieces = g.Sum(q => ((decimal)q.Remaining * q.UnitsPerPack) + q.LooseRemaining),
                Value = g.Sum(q => q.Remaining * q.CostPrice),
            })
            .ToDictionaryAsync(r => r.ProductId, r => ((int)r.Pieces, r.Value), cancellationToken);

        var sold = await SoldPiecesByProductAsync(db, from.Value, to.Value, cancellationToken);

        var products = await db.Products
            .AsNoTracking()
            .Where(p => p.DeletedAt == null)
            .Select(p => new { p.Id, p.Name, Category = p.Category != null ? p.Category.Name : "—" })
            .ToListAsync(cancellationToken);

        return products
            .Select(p => new InventoryRow(
                p.Id,
                p.Name,
                p.Category,
                received.GetValueOrDefault(p.Id),
                live.TryGetValue(p.Id, out var l) ? l.Item1 : 0,
                sold.GetValueOrDefault(p.Id),
                live.TryGetValue(p.Id, out var v) ? v.Value : 0m))
            .ToList();
    }

    /// <summary>
    /// Pieces sold per product in the window. Raw SQL for the same reason as
    /// <see cref="SoldPiecesAsync"/> — the pack-size lookup and sale_mode CASE.
    /// Read through a projection query rather than <c>SqlQuery</c>, which only
    /// returns scalars.
    /// </summary>
    private static async Task<Dictionary<ulong, int>> SoldPiecesByProductAsync(
        PharmacyDbContext db,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        var statuses = SaleStatuses.Transacted;

        // sale_mode = 'unit' lines are already pieces; pack lines multiply by
        // the product's representative pack size.
        var rows = await db.SaleItems
            .AsNoTracking()
            .Where(i => i.ProductId != null
                && statuses.Contains(i.Sale.Status)
                && i.Sale.CreatedAt >= from && i.Sale.CreatedAt <= to)
            .GroupBy(i => i.ProductId!.Value)
            .Select(g => new
            {
                ProductId = g.Key,
                Pieces = g.Sum(i => i.SaleMode == "unit"
                    ? (decimal)i.Quantity
                    : i.Quantity * (db.Quantities
                        .Where(q => q.ProductId == g.Key)
                        .Max(q => (int?)q.UnitsPerPack) ?? 1)),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ProductId, r => (int)r.Pieces);
    }

    /// <summary>SUM expression turning a sale/return line table into pieces.</summary>
    private static string PiecesExpr(string table) =>
        $"COALESCE(SUM(CASE WHEN {table}.sale_mode = 'unit' "
        + $"THEN {table}.quantity "
        + $"ELSE {table}.quantity * COALESCE(u.upp, 1) END), 0)";

    /// <summary>
    /// Runs a scalar query with the window bounds bound as <c>{0}</c>/<c>{1}</c>
    /// and the transacted statuses appended as further placeholders, so the
    /// status literals travel as parameters like every other value.
    /// </summary>
    private static async Task<decimal> TransactedScalarAsync(
        PharmacyDbContext db,
        string sql,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        var args = new List<object> { from, to };

        var placeholders = string.Join(
            ", ",
            SaleStatuses.Transacted.Select((_, i) => $"{{{args.Count + i}}}"));

        sql += $" AND sales.status IN ({placeholders})";
        args.AddRange(SaleStatuses.Transacted);

        return await db.Database
            .SqlQueryRaw<decimal>(sql, [.. args])
            .SingleAsync(cancellationToken);
    }
}
