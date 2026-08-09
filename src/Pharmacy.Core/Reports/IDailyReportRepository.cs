namespace Pharmacy.Core.Reports;

public interface IDailyReportRepository
{
    Task<IReadOnlyList<SaleOnDateRow>> InvoicesOnDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExpenseOnDateRow>> ExpensesOnDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockInvoiceOnDateRow>> StockInvoicesOnDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoanGivenRow>> LoansGivenOnAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoanPaymentRow>> LoanPaymentsOnAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReturnOnDateRow>> ReturnsOnDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cost of units sold on <paramref name="date"/> that came from the given
    /// batches. Used to value how much of today's newly-added stock has
    /// already sold. Empty <paramref name="batchIds"/> short-circuits to 0.
    /// </summary>
    Task<decimal> CostSoldFromBatchesOnDateAsync(IReadOnlyList<ulong> batchIds, DateOnly date, CancellationToken cancellationToken = default);
}
