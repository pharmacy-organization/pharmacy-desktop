namespace Pharmacy.Core.Catalog;

/// <summary>
/// One row of the formulas listing — what <c>FormulaController::index()</c>
/// hands to DataTables (<c>Formula::withCount('products')</c>).
/// </summary>
/// <param name="ProductCount">
/// Live products pointing at this formula. Soft-deleted products are excluded,
/// matching <c>withCount</c> on a model that uses <c>SoftDeletes</c>.
/// </param>
public sealed record FormulaRow(ulong Id, string Name, int ProductCount);

/// <summary>
/// The editable fields. A formula is name-only — the active ingredient, e.g.
/// "Paracetamol 500mg" — and <c>formulas.name</c> is <b>unique</b>, which is
/// the one thing that separates this screen from companies.
/// </summary>
public sealed record FormulaInput
{
    public required string Name { get; init; }
}
