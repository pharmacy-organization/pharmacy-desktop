using System.Globalization;

namespace Pharmacy.Core.Suppliers;

/// <summary>One row of the suppliers listing.</summary>
public sealed record SupplierRow(
    ulong Id,
    string Name,
    string? Phone,
    string? Email,
    bool IsActive)
{
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "—" : Phone;

    public string EmailDisplay => string.IsNullOrWhiteSpace(Email) ? "—" : Email;

    public string StatusLabel => IsActive ? "active" : "inactive";
}

/// <summary>The supplier's profile fields — the detail screen's header card.</summary>
public sealed record SupplierProfile(
    ulong Id,
    string Name,
    string? Phone,
    string? Email,
    string? Address,
    string? Notes,
    bool IsActive,
    IReadOnlyList<ulong> CompanyIds,
    IReadOnlyList<string> CompanyNames)
{
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "—" : Phone;

    public string EmailDisplay => string.IsNullOrWhiteSpace(Email) ? "—" : Email;

    public string AddressDisplay => string.IsNullOrWhiteSpace(Address) ? "—" : Address;

    public string CompaniesDisplay => CompanyNames.Count == 0 ? "—" : string.Join(", ", CompanyNames);

    public string StatusLine => IsActive ? "Active supplier" : "Inactive supplier";
}

/// <summary>One payment against a supply — either the up-front amount logged at creation or a later collection.</summary>
public sealed record SupplierPaymentRow(ulong Id, decimal Amount, string? Note, DateOnly PaidAt)
{
    public string NoteDisplay => string.IsNullOrWhiteSpace(Note) ? "—" : Note;

    public string PaidAtDisplay => PaidAt.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>One delivery/invoice from a supplier, with the payments logged against it.</summary>
public sealed record SupplierSupplyRow(
    ulong Id,
    string? Reference,
    string? Description,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    string? ReceiptImage,
    DateOnly? SuppliedAt,
    IReadOnlyList<SupplierPaymentRow> Payments)
{
    public string ReferenceDisplay => string.IsNullOrWhiteSpace(Reference) ? "—" : Reference;

    public string DescriptionDisplay => string.IsNullOrWhiteSpace(Description)
        ? "—"
        : Description.Length > 50 ? Description[..50] + "…" : Description;

    public string SuppliedAtDisplay => SuppliedAt?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "—";

    public bool IsPaidOff => RemainingAmount <= 0;

    public bool HasReceipt => !string.IsNullOrWhiteSpace(ReceiptImage);

    /// <summary>
    /// Only a remote URL can be opened here — a path on the web app's local
    /// public disk (the only other kind <c>receiptUrl()</c> resolves) is not
    /// reachable from this client. Twin of the web page showing "n/a" either way.
    /// </summary>
    public string? ReceiptUrl =>
        HasReceipt && (ReceiptImage!.StartsWith("http://") || ReceiptImage.StartsWith("https://"))
            ? ReceiptImage
            : null;

    public int PaymentCount => Payments.Count;

    public bool HasPayments => Payments.Count > 0;
}

/// <summary>
/// The supply-ledger period filter. Twin of the <c>period</c> query string
/// <c>SupplierController::show()</c> reads (<c>day|week|month|all</c>).
/// </summary>
public enum SupplyPeriod
{
    All,
    Day,
    Week,
    Month,
}

/// <summary>Account totals across every supply record, unaffected by the period filter.</summary>
public sealed record SupplierTotals(decimal Total, decimal Paid, decimal Remaining);

/// <summary>The editable supplier fields.</summary>
public sealed record SupplierInput
{
    public required string Name { get; init; }

    public string? Phone { get; init; }

    public string? Email { get; init; }

    public string? Address { get; init; }

    public string? Notes { get; init; }

    public bool IsActive { get; init; } = true;

    /// <summary>Which companies this supplier supplies — synced onto the <c>company_supplier</c> pivot.</summary>
    public required IReadOnlyList<ulong> CompanyIds { get; init; }
}

/// <summary>A new supply record's posted fields. No receipt — see <see cref="SupplierSupplyRow.ReceiptUrl"/>.</summary>
public sealed record SupplyInput
{
    public string? Reference { get; init; }

    public string? Description { get; init; }

    public required decimal TotalAmount { get; init; }

    public required decimal PaidAmount { get; init; }

    public DateOnly? SuppliedAt { get; init; }
}
