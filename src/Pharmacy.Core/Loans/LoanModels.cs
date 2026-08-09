using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Loans;

/// <summary>One borrower on the listing screen, ledger totals attached.</summary>
public sealed record BorrowerRow(
    ulong Id,
    string Name,
    string? Phone,
    int LoanCount,
    decimal Lent,
    decimal Repaid,
    DateOnly? LastBorrowedOn)
{
    public decimal Outstanding => Money.Round(Lent - Repaid);
}

/// <summary>Headline totals for the borrower's detail panel.</summary>
public sealed record BorrowerSummary(int Loans, decimal Lent, decimal Repaid, decimal Outstanding, int OpenLoans);

/// <summary>One loan against a borrower.</summary>
public sealed record LoanRow(ulong Id, decimal Amount, DateOnly BorrowedOn, DateOnly? DueOn, string? Note, decimal Paid)
{
    public decimal Remaining => Money.Round(Amount - Paid);

    public LoanStatus Status => LoanStatuses.ForLoan(Amount, Paid, DueOn);
}

/// <summary>One repayment, across any of the borrower's loans.</summary>
public sealed record PaymentRow(ulong Id, DateTime PaidAt, decimal Amount, string? Note, string? ReceivedBy);

/// <summary>One month's lent-vs-repaid totals.</summary>
public sealed record MonthlyLoanRow(int Year, int Month, decimal Lent, decimal Repaid);

/// <summary>Everything the borrower detail screen needs.</summary>
public sealed record BorrowerDetail(
    ulong Id,
    string Name,
    string? Phone,
    BorrowerSummary Summary,
    IReadOnlyList<LoanRow> Loans,
    IReadOnlyList<PaymentRow> Payments,
    IReadOnlyList<MonthlyLoanRow> Monthly);

/// <summary>Headline totals for the borrower-listing screen.</summary>
public sealed record LoanTotals(decimal Outstanding, int OpenLoans, int Overdue);

public sealed record LendMoneyInput(string Name, string? Phone, decimal Amount, DateOnly BorrowedOn, DateOnly? DueOn, string? Note);

public sealed record AddLoanInput(decimal Amount, DateOnly BorrowedOn, DateOnly? DueOn, string? Note);

/// <summary>
/// Result of handing money to someone: field errors like <see cref="SaveResult"/>,
/// plus the borrower's id on success — the desktop twin of the web app's
/// redirect into the new/existing borrower's detail page.
/// </summary>
public sealed record LendResult(bool Succeeded, IReadOnlyDictionary<string, string> Errors, ulong? BorrowerId)
{
    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    public static LendResult Ok(ulong borrowerId) => new(true, None, borrowerId);

    public static LendResult Invalid(string field, string message) =>
        new(false, new Dictionary<string, string> { [field] = message }, null);

    public string? this[string field] => Errors.TryGetValue(field, out var message) ? message : null;
}
