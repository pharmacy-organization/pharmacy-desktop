namespace Pharmacy.Core.Dashboard;

/// <summary>
/// Data access behind the dashboard. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
///
/// Revenue, COGS and expense figures are NOT declared here — they come from
/// <c>Pharmacy.Core.Financials.IFinancialRepository</c>, the same source the
/// Financials report reads, so the two screens cannot drift apart. This
/// interface is left with only the one query that is genuinely dashboard-only.
/// </summary>
public interface IDashboardRepository
{
    /// <summary>Remaining stock units grouped by category, biggest first.</summary>
    Task<IReadOnlyList<InventorySlice>> InventoryByCategoryAsync(CancellationToken cancellationToken = default);
}
