namespace Pharmacy.Core.Suppliers;

/// <summary>
/// Data access for suppliers and their supply/payment ledger. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core; the implementation lives in
/// <c>Pharmacy.Data</c>.
/// </summary>
public interface ISupplierRepository
{
    /// <summary>Every supplier, name order.</summary>
    Task<IReadOnlyList<SupplierRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>A supplier's profile plus the companies it supplies, or null if gone.</summary>
    Task<SupplierProfile?> FindAsync(ulong id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The supplier's whole supply history with each supply's payments, newest
    /// supplied-date first. Unfiltered: the period filter is applied over this
    /// in the service, exactly as the web app filters the loaded collection.
    /// </summary>
    Task<IReadOnlyList<SupplierSupplyRow>> SuppliesForAsync(ulong supplierId, CancellationToken cancellationToken = default);

    /// <summary>Whether the supplier has any supply record — the delete guard.</summary>
    Task<bool> HasSuppliesAsync(ulong supplierId, CancellationToken cancellationToken = default);

    Task<ulong> CreateAsync(SupplierInput input, CancellationToken cancellationToken = default);

    Task UpdateAsync(ulong id, SupplierInput input, CancellationToken cancellationToken = default);

    /// <summary>Soft-deletes the supplier. Caller has already checked <see cref="HasSuppliesAsync"/>.</summary>
    Task DeleteAsync(ulong id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a new supply. Logs the up-front amount as the first payment
    /// ("Initial payment") when <see cref="SupplyInput.PaidAmount"/> is positive.
    /// </summary>
    Task<ulong> AddSupplyAsync(ulong supplierId, SupplyInput input, CancellationToken cancellationToken = default);

    /// <summary>The supply's current remaining balance — read fresh right before validating a payment.</summary>
    Task<decimal> RemainingAmountAsync(ulong supplyId, CancellationToken cancellationToken = default);

    /// <summary>Appends a payment and recomputes the supply's paid/remaining totals.</summary>
    Task RecordSupplyPaymentAsync(
        ulong supplyId,
        decimal amount,
        DateOnly? paidAt,
        string? note,
        CancellationToken cancellationToken = default);

    /// <summary>Soft-deletes the supply record. Its payments are left as-is, exactly as the web app leaves them.</summary>
    Task DeleteSupplyAsync(ulong supplyId, CancellationToken cancellationToken = default);
}
