using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Reports;

/// <summary>One completed sale on the report date, as read off the ledger.</summary>
public sealed record SaleOnDateRow(
    string Reference,
    DateTime CreatedAt,
    string? Cashier,
    decimal Total,
    decimal AmountPaid,
    bool IsOnlinePayment)
{
    public decimal BalanceDue => Math.Round(Total - AmountPaid, 2);
}

public sealed record ExpenseOnDateRow(string Title, string CategoryLabel, string RecordedBy, decimal Amount);

/// <summary>One stock invoice raised on the report date, batches already summarised.</summary>
public sealed record StockInvoiceOnDateRow(
    string Name,
    DateTime CreatedAt,
    string ProductSummary,
    int BatchCount,
    decimal Cost,
    IReadOnlyList<ulong> BatchIds);

public sealed record LoanGivenRow(
    DateTime? CreatedAt,
    string? Borrower,
    string? Phone,
    string? Staff,
    DateOnly? DueOn,
    decimal Amount,
    decimal Paid);

public sealed record LoanPaymentRow(
    DateTime PaidAt,
    string? Borrower,
    string? Phone,
    string? Staff,
    DateOnly? DueOn,
    decimal Amount,
    decimal LoanAmount,
    decimal LoanPaidTotal);

/// <summary>One row of the day's combined loan ledger — given or repaid.</summary>
public sealed record LoanActivityRow(
    LoanActivityType Type,
    DateTime? At,
    string? Borrower,
    string? Phone,
    string? Staff,
    DateOnly? DueOn,
    decimal Amount,
    decimal? Remaining,
    LoanStatus? Status);

public sealed record ReturnOnDateRow(
    string Reference,
    DateTime CreatedAt,
    string? SaleReference,
    ulong? SaleId,
    DateTime? SoldOn,
    bool IsCredit,
    string? HandledBy,
    decimal Refund);

/// <summary>Roll-up totals for the day. Port of <c>DailyReportService::report()</c>'s <c>totals</c> array.</summary>
public sealed record DailyTotals(
    int InvoiceCount,
    decimal Sales,
    decimal Paid,
    int ReturnCount,
    decimal Refunds,
    decimal CashRefunds,
    decimal CreditRefunds,
    decimal NetCash,
    decimal Online,
    int CardCount,
    int LoanGivenCount,
    decimal LoansGiven,
    int LoanPaymentCount,
    decimal LoansRepaid,
    int LoanActivityCount,
    decimal LoansNet,
    decimal Remaining,
    int ExpenseCount,
    decimal Expenses,
    int StockInvoiceCount,
    int StockBatchCount,
    decimal StockCost,
    decimal SoldFromTodayStock,
    decimal StockUnsold);

/// <summary>Full report payload for one day.</summary>
public sealed record DailyReport(
    DateOnly Date,
    DailyTotals Totals,
    IReadOnlyList<SaleOnDateRow> CardInvoices,
    IReadOnlyList<ReturnOnDateRow> Returns,
    IReadOnlyList<LoanActivityRow> LoanActivity,
    IReadOnlyList<StockInvoiceOnDateRow> StockInvoices,
    IReadOnlyList<ExpenseOnDateRow> Expenses);
