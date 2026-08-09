using System.Globalization;

namespace Pharmacy.Core.Suppliers;

/// <summary>
/// Suppliers and their supply/payment ledger. Port of
/// <c>SupplierController</c>'s validation plus <c>SupplierSupplyController</c>
/// and the period-filter logic in <c>SupplierController::show()</c>.
/// </summary>
public sealed class SupplierService(ISupplierRepository suppliers)
{
    private const int NoteMaxLength = 255;

    public Task<IReadOnlyList<SupplierRow>> ListAsync(CancellationToken cancellationToken = default) =>
        suppliers.ListAsync(cancellationToken);

    public Task<SupplierProfile?> ProfileAsync(ulong id, CancellationToken cancellationToken = default) =>
        suppliers.FindAsync(id, cancellationToken);

    /// <summary>
    /// Supplies narrowed to <paramref name="period"/> (relative to
    /// <paramref name="referenceDate"/>), plus the account totals across every
    /// supply regardless of the filter — the same split the web detail screen
    /// shows.
    /// </summary>
    public async Task<(IReadOnlyList<SupplierSupplyRow> Supplies, SupplierTotals Totals)> SuppliesAsync(
        ulong supplierId,
        SupplyPeriod period,
        DateOnly referenceDate,
        CancellationToken cancellationToken = default)
    {
        var all = await suppliers.SuppliesForAsync(supplierId, cancellationToken);

        var totals = new SupplierTotals(
            Money.Round(all.Sum(s => s.TotalAmount)),
            Money.Round(all.Sum(s => s.PaidAmount)),
            Money.Round(all.Sum(s => s.RemainingAmount)));

        var filtered = all.Where(s => InPeriod(s.SuppliedAt, period, referenceDate)).ToList();

        return (filtered, totals);
    }

    private static bool InPeriod(DateOnly? suppliedAt, SupplyPeriod period, DateOnly reference)
    {
        if (suppliedAt is not { } date)
        {
            return period == SupplyPeriod.All;
        }

        return period switch
        {
            SupplyPeriod.Day => date == reference,
            SupplyPeriod.Week => InSameWeek(date, reference),
            SupplyPeriod.Month => date.Year == reference.Year && date.Month == reference.Month,
            _ => true,
        };
    }

    /// <summary>Monday-start, inclusive — twin of Carbon's startOfWeek()/endOfWeek().</summary>
    private static bool InSameWeek(DateOnly date, DateOnly reference)
    {
        var offset = ((int)reference.DayOfWeek + 6) % 7;
        var monday = reference.AddDays(-offset);
        var sunday = monday.AddDays(6);

        return date >= monday && date <= sunday;
    }

    public async Task<SaveResult> CreateAsync(SupplierInput input, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            return SaveResult.Invalid("name", "The name field is required.");
        }

        await suppliers.CreateAsync(input, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(ulong id, SupplierInput input, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            return SaveResult.Invalid("name", "The name field is required.");
        }

        await suppliers.UpdateAsync(id, input, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Refuses when the supplier still has supply records — the same guard <c>destroy()</c> enforces.</summary>
    public async Task<SaveResult> DeleteAsync(ulong id, string name, CancellationToken cancellationToken = default)
    {
        if (await suppliers.HasSuppliesAsync(id, cancellationToken))
        {
            return SaveResult.Invalid("supplier", $"Cannot delete supplier {name}: it has supply records.");
        }

        await suppliers.DeleteAsync(id, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> AddSupplyAsync(ulong supplierId, SupplyInput input, CancellationToken cancellationToken = default)
    {
        if (input.TotalAmount < 0)
        {
            return SaveResult.Invalid("total_amount", "The total amount field must be at least 0.");
        }

        if (input.PaidAmount < 0)
        {
            return SaveResult.Invalid("paid_amount", "The paid amount field must be at least 0.");
        }

        await suppliers.AddSupplyAsync(supplierId, input, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary><c>amount</c> mirrors <c>StoreSupplierSupplyPayment</c>'s <c>min:0.01|max:remaining_amount</c>.</summary>
    public async Task<SaveResult> RecordSupplyPaymentAsync(
        ulong supplyId,
        decimal amount,
        DateOnly? paidAt,
        string? note,
        CancellationToken cancellationToken = default)
    {
        if (amount < 0.01m)
        {
            return SaveResult.Invalid("amount", "The amount field must be at least 0.01.");
        }

        var remaining = await suppliers.RemainingAmountAsync(supplyId, cancellationToken);

        if (amount > remaining)
        {
            return SaveResult.Invalid(
                "amount",
                "The amount field must not be greater than "
                + remaining.ToString("0.##", CultureInfo.InvariantCulture)
                + ".");
        }

        if (note is { Length: > NoteMaxLength })
        {
            return SaveResult.Invalid("note", $"The note field must not be greater than {NoteMaxLength} characters.");
        }

        await suppliers.RecordSupplyPaymentAsync(supplyId, Money.Round(amount), paidAt, note, cancellationToken);

        return SaveResult.Ok();
    }

    public Task DeleteSupplyAsync(ulong supplyId, CancellationToken cancellationToken = default) =>
        suppliers.DeleteSupplyAsync(supplyId, cancellationToken);
}
