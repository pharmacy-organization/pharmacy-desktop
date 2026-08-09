using Pharmacy.Core.Auth;
using Pharmacy.Core.Financials;

namespace Pharmacy.Core.Expenses;

/// <summary>
/// Port of <c>App\Services\ExpenseService</c> plus the validation
/// <c>StoreExpenseRequest</c>/<c>UpdateExpenseRequest</c> do around it.
/// </summary>
public sealed class ExpenseService(IExpenseRepository expenses)
{
    private const int TitleMaxLength = 255;
    private const int NoteMaxLength = 1000;

    public Task<IReadOnlyList<ExpenseRow>> ListAsync(ReportRange range, CancellationToken cancellationToken = default) =>
        expenses.BetweenAsync(range.From, range.To, cancellationToken);

    /// <summary>Headline figures for the selected range.</summary>
    public async Task<ExpenseSummary> SummaryAsync(ReportRange range, CancellationToken cancellationToken = default)
    {
        var rows = await expenses.BetweenAsync(range.From, range.To, cancellationToken);
        var total = Money.Round(rows.Sum(r => r.Amount));
        var count = rows.Count;

        return new ExpenseSummary(total, count, count > 0 ? Money.Round(total / count) : 0m);
    }

    public async Task<SaveResult> RecordAsync(ExpenseInput input, AuthenticatedUser actor, CancellationToken cancellationToken = default)
    {
        var errors = Validate(input);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        await expenses.CreateAsync(Trimmed(input), actor.Id, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(ulong id, ExpenseInput input, CancellationToken cancellationToken = default)
    {
        var errors = Validate(input);

        if (errors.Count > 0)
        {
            return SaveResult.Invalid(errors);
        }

        await expenses.UpdateAsync(id, Trimmed(input), cancellationToken);

        return SaveResult.Ok();
    }

    public Task DeleteAsync(ulong id, CancellationToken cancellationToken = default) =>
        expenses.DeleteAsync(id, cancellationToken);

    /// <summary>Port of the two Form Requests' shared rules.</summary>
    private static Dictionary<string, string> Validate(ExpenseInput input)
    {
        var errors = new Dictionary<string, string>();
        var title = input.Title?.Trim() ?? string.Empty;

        if (title.Length == 0)
        {
            errors["title"] = "The title field is required.";
        }
        else if (title.Length > TitleMaxLength)
        {
            errors["title"] = $"The title field must not be greater than {TitleMaxLength} characters.";
        }

        if (input.Amount < 0)
        {
            errors["amount"] = "The amount field must be at least 0.";
        }

        if (input.Note is { Length: > NoteMaxLength })
        {
            errors["note"] = $"The note field must not be greater than {NoteMaxLength} characters.";
        }

        if (input.SpentOn > DateOnly.FromDateTime(DateTime.Now))
        {
            errors["spent_on"] = "The spent on field must be a date before or equal to today.";
        }

        return errors;
    }

    private static ExpenseInput Trimmed(ExpenseInput input) => input with
    {
        Title = input.Title.Trim(),
        Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
    };
}
