using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Expenses;

/// <summary>One expense register row. Port of the columns <c>ExpenseController::index()</c> maps for its DataTable.</summary>
public sealed record ExpenseRow(
    ulong Id,
    string Title,
    ExpenseCategory Category,
    decimal Amount,
    string? Note,
    DateOnly SpentOn,
    string RecordedBy);

/// <summary>Headline figures for a range. Port of <c>ExpenseService::summary()</c>.</summary>
public sealed record ExpenseSummary(decimal Total, int Count, decimal Average);

/// <summary>Create/update payload.</summary>
public sealed record ExpenseInput(string Title, ExpenseCategory Category, decimal Amount, string? Note, DateOnly SpentOn);
