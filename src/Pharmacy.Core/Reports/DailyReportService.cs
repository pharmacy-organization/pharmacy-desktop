using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Reports;

/// <summary>Port of <c>App\Services\DailyReportService</c>.</summary>
public sealed class DailyReportService(IDailyReportRepository repo)
{
    /// <summary>
    /// Everything for one day's report: the invoices raised (with paid /
    /// remaining), the expenses recorded, and the roll-up totals.
    /// </summary>
    public async Task<DailyReport> ReportAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var invoices = await repo.InvoicesOnDateAsync(date, cancellationToken);
        var expenses = await repo.ExpensesOnDateAsync(date, cancellationToken);
        var stockInvoices = await repo.StockInvoicesOnDateAsync(date, cancellationToken);
        var loansGiven = await repo.LoansGivenOnAsync(date, cancellationToken);
        var loanPayments = await repo.LoanPaymentsOnAsync(date, cancellationToken);
        var returns = await repo.ReturnsOnDateAsync(date, cancellationToken);

        var salesTotal = Money.Round(invoices.Sum(s => s.Total));
        var paidTotal = Money.Round(invoices.Sum(s => s.AmountPaid));
        var cardInvoices = invoices.Where(s => s.IsOnlinePayment).ToList();
        var onlineTotal = Money.Round(cardInvoices.Sum(s => s.AmountPaid));
        var remainingTotal = Money.Round(invoices.Sum(s => s.BalanceDue));
        var expenseTotal = Money.Round(expenses.Sum(e => e.Amount));

        // Cost of stock bought in today (add-quantities + purchase save-to-stock).
        var stockTotal = Money.Round(stockInvoices.Sum(i => i.Cost));
        var stockBatchCount = stockInvoices.Sum(i => i.BatchCount);

        // Cost of today's newly-added stock that has already sold today, and
        // the cost of today's purchases still unsold.
        var todayBatchIds = stockInvoices.SelectMany(i => i.BatchIds).ToList();
        var soldFromTodayStock = await repo.CostSoldFromBatchesOnDateAsync(todayBatchIds, date, cancellationToken);
        var stockUnsold = Money.Round(stockTotal - soldFromTodayStock);

        var loansGivenTotal = Money.Round(loansGiven.Sum(l => l.Amount));
        var loanRepaidTotal = Money.Round(loanPayments.Sum(p => p.Amount));

        // Money lent out and money collected back, interleaved into one
        // chronological ledger for the report.
        var loanActivity = loansGiven
            .Select(l => new LoanActivityRow(
                LoanActivityType.Given,
                l.CreatedAt,
                l.Borrower,
                l.Phone,
                l.Staff,
                l.DueOn,
                l.Amount,
                Money.Round(l.Amount - l.Paid),
                LoanStatuses.ForLoan(l.Amount, l.Paid, l.DueOn)))
            .Concat(loanPayments.Select(p => new LoanActivityRow(
                LoanActivityType.Repayment,
                p.PaidAt,
                p.Borrower,
                p.Phone,
                p.Staff,
                p.DueOn,
                p.Amount,
                Money.Round(p.LoanAmount - p.LoanPaidTotal),
                LoanStatuses.ForLoan(p.LoanAmount, p.LoanPaidTotal, p.DueOn))))
            .OrderBy(row => row.At ?? DateTime.MinValue)
            .ToList();

        // Refunds are charged to the day the goods came back, never to the day
        // of the original sale. Only walk-in refunds are cash out of the till;
        // a refund on a credit sale cancels debt instead.
        var refundTotal = Money.Round(returns.Sum(r => r.Refund));
        var cashRefundTotal = Money.Round(returns.Where(r => !r.IsCredit).Sum(r => r.Refund));
        var creditRefundTotal = Money.Round(refundTotal - cashRefundTotal);

        var totals = new DailyTotals(
            InvoiceCount: invoices.Count,
            Sales: salesTotal,
            Paid: paidTotal,
            ReturnCount: returns.Count,
            Refunds: refundTotal,
            CashRefunds: cashRefundTotal,
            CreditRefunds: creditRefundTotal,
            NetCash: Money.Round(paidTotal - cashRefundTotal),
            Online: onlineTotal,
            CardCount: cardInvoices.Count,
            LoanGivenCount: loansGiven.Count,
            LoansGiven: loansGivenTotal,
            LoanPaymentCount: loanPayments.Count,
            LoansRepaid: loanRepaidTotal,
            LoanActivityCount: loanActivity.Count,
            LoansNet: Money.Round(loansGivenTotal - loanRepaidTotal),
            Remaining: remainingTotal,
            ExpenseCount: expenses.Count,
            Expenses: expenseTotal,
            StockInvoiceCount: stockInvoices.Count,
            StockBatchCount: stockBatchCount,
            StockCost: stockTotal,
            SoldFromTodayStock: Money.Round(soldFromTodayStock),
            StockUnsold: stockUnsold);

        return new DailyReport(date, totals, cardInvoices, returns, loanActivity, stockInvoices, expenses);
    }
}
