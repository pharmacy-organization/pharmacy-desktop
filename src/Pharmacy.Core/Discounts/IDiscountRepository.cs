namespace Pharmacy.Core.Discounts;

/// <summary>
/// Data access for discount campaign management. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core; the implementation lives in
/// <c>Pharmacy.Data</c>.
/// </summary>
public interface IDiscountRepository
{
    /// <summary>Every campaign, most recently created first (enabled ones first, matching the web's ordering).</summary>
    Task<IReadOnlyList<DiscountRow>> ListAsync(CancellationToken cancellationToken = default);

    Task<DiscountRow?> FindAsync(ulong id, CancellationToken cancellationToken = default);

    Task<ulong> CreateAsync(DiscountInput input, CancellationToken cancellationToken = default);

    Task UpdateAsync(ulong id, DiscountInput input, CancellationToken cancellationToken = default);

    Task ToggleAsync(ulong id, CancellationToken cancellationToken = default);

    Task DeleteAsync(ulong id, CancellationToken cancellationToken = default);
}
