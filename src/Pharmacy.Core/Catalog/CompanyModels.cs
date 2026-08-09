namespace Pharmacy.Core.Catalog;

/// <summary>
/// One row of the companies listing — what <c>CompanyController::index()</c>
/// hands to DataTables (<c>Company::withCount('products')</c>), plus the
/// supplier count.
/// </summary>
/// <param name="ProductCount">
/// Live products carrying this company. Soft-deleted products are excluded,
/// matching <c>withCount</c> on a model that uses <c>SoftDeletes</c> — and so
/// the count agrees with the delete guard, which uses the same relation.
/// </param>
/// <param name="SupplierCount">
/// Suppliers linked through the <c>company_supplier</c> pivot. Not a column on
/// the web listing; shown here because the pivot decides which products the
/// purchase builder offers for a supplier, and nothing else surfaces it.
/// </param>
public sealed record CompanyRow(
    ulong Id,
    string Name,
    int ProductCount,
    int SupplierCount)
{
    /// <summary>
    /// The web app hides the Delete button when the company still has
    /// products, and <c>destroy()</c> refuses it again server-side.
    /// </summary>
    public bool IsDeletable => ProductCount == 0;
}

/// <summary>
/// The editable fields. A company is name-only — that is the whole of
/// <c>Company::$fillable</c> and of <c>dashboard/companies/_form.blade.php</c>.
/// </summary>
public sealed record CompanyInput
{
    public required string Name { get; init; }
}
