namespace Pharmacy.Core.Catalog;

/// <summary>
/// Business rules behind the "add many products at once" create screen. Port
/// of <c>StoreProductRequest</c>'s validation plus the per-row batch logic in
/// <c>ProductController::store()</c>.
///
/// Field errors are keyed <c>products.{index}.{field}</c>, the same shape the
/// web validator uses, so a screen with many rows can hang each message under
/// the right row's field.
/// </summary>
public sealed class ProductBatchCreateService(IProductRepository products)
{
    private const int MaxLength = 255;

    public async Task<SaveResult> CreateAsync(
        IReadOnlyList<NewProductInput> rows,
        string? idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (rows.Count == 0)
        {
            return SaveResult.Invalid("products", "Add at least one product.");
        }

        var errors = new Dictionary<string, string>();

        // Codes must be distinct within the submission, on top of the DB's own
        // uniqueness — two blank rows both pointing at the same barcode would
        // otherwise pass the per-row DB check and collide on insert.
        var duplicateCodes = rows
            .Select((row, index) => (index, code: row.Code?.Trim()))
            .Where(r => !string.IsNullOrEmpty(r.code))
            .GroupBy(r => r.code, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g);

        foreach (var (index, _) in duplicateCodes)
        {
            errors[$"products.{index}.code"] = "The code has already been taken.";
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var name = row.Name.Trim();

            if (name.Length == 0)
            {
                errors[$"products.{i}.name"] = "The name field is required.";
            }
            else if (name.Length > MaxLength)
            {
                errors[$"products.{i}.name"] = $"The name may not be greater than {MaxLength} characters.";
            }

            var code = row.Code?.Trim();

            if (code is { Length: > 0 } && !errors.ContainsKey($"products.{i}.code"))
            {
                if (code.Length > MaxLength)
                {
                    errors[$"products.{i}.code"] = $"The code may not be greater than {MaxLength} characters.";
                }
                else if (await products.CodeExistsAsync(code, ignoreId: null, cancellationToken))
                {
                    errors[$"products.{i}.code"] = "The code has already been taken.";
                }
            }

            // Quantity is optional (a name-only product); once given, pricing
            // becomes required, mirroring StoreProductRequest::withValidator.
            if (row.Quantity is not null)
            {
                if (row.CostPrice is null)
                {
                    errors[$"products.{i}.cost_price"] = "The price is required when a quantity is entered.";
                }

                if (row.RetailPrice is null)
                {
                    errors[$"products.{i}.retail_price"] = "The price is required when a quantity is entered.";
                }
            }

            if (row.AllowsLooseSale && row.UnitsPerPack is null)
            {
                errors[$"products.{i}.units_per_pack"] = "Units per pack is required for a loose-sale product.";
            }
        }

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        // A repeated submit under the same idempotency key is a no-op, the
        // same as the web's caught QueryException path — not a failure.
        await products.CreateManyAsync(
            rows.Select(Trimmed).ToList(),
            idempotencyKey,
            cancellationToken);

        return SaveResult.Ok();
    }

    private static NewProductInput Trimmed(NewProductInput row) => row with
    {
        Name = row.Name.Trim(),
        Code = string.IsNullOrWhiteSpace(row.Code) ? null : row.Code.Trim(),
    };
}
