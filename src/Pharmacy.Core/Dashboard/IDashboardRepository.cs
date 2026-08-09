namespace Pharmacy.Core.Dashboard;

/// <summary>
/// Data access behind the dashboard. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
///
/// Window bounds are ported exactly as the web app writes them, which is not
/// uniform: the sales aggregates use <c>whereBetween</c> and so are inclusive
/// at both ends, while expenses use <c>&gt;= from</c> / <c>&lt; to</c> and so
/// are half-open. The web docblocks all claim <c>[from, to)</c>; the code is
/// what these have to agree with, so the inconsistency is preserved rather
/// than tidied. Fix it in the web app first if it should change.
/// </summary>
public interface IDashboardRepository
{
    /// <summary>
    /// Cash actually received in <c>[from, to]</c> — the cash-basis revenue
    /// figure. Three streams, kept from double-counting: walk-in sales'
    /// <c>amount_paid</c> (dated by the sale), every credit-sale receipt from
    /// <c>customer_payments</c> (dated by <c>paid_at</c>), minus refunds on
    /// walk-in sales (dated by the return). Refunds on credit sales are not
    /// cash out — they cancel debt and are netted off receivables instead.
    /// Web twin: <c>FinancialRepository::cashReceivedBetween()</c>.
    /// </summary>
    Task<decimal> CashReceivedBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cost of goods actually sold in <c>[from, to]</c>, net of returns.
    /// Web twin: <c>FinancialRepository::cogsBetween()</c>.
    /// </summary>
    Task<decimal> CogsBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Operating spend recorded in <c>[from, to)</c>, dated by <c>spent_on</c>
    /// (a DATE column, so only the date part of the bounds is compared).
    /// Web twin: <c>ExpenseRepository::totalBetween()</c>.
    /// </summary>
    Task<decimal> ExpenseTotalBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Remaining stock units grouped by category, biggest first.</summary>
    Task<IReadOnlyList<InventorySlice>> InventoryByCategoryAsync(CancellationToken cancellationToken = default);
}
