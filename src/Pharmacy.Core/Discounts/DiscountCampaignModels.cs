using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Discounts;

/// <summary>
/// One discount campaign row. Port of the columns
/// <c>DiscountController::index()</c> maps for its DataTable, plus whether the
/// campaign has ever been applied to a sale (drives the delete guard).
/// </summary>
public sealed record DiscountRow(
    ulong Id,
    string Name,
    DiscountType Type,
    decimal Value,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    bool IsActive,
    bool HasSales);

/// <summary>Create/update payload. <c>IsActive</c> is ignored on create — a new campaign always starts enabled.</summary>
public sealed record DiscountInput(
    string Name,
    DiscountType Type,
    decimal Value,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    bool IsActive);
