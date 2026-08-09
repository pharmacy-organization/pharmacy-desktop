namespace Pharmacy.Core.Expenses;

/// <summary>
/// Data access for the daily expenses register. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core; the implementation lives in
/// <c>Pharmacy.Data</c>.
/// </summary>
public interface IExpenseRepository
{
    /// <summary>Expenses within the half-open window [from, to), newest first.</summary>
    Task<IReadOnlyList<ExpenseRow>> BetweenAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    Task<ulong> CreateAsync(ExpenseInput input, ulong userId, CancellationToken cancellationToken = default);

    Task UpdateAsync(ulong id, ExpenseInput input, CancellationToken cancellationToken = default);

    Task DeleteAsync(ulong id, CancellationToken cancellationToken = default);
}
