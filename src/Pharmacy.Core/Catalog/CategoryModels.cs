namespace Pharmacy.Core.Catalog;

/// <summary>
/// One row of the categories listing — the desktop twin of what
/// <c>CategoryController::index()</c> hands to DataTables
/// (<c>Category::withCount('products')</c>).
/// </summary>
/// <param name="ProductCount">
/// Live products in the category. Soft-deleted products are excluded, matching
/// <c>withCount</c> on a model that uses <c>SoftDeletes</c>.
/// </param>
public sealed record CategoryRow(
    ulong Id,
    string Name,
    string Slug,
    string? Description,
    bool IsActive,
    bool AllowsLooseSale,
    int ProductCount);

/// <summary>
/// The editable fields, exactly the set <c>dashboard/categories/_form.blade.php</c>
/// posts. <c>allows_loose_sale</c> is intentionally absent: the column exists
/// and the till reads it, but the web form does not offer it, so neither does
/// this one — the listing shows it read-only instead.
/// </summary>
public sealed record CategoryInput
{
    public required string Name { get; init; }

    /// <summary>Optional; blank means "generate from the name", as the model's saving hook does.</summary>
    public string? Slug { get; init; }

    public string? Description { get; init; }

    /// <summary>The form's checkbox — unchecked posts nothing, which Laravel reads as false.</summary>
    public bool IsActive { get; init; } = true;
}
