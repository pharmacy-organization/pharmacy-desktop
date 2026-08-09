namespace Pharmacy.Core.Loans;

public interface ILoanRepository
{
    Task<IReadOnlyList<BorrowerRow>> ListAsync(CancellationToken cancellationToken = default);

    Task<LoanTotals> TotalsAsync(CancellationToken cancellationToken = default);

    Task<BorrowerDetail?> DetailAsync(ulong borrowerId, CancellationToken cancellationToken = default);

    /// <summary>Finds a borrower by exact name + phone, or creates one, then logs the loan. Returns the borrower id.</summary>
    Task<ulong> LendAsync(LendMoneyInput input, ulong staffUserId, CancellationToken cancellationToken = default);

    /// <summary>Logs another loan against a borrower already on file.</summary>
    Task AddLoanAsync(ulong borrowerId, AddLoanInput input, ulong staffUserId, CancellationToken cancellationToken = default);

    Task<decimal> PaidOnAsync(ulong loanId, CancellationToken cancellationToken = default);

    Task<decimal> LoanAmountAsync(ulong loanId, CancellationToken cancellationToken = default);

    Task RecordPaymentAsync(ulong loanId, decimal amount, string? note, ulong staffUserId, CancellationToken cancellationToken = default);

    Task<bool> IsBorrowerDeletableAsync(ulong borrowerId, CancellationToken cancellationToken = default);

    Task<bool> IsLoanDeletableAsync(ulong loanId, CancellationToken cancellationToken = default);

    Task DeleteLoanAsync(ulong loanId, CancellationToken cancellationToken = default);

    Task DeleteBorrowerAsync(ulong borrowerId, CancellationToken cancellationToken = default);
}
