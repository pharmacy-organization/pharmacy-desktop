namespace Pharmacy.Core.Catalog;

/// <summary>
/// Business rules behind the categories screen. The web app has no
/// <c>CategoryService</c> — <c>CategoryController</c> is one of the "fat"
/// controllers, with its validation inline in <c>validateData()</c> and its
/// slug fallback in the model's <c>booted()</c> saving hook. Both are gathered
/// here, because on this side the controller layer does not exist.
/// </summary>
public sealed class CategoryService(ICategoryRepository categories)
{
    /// <summary>The <c>max:255</c> on name and slug — both are <c>VARCHAR(255)</c>.</summary>
    private const int MaxLength = 255;

    public Task<IReadOnlyList<CategoryRow>> ListAsync(CancellationToken cancellationToken = default) =>
        categories.ListAsync(cancellationToken);

    public async Task<SaveResult> CreateAsync(
        CategoryInput input,
        CancellationToken cancellationToken = default)
    {
        var (errors, slug) = await ValidateAsync(input, ignoreId: null, cancellationToken);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        await categories.CreateAsync(Trimmed(input), slug, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(
        ulong id,
        CategoryInput input,
        CancellationToken cancellationToken = default)
    {
        var (errors, slug) = await ValidateAsync(input, id, cancellationToken);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        await categories.UpdateAsync(id, Trimmed(input), slug, cancellationToken);

        return SaveResult.Ok();
    }

    public Task DeleteAsync(ulong id, CancellationToken cancellationToken = default) =>
        categories.DeleteAsync(id, cancellationToken);

    /// <summary>
    /// Port of <c>CategoryController::validateData()</c> plus the model's slug
    /// fallback. Returns the field errors and, when there are none, the slug
    /// that will actually be written.
    /// </summary>
    private async Task<(Dictionary<string, string> Errors, string Slug)> ValidateAsync(
        CategoryInput input,
        ulong? ignoreId,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string>();
        var name = input.Name?.Trim() ?? string.Empty;
        var slug = input.Slug?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            errors["name"] = "The name field is required.";
        }
        else if (name.Length > MaxLength)
        {
            errors["name"] = $"The name may not be greater than {MaxLength} characters.";
        }

        if (slug.Length > MaxLength)
        {
            errors["slug"] = $"The slug may not be greater than {MaxLength} characters.";
        }

        // A blank slug is filled from the name, exactly as Category::booted()
        // does on save. Done before the uniqueness check so a generated slug is
        // checked too — the web app only validates a slug the user typed and
        // lets a duplicate generated one surface as a DB constraint error. A
        // till gets a field message instead of a raw MySqlException.
        var effective = slug.Length > 0 ? slug : Slug.Make(name);

        if (errors.Count == 0
            && effective.Length > 0
            && await categories.SlugExistsAsync(effective, ignoreId, cancellationToken))
        {
            errors["slug"] = slug.Length > 0
                ? "The slug has already been taken."
                : $"Another category already uses the slug \"{effective}\". Enter one manually.";
        }

        return (errors, effective);
    }

    private static CategoryInput Trimmed(CategoryInput input) => input with
    {
        Name = input.Name.Trim(),
        Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
    };
}
