namespace Pharmacy.Core.Financials;

/// <summary>
/// Data access shared by the Financials report, the Dashboard and the Daily
/// report. Single source of truth for revenue/COGS/receivables math — see
/// <c>Pharmacy.Data.Repositories.FinancialRepository</c>'s class remarks
/// before adding a second implementation of any of these anywhere else.
/// </summary>
public interface IFinancialRepository
{
    Task<SalesAggregate> SalesAggregateAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Accrual-basis Total Sale: everything billed in the window, net of returns.</summary>
    Task<decimal> SalesRevenueBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Raw billed total, never reduced for a return. Profit is built from this, paired with <see cref="CogsBetweenAsync"/>.</summary>
    Task<decimal> BilledRevenueBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Cash actually received in the window (cash-basis revenue).</summary>
    Task<decimal> CashReceivedBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Refunds paid out on returns processed in the window, dated by the return. Null <paramref name="credit"/> = both streams.</summary>
    Task<decimal> RefundsBetweenAsync(DateTime from, DateTime to, bool? credit = null, CancellationToken cancellationToken = default);

    /// <summary>Cost of goods sold in the window. Never reduced for a return — see the class remarks.</summary>
    Task<decimal> CogsBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    Task<decimal> OnlineReceivedBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    Task<decimal> ExpensesBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    Task<CustomerReceivables> CustomerReceivablesAsync(CancellationToken cancellationToken = default);

    Task<SupplierDebt> SupplierDebtAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SupplierOwed>> SuppliersOwedAsync(int limit = 10, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TopProduct>> TopProductsAsync(DateTime from, DateTime to, int limit = 8, CancellationToken cancellationToken = default);

    Task<int> ActiveSuppliersAsync(CancellationToken cancellationToken = default);

    Task<int> SuppliersAddedBetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);
}
