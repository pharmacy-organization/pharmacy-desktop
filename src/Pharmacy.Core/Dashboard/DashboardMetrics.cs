namespace Pharmacy.Core.Dashboard;

/// <summary>
/// One month of the monthly-review series. The web app ships this as the
/// positional array <c>[label, revenue, profit, expenses]</c>; named fields are
/// the same data with the index-guessing removed.
/// </summary>
/// <param name="Label">Short month name, e.g. "Mar".</param>
/// <param name="Revenue">Cash actually received in the month.</param>
/// <param name="Profit">Gross profit — revenue minus COGS. Operating expenses are NOT netted out.</param>
/// <param name="Expenses">Operating spend recorded against the month, shown for reference only.</param>
public sealed record MonthlyReviewPoint(string Label, decimal Revenue, decimal Profit, decimal Expenses);

/// <summary>Remaining stock units held in one category.</summary>
public sealed record InventorySlice(string Category, int Units);

/// <summary>
/// The dashboard's live payload. Money and debt figures (supplier debt,
/// receivables) deliberately live on the Financials report instead, matching
/// the web app.
/// </summary>
public sealed record DashboardMetrics(
    IReadOnlyList<MonthlyReviewPoint> Chart,
    IReadOnlyList<InventorySlice> Inventory);
