namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\LoanActivityType</c> — a row in the
/// day's combined loan ledger: money handed out, or money collected back.
/// </summary>
public enum LoanActivityType
{
    Given,
    Repayment,
}

public static class LoanActivityTypes
{
    public static string Label(this LoanActivityType type) => type switch
    {
        LoanActivityType.Given => "Loan given",
        LoanActivityType.Repayment => "Repayment",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>Theme.Tables.axaml <c>Border.tag</c> class suffix — see <see cref="Pharmacy.Core.Enums.LoanStatuses.TagClass"/>.</summary>
    public static string TagClass(this LoanActivityType type) => type switch
    {
        LoanActivityType.Given => "exp-expired",
        LoanActivityType.Repayment => "done",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };
}
