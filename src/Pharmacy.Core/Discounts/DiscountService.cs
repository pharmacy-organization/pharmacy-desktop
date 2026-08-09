namespace Pharmacy.Core.Discounts;

/// <summary>
/// Port of <c>App\Services\DiscountService</c> plus the validation
/// <c>StoreDiscountRequest</c>/<c>UpdateDiscountRequest</c> do around it —
/// discount campaign management (distinct from <see cref="DiscountReportService"/>,
/// which only reports on discounts already applied to sales).
/// </summary>
public sealed class DiscountService(IDiscountRepository discounts)
{
    private const int NameMaxLength = 255;

    public Task<IReadOnlyList<DiscountRow>> ListAsync(CancellationToken cancellationToken = default) =>
        discounts.ListAsync(cancellationToken);

    public async Task<SaveResult> CreateAsync(DiscountInput input, CancellationToken cancellationToken = default)
    {
        var errors = Validate(input);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        await discounts.CreateAsync(Trimmed(input) with { IsActive = true }, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(ulong id, DiscountInput input, CancellationToken cancellationToken = default)
    {
        var errors = Validate(input);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        await discounts.UpdateAsync(id, Trimmed(input), cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Enable/disable without touching history — the safe alternative to deleting a used discount.</summary>
    public Task ToggleAsync(ulong id, CancellationToken cancellationToken = default) =>
        discounts.ToggleAsync(id, cancellationToken);

    /// <summary>A discount already applied to a sale is history — disable it instead.</summary>
    public async Task<SaveResult> DeleteAsync(ulong id, string name, CancellationToken cancellationToken = default)
    {
        var current = await discounts.FindAsync(id, cancellationToken);

        if (current is null)
        {
            return SaveResult.Invalid("discount", "This discount no longer exists.");
        }

        if (current.HasSales)
        {
            return SaveResult.Invalid(
                "discount",
                $"Cannot delete discount {name}: it has already been applied to sales. Disable it instead.");
        }

        await discounts.DeleteAsync(id, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Port of the two Form Requests' shared rules. A percent discount can never exceed 100.</summary>
    private static Dictionary<string, string> Validate(DiscountInput input)
    {
        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            errors["name"] = "The name field is required.";
        }
        else if (name.Length > NameMaxLength)
        {
            errors["name"] = $"The name field must not be greater than {NameMaxLength} characters.";
        }

        var ceiling = input.Type == Enums.DiscountType.Percent ? 100m : 9999999m;

        if (input.Value < 0)
        {
            errors["value"] = "The value field must be at least 0.";
        }
        else if (input.Value > ceiling)
        {
            errors["value"] = $"The value field must not be greater than {ceiling:0}.";
        }

        if (input.StartsOn is { } starts && input.EndsOn is { } ends && ends < starts)
        {
            errors["ends_on"] = "The ends on field must be a date after or equal to starts on.";
        }

        return errors;
    }

    private static DiscountInput Trimmed(DiscountInput input) => input with { Name = input.Name.Trim() };
}
