using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Expenses;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>Port of <c>App\Repositories\ExpenseRepository</c>.</summary>
public sealed class ExpenseRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IExpenseRepository
{
    public async Task<IReadOnlyList<ExpenseRow>> BetweenAsync(
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var fromDate = DateOnly.FromDateTime(from);
        var toDate = DateOnly.FromDateTime(to);

        return await db.Expenses
            .AsNoTracking()
            .Include(e => e.User)
            .Where(e => e.SpentOn >= fromDate && e.SpentOn < toDate)
            .OrderByDescending(e => e.SpentOn)
            .ThenByDescending(e => e.Id)
            .Select(e => new ExpenseRow(
                e.Id,
                e.Title,
                ExpenseCategories.Parse(e.Category),
                e.Amount,
                e.Note,
                e.SpentOn,
                e.User != null ? e.User.Name : "—"))
            .ToListAsync(cancellationToken);
    }

    public async Task<ulong> CreateAsync(ExpenseInput input, ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        var expense = new Expense
        {
            UserId = userId,
            Title = input.Title,
            Category = input.Category.Value(),
            Amount = input.Amount,
            Note = input.Note,
            SpentOn = input.SpentOn,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Expenses.Add(expense);
        await db.SaveChangesAsync(cancellationToken);

        return expense.Id;
    }

    public async Task UpdateAsync(ulong id, ExpenseInput input, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Expenses
            .Where(e => e.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(e => e.Title, input.Title)
                    .SetProperty(e => e.Category, input.Category.Value())
                    .SetProperty(e => e.Amount, input.Amount)
                    .SetProperty(e => e.Note, input.Note)
                    .SetProperty(e => e.SpentOn, input.SpentOn)
                    .SetProperty(e => e.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task DeleteAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Expenses.Where(e => e.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
