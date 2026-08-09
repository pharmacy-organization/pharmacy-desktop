namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\LoanStatus</c> — repayment state of a
/// loan, derived from what has been paid back against the amount lent (and
/// whether the due date has passed).
/// </summary>
public enum LoanStatus
{
    Unpaid,
    Partial,
    Paid,
    Overdue,
}

public static class LoanStatuses
{
    /// <summary>Resolve a loan's state from its amount, repayments and due date.</summary>
    public static LoanStatus ForLoan(decimal amount, decimal paid, DateOnly? dueOn = null)
    {
        if (Math.Round(paid, 2) >= Math.Round(amount, 2))
        {
            return LoanStatus.Paid;
        }

        if (dueOn is { } due && due < DateOnly.FromDateTime(DateTime.Now))
        {
            return LoanStatus.Overdue;
        }

        return paid > 0 ? LoanStatus.Partial : LoanStatus.Unpaid;
    }

    public static string Label(this LoanStatus status) => status switch
    {
        LoanStatus.Unpaid => "Unpaid",
        LoanStatus.Partial => "Partly paid",
        LoanStatus.Paid => "Paid",
        LoanStatus.Overdue => "Overdue",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>
    /// Theme.Tables.axaml <c>Border.tag</c> class suffix. All four reuse an
    /// existing variant — the web's inline hex for each happens to match one
    /// already on this side exactly (see <c>ExpiryStatuses.TagClass</c> for
    /// the same coincidence with expiry status).
    /// </summary>
    public static string TagClass(this LoanStatus status) => status switch
    {
        LoanStatus.Unpaid => "exp-unset",
        LoanStatus.Partial => "hold",
        LoanStatus.Paid => "done",
        LoanStatus.Overdue => "exp-expired",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
