namespace Pharmacy.Core.Catalog;

/// <summary>
/// Business rules behind the products screen — validation, the listing filters,
/// and the batch arithmetic <c>ProductController::store()/update()</c> performs
/// inline on the web.
///
/// Every money figure goes through <see cref="Money.Round"/>, which rounds
/// halves away from zero like PHP's <c>round()</c>. Using
/// <c>Math.Round</c> directly here would disagree with the web app on values
/// like 2.125 and quietly drift the stock valuation.
/// </summary>
public sealed class ProductService(IProductRepository products)
{
    private const int MaxLength = 255;

    /// <summary>
    /// The listing, with the toolbar's company and low-stock filters applied.
    /// The web app pushes both into SQL; the set is already in memory here, so
    /// they are the same two predicates written as LINQ.
    /// </summary>
    public async Task<IReadOnlyList<ProductRow>> ListAsync(
        ProductFilter filter,
        CancellationToken cancellationToken = default)
    {
        var rows = await products.ListAsync(cancellationToken);

        IEnumerable<ProductRow> filtered = rows;

        if (filter.CompanyId is { } companyId)
        {
            filtered = filtered.Where(p => p.CompanyId == companyId);
        }

        if (filter.LowStockOnly)
        {
            filtered = filtered.Where(p => p.IsLowStock);
        }

        return filtered.ToList();
    }

    public Task<IReadOnlyList<BatchRow>> BatchesAsync(
        ulong productId,
        CancellationToken cancellationToken = default) =>
        products.BatchesAsync(productId, cancellationToken);

    /// <summary>
    /// Loads a product for editing. The row comes from the same aggregate query
    /// the listing uses, so the counts on screen agree with the table behind it.
    /// </summary>
    public async Task<ProductDetail?> DetailAsync(
        ulong productId,
        CancellationToken cancellationToken = default)
    {
        var row = (await products.ListAsync(cancellationToken))
            .FirstOrDefault(p => p.Id == productId);

        if (row is null)
        {
            return null;
        }

        return new ProductDetail(row, await products.BatchesAsync(productId, cancellationToken));
    }

    public async Task<SaveResult> CreateAsync(
        ProductInput input,
        CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, ignoreId: null, cancellationToken);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        var trimmed = Trimmed(input);
        var id = await products.CreateAsync(trimmed, cancellationToken);

        // A new product has no stored batches, so every row is an insert and
        // every one clears its tax/discount rates.
        await products.SaveBatchesAsync(id, Writes(trimmed.Batches, stored: []), cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(
        ulong id,
        ProductInput input,
        CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, id, cancellationToken);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        var trimmed = Trimmed(input);
        var stored = await products.BatchesAsync(id, cancellationToken);

        await products.UpdateAsync(id, trimmed, cancellationToken);
        await products.SaveBatchesAsync(id, Writes(trimmed.Batches, stored), cancellationToken);

        return SaveResult.Ok();
    }

    public Task DeleteAsync(ulong id, CancellationToken cancellationToken = default) =>
        products.DeleteAsync(id, cancellationToken);

    /// <summary>
    /// Turns the form's batch rows into what gets written, deriving the four
    /// values the form never posts. Port of the attribute block in
    /// <c>ProductController::update()</c>.
    /// </summary>
    private static IReadOnlyList<BatchWrite> Writes(
        IReadOnlyList<BatchInput> batches,
        IReadOnlyList<BatchRow> stored)
    {
        var byId = stored.ToDictionary(b => b.Id);

        return batches.Select(row =>
        {
            var packSize = Math.Max(1, row.UnitsPerPack);
            var existing = row.Id is { } id && byId.TryGetValue(id, out var found) ? found : null;

            // Tax and discount are recorded only by the Add-quantities builder
            // and apply to the cost side. This form has no such fields, so a
            // cost typed here is a raw final number: if it differs from what is
            // stored, the batch's rates no longer describe it — clear them. A
            // selling-price change never affects the cost-side rates, and a new
            // batch has no rates to keep.
            var clearRates = existing is null
                || Money.Round(row.CostPrice) != Money.Round(existing.CostPrice);

            return new BatchWrite(
                row.Id,
                row.Quantity,
                packSize,
                row.LooseRemaining,
                row.CostPrice,
                row.RetailPrice,
                // Unit price is derived: pack price ÷ units per pack.
                Money.Round(row.RetailPrice / packSize),
                Money.Round(row.RetailPrice * row.Quantity),
                Money.Round(row.CostPrice * row.Quantity),
                row.ExpiryDate,
                clearRates);
        }).ToList();
    }

    /// <summary>Port of the validation array in <c>ProductController::update()</c>.</summary>
    private async Task<Dictionary<string, string>> ValidateAsync(
        ProductInput input,
        ulong? ignoreId,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? string.Empty;
        var code = input.Code?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            errors["name"] = "The name field is required.";
        }
        else if (name.Length > MaxLength)
        {
            errors["name"] = $"The name may not be greater than {MaxLength} characters.";
        }

        if (code.Length > MaxLength)
        {
            errors["code"] = $"The code may not be greater than {MaxLength} characters.";
        }
        else if (code.Length > 0 && await products.CodeExistsAsync(code, ignoreId, cancellationToken))
        {
            errors["code"] = "The code has already been taken.";
        }

        var image = input.Image?.Trim();

        if (!string.IsNullOrEmpty(image) && !image.StartsWith("http://") && !image.StartsWith("https://"))
        {
            errors["image"] = "The image must be a full http:// or https:// link.";
        }

        if (input.Batches.Count == 0)
        {
            errors["batches"] = "Add at least one quantity batch.";
        }

        foreach (var batch in input.Batches)
        {
            if (batch.Quantity < 0)
            {
                errors["batches"] = "Quantity cannot be negative.";
                break;
            }

            if (batch.UnitsPerPack < 1)
            {
                errors["batches"] = "Units per pack must be at least 1.";
                break;
            }

            if (batch.CostPrice < 0 || batch.RetailPrice < 0)
            {
                errors["batches"] = "Prices cannot be negative.";
                break;
            }

            if (batch.LooseRemaining < 0)
            {
                errors["batches"] = "Loose remaining cannot be negative.";
                break;
            }
        }

        return errors;
    }

    private static ProductInput Trimmed(ProductInput input) => input with
    {
        Name = input.Name.Trim(),
        Code = string.IsNullOrWhiteSpace(input.Code) ? null : input.Code.Trim(),
        Image = string.IsNullOrWhiteSpace(input.Image) ? null : input.Image.Trim(),
    };
}
