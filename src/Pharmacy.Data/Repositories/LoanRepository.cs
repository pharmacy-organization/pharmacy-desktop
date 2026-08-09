using Microsoft.EntityFrameworkCore;
using Pharmacy.Core;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Loans;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>Port of <c>App\Repositories\LoanRepository</c>.</summary>
public sealed class LoanRepository(IDbContextFactory<PharmacyDbContext> contextFactory) : ILoanRepository
{
    public async Task<IReadOnlyList<BorrowerRow>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Borrowers
            .AsNoTracking()
            .Where(b => b.DeletedAt == null)
            .Select(b => new
            {
                b.Id,
                b.Name,
                b.Phone,
                LoanCount = b.Loans.Count,
                Lent = b.Loans.Sum(l => (decimal?)l.Amount) ?? 0m,
                Repaid = b.Loans.SelectMany(l => l.LoanPayments).Sum(p => (decimal?)p.Amount) ?? 0m,
                LastBorrowedOn = b.Loans.Max(l => (DateOnly?)l.BorrowedOn),
            })
            .OrderBy(b => b.Name)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new BorrowerRow(r.Id, r.Name, r.Phone, r.LoanCount, r.Lent, r.Repaid, r.LastBorrowedOn))
            .ToList();
    }

    public async Task<LoanTotals> TotalsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var loans = await db.Loans
            .AsNoTracking()
            .Select(l => new
            {
                l.Amount,
                l.DueOn,
                Paid = l.LoanPayments.Sum(p => (decimal?)p.Amount) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        var open = loans.Where(l => Money.Round(l.Amount - l.Paid) > 0).ToList();
        var outstanding = Money.Round(open.Sum(l => l.Amount - l.Paid));
        var overdue = open.Count(l => LoanStatuses.ForLoan(l.Amount, l.Paid, l.DueOn) == LoanStatus.Overdue);

        return new LoanTotals(outstanding, open.Count, overdue);
    }

    public async Task<BorrowerDetail?> DetailAsync(ulong borrowerId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var borrower = await db.Borrowers
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == borrowerId && b.DeletedAt == null, cancellationToken);

        if (borrower is null)
        {
            return null;
        }

        var loans = await db.Loans
            .AsNoTracking()
            .Where(l => l.BorrowerId == borrowerId)
            .Select(l => new
            {
                l.Id,
                l.Amount,
                l.BorrowedOn,
                l.DueOn,
                l.Note,
                Paid = l.LoanPayments.Sum(p => (decimal?)p.Amount) ?? 0m,
            })
            .OrderByDescending(l => l.BorrowedOn)
            .ThenByDescending(l => l.Id)
            .ToListAsync(cancellationToken);

        var loanRows = loans
            .Select(l => new LoanRow(l.Id, l.Amount, l.BorrowedOn, l.DueOn, l.Note, l.Paid))
            .ToList();

        var payments = await db.LoanPayments
            .AsNoTracking()
            .Include(p => p.User)
            .Where(p => p.Loan.BorrowerId == borrowerId)
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(cancellationToken);

        var paymentRows = payments
            .Select(p => new PaymentRow(p.Id, p.PaidAt, p.Amount, p.Note, p.User?.Name))
            .ToList();

        var lent = loanRows.Sum(l => l.Amount);
        var repaid = paymentRows.Sum(p => p.Amount);

        var summary = new BorrowerSummary(
            loanRows.Count,
            lent,
            repaid,
            Money.Round(lent - repaid),
            loanRows.Count(l => l.Remaining > 0));

        var monthly = Monthly(loans.Select(l => (l.BorrowedOn, l.Amount)), payments.Select(p => (DateOnly.FromDateTime(p.PaidAt), p.Amount)));

        return new BorrowerDetail(borrower.Id, borrower.Name, borrower.Phone, summary, loanRows, paymentRows, monthly);
    }

    /// <summary>Month-by-month lent vs. repaid, newest month first.</summary>
    private static IReadOnlyList<MonthlyLoanRow> Monthly(
        IEnumerable<(DateOnly Date, decimal Amount)> lent,
        IEnumerable<(DateOnly Date, decimal Amount)> repaid)
    {
        var lentByMonth = lent
            .GroupBy(x => (x.Date.Year, x.Date.Month))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        var repaidByMonth = repaid
            .GroupBy(x => (x.Date.Year, x.Date.Month))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        return lentByMonth.Keys
            .Concat(repaidByMonth.Keys)
            .Distinct()
            .OrderByDescending(k => k.Year).ThenByDescending(k => k.Month)
            .Select(k => new MonthlyLoanRow(
                k.Year,
                k.Month,
                lentByMonth.GetValueOrDefault(k),
                repaidByMonth.GetValueOrDefault(k)))
            .ToList();
    }

    public Task<ulong> LendAsync(LendMoneyInput input, ulong staffUserId, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var borrower = await db.Borrowers.FirstOrDefaultAsync(
                    b => b.DeletedAt == null && b.Name == input.Name && b.Phone == input.Phone,
                    token);

                var now = DateTime.Now;

                if (borrower is null)
                {
                    borrower = new Borrower
                    {
                        Name = input.Name,
                        Phone = input.Phone,
                        CreatedAt = now,
                        UpdatedAt = now,
                    };
                    db.Borrowers.Add(borrower);
                    await db.SaveChangesAsync(token);
                }

                db.Loans.Add(new Loan
                {
                    BorrowerId = borrower.Id,
                    UserId = staffUserId,
                    Amount = input.Amount,
                    BorrowedOn = input.BorrowedOn,
                    DueOn = input.DueOn,
                    Note = input.Note,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
                await db.SaveChangesAsync(token);

                return borrower.Id;
            },
            cancellationToken);

    public async Task AddLoanAsync(
        ulong borrowerId,
        AddLoanInput input,
        ulong staffUserId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.Now;

        db.Loans.Add(new Loan
        {
            BorrowerId = borrowerId,
            UserId = staffUserId,
            Amount = input.Amount,
            BorrowedOn = input.BorrowedOn,
            DueOn = input.DueOn,
            Note = input.Note,
            CreatedAt = now,
            UpdatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<decimal> PaidOnAsync(ulong loanId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.LoanPayments
            .AsNoTracking()
            .Where(p => p.LoanId == loanId)
            .SumAsync(p => p.Amount, cancellationToken);
    }

    public async Task<decimal> LoanAmountAsync(ulong loanId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Loans
            .AsNoTracking()
            .Where(l => l.Id == loanId)
            .Select(l => l.Amount)
            .SingleAsync(cancellationToken);
    }

    public async Task RecordPaymentAsync(
        ulong loanId,
        decimal amount,
        string? note,
        ulong staffUserId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.Now;

        db.LoanPayments.Add(new LoanPayment
        {
            LoanId = loanId,
            UserId = staffUserId,
            Amount = amount,
            Note = note,
            PaidAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> IsBorrowerDeletableAsync(ulong borrowerId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return !await db.Loans.AsNoTracking().AnyAsync(l => l.BorrowerId == borrowerId, cancellationToken);
    }

    public async Task<bool> IsLoanDeletableAsync(ulong loanId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return !await db.LoanPayments.AsNoTracking().AnyAsync(p => p.LoanId == loanId, cancellationToken);
    }

    public async Task DeleteLoanAsync(ulong loanId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Loans.Where(l => l.Id == loanId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task DeleteBorrowerAsync(ulong borrowerId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Borrowers
            .Where(b => b.Id == borrowerId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(b => b.DeletedAt, DateTime.Now)
                    .SetProperty(b => b.UpdatedAt, DateTime.Now),
                cancellationToken);
    }
}
