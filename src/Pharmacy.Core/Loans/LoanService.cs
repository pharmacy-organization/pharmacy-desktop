using System.Globalization;

namespace Pharmacy.Core.Loans;

/// <summary>
/// Cash lent to people and the repayments (whole or instalments) that settle
/// it. Money out is a Loan; money back is a LoanPayment. Port of
/// <c>App\Services\LoanService</c>.
/// </summary>
public sealed class LoanService(ILoanRepository repo)
{
    private const int NameMaxLength = 120;
    private const int PhoneMaxLength = 30;
    private const int NoteMaxLength = 255;
    private const decimal AmountMax = 99999999m;

    public Task<IReadOnlyList<BorrowerRow>> ListAsync(CancellationToken cancellationToken = default) =>
        repo.ListAsync(cancellationToken);

    public Task<LoanTotals> TotalsAsync(CancellationToken cancellationToken = default) =>
        repo.TotalsAsync(cancellationToken);

    public Task<BorrowerDetail?> DetailAsync(ulong borrowerId, CancellationToken cancellationToken = default) =>
        repo.DetailAsync(borrowerId, cancellationToken);

    /// <summary>
    /// Hand money to someone: reuses the borrower with the same name + phone
    /// if there is one, otherwise creates them, then logs the loan.
    /// </summary>
    public async Task<LendResult> LendAsync(LendMoneyInput input, ulong staffUserId, CancellationToken cancellationToken = default)
    {
        var name = input.Name.Trim();

        if (name.Length == 0)
        {
            return LendResult.Invalid("name", "The name field is required.");
        }

        if (name.Length > NameMaxLength)
        {
            return LendResult.Invalid("name", $"The name field must not be greater than {NameMaxLength} characters.");
        }

        var phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();

        if (phone is { Length: > PhoneMaxLength })
        {
            return LendResult.Invalid("phone", $"The phone field must not be greater than {PhoneMaxLength} characters.");
        }

        if (AmountError(input.Amount) is { } amountError)
        {
            return LendResult.Invalid("amount", amountError);
        }

        if (input.DueOn is { } due && due < input.BorrowedOn)
        {
            return LendResult.Invalid("due_on", "The due on field must be a date after or equal to borrowed on.");
        }

        if (input.Note is { Length: > NoteMaxLength })
        {
            return LendResult.Invalid("note", $"The note field must not be greater than {NoteMaxLength} characters.");
        }

        var borrowerId = await repo.LendAsync(
            input with { Name = name, Phone = phone, Amount = Money.Round(input.Amount) },
            staffUserId,
            cancellationToken);

        return LendResult.Ok(borrowerId);
    }

    /// <summary>Logs another loan against a borrower already on file.</summary>
    public async Task<SaveResult> AddLoanAsync(
        ulong borrowerId,
        AddLoanInput input,
        ulong staffUserId,
        CancellationToken cancellationToken = default)
    {
        if (AmountError(input.Amount) is { } amountError)
        {
            return SaveResult.Invalid("amount", amountError);
        }

        if (input.DueOn is { } due && due < input.BorrowedOn)
        {
            return SaveResult.Invalid("due_on", "The due on field must be a date after or equal to borrowed on.");
        }

        if (input.Note is { Length: > NoteMaxLength })
        {
            return SaveResult.Invalid("note", $"The note field must not be greater than {NoteMaxLength} characters.");
        }

        await repo.AddLoanAsync(borrowerId, input with { Amount = Money.Round(input.Amount) }, staffUserId, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>
    /// Records a repayment — the whole balance or one instalment. Refuses to
    /// take more than is still owed so the ledger can never go negative.
    /// </summary>
    public async Task<SaveResult> RecordPaymentAsync(
        ulong loanId,
        decimal amount,
        string? note,
        ulong staffUserId,
        CancellationToken cancellationToken = default)
    {
        if (amount < 0.01m)
        {
            return SaveResult.Invalid("amount", "The amount field must be at least 0.01.");
        }

        if (note is { Length: > NoteMaxLength })
        {
            return SaveResult.Invalid("note", $"The note field must not be greater than {NoteMaxLength} characters.");
        }

        var loanAmount = await repo.LoanAmountAsync(loanId, cancellationToken);
        var paid = await repo.PaidOnAsync(loanId, cancellationToken);
        var remaining = Money.Round(loanAmount - paid);

        if (remaining <= 0)
        {
            return SaveResult.Invalid("amount", "This loan is already fully paid.");
        }

        var rounded = Money.Round(amount);

        if (rounded > remaining)
        {
            return SaveResult.Invalid(
                "amount",
                "Amount is more than the Rs " + remaining.ToString("N2", CultureInfo.InvariantCulture) + " still owed on this loan.");
        }

        await repo.RecordPaymentAsync(loanId, rounded, note, staffUserId, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Settles the whole remaining balance of a loan in one go. Null return means it was already fully paid.</summary>
    public async Task<decimal?> SettleAsync(ulong loanId, ulong staffUserId, CancellationToken cancellationToken = default)
    {
        var loanAmount = await repo.LoanAmountAsync(loanId, cancellationToken);
        var paid = await repo.PaidOnAsync(loanId, cancellationToken);
        var remaining = Money.Round(loanAmount - paid);

        if (remaining <= 0)
        {
            return null;
        }

        await repo.RecordPaymentAsync(loanId, remaining, "Paid in full", staffUserId, cancellationToken);

        return remaining;
    }

    public async Task<SaveResult> DeleteLoanAsync(ulong loanId, CancellationToken cancellationToken = default)
    {
        if (!await repo.IsLoanDeletableAsync(loanId, cancellationToken))
        {
            return SaveResult.Invalid("loan", "Cannot delete a loan that already has repayments recorded.");
        }

        await repo.DeleteLoanAsync(loanId, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> DeleteBorrowerAsync(ulong borrowerId, string name, CancellationToken cancellationToken = default)
    {
        if (!await repo.IsBorrowerDeletableAsync(borrowerId, cancellationToken))
        {
            return SaveResult.Invalid("borrower", $"Cannot delete {name}: loans are recorded against them.");
        }

        await repo.DeleteBorrowerAsync(borrowerId, cancellationToken);

        return SaveResult.Ok();
    }

    private static string? AmountError(decimal amount)
    {
        if (amount < 0.01m)
        {
            return "The amount field must be at least 0.01.";
        }

        if (amount > AmountMax)
        {
            return "The amount field must not be greater than " + AmountMax.ToString("0", CultureInfo.InvariantCulture) + ".";
        }

        return null;
    }
}
