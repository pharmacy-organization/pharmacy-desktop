using System.Globalization;

namespace Pharmacy.Core.Customers;

/// <summary>
/// The credit-customer ledger. Port of <c>CustomerService::detail()</c> and
/// <c>recordPayment()</c>, plus the listing read behind
/// <c>CustomerController::index()</c>.
/// </summary>
public sealed class CustomerService(ICustomerRepository customers)
{
    /// <summary><c>amount</c> is <c>required|numeric|min:0.01</c> on the web form request.</summary>
    private const decimal MinimumPayment = 0.01m;

    /// <summary><c>note</c> is <c>nullable|string|max:255</c>.</summary>
    private const int NoteMaxLength = 255;

    public Task<IReadOnlyList<CustomerRow>> ListAsync(CancellationToken cancellationToken = default) =>
        customers.ListAsync(cancellationToken);

    /// <summary>Name/phone type-ahead for the till's customer picker. Empty for a blank/whitespace term.</summary>
    public Task<IReadOnlyList<CustomerLookup>> SearchAsync(string term, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(term)
            ? Task.FromResult<IReadOnlyList<CustomerLookup>>([])
            : customers.SearchAsync(term.Trim(), cancellationToken: cancellationToken);

    /// <summary>Repeat-order picker's customer list, optionally narrowed by a search term.</summary>
    public Task<IReadOnlyList<CustomerRegular>> RegularsAsync(string? term = null, CancellationToken cancellationToken = default) =>
        customers.RegularsAsync(string.IsNullOrWhiteSpace(term) ? null : term.Trim(), cancellationToken: cancellationToken);

    /// <summary>
    /// Everything the detail screen needs: profile, account totals, the order
    /// and payment lists (narrowed to <paramref name="month"/> when one is
    /// picked), and the month-by-month breakdown.
    ///
    /// The whole history is read and then bucketed in memory rather than
    /// re-queried per month — the same shape as the web service, and the right
    /// one here too: a credit customer's history is bounded, and the monthly
    /// table needs every month anyway.
    /// </summary>
    /// <param name="month">A <c>Y-m</c> key. Anything not in the customer's
    /// activity is ignored, so a stale selection falls back to all-time.</param>
    public async Task<CustomerDetail?> DetailAsync(
        ulong customerId,
        string? month = null,
        CancellationToken cancellationToken = default)
    {
        var customer = await customers.FindAsync(customerId, cancellationToken);

        if (customer is null)
        {
            return null;
        }

        var allSales = await customers.SalesForAsync(customerId, cancellationToken);
        var allPayments = await customers.PaymentsForAsync(customerId, cancellationToken);

        var keys = MonthKeys(allSales, allPayments);
        var selected = month is not null && keys.Contains(month) ? month : null;

        var sales = selected is null
            ? allSales
            : allSales.Where(s => s.MonthKey == selected).ToList();

        var payments = selected is null
            ? allPayments
            : allPayments.Where(p => p.MonthKey == selected).ToList();

        MonthSummary? summary = null;

        if (selected is not null)
        {
            var billed = Money.Round(sales.Sum(s => s.Total));
            var paid = Money.Round(payments.Sum(p => p.Amount));

            summary = new MonthSummary(
                Months.LongLabel(selected),
                billed,
                paid,
                Money.Round(billed - paid),
                sales.Count);
        }

        return new CustomerDetail(
            customer,
            sales,
            payments,
            Monthly(allSales, allPayments),
            keys.Select(k => new MonthOption(k, Months.ShortLabel(k))).ToList(),
            selected,
            summary);
    }

    /// <summary>
    /// Records a dues payment. The two rules are
    /// <c>StoreCustomerPaymentRequest</c>'s; the messages are Laravel's own for
    /// those rules, so a cashier reads the same thing on either client.
    /// </summary>
    public async Task<SaveResult> RecordPaymentAsync(
        ulong customerId,
        decimal amount,
        string? note,
        ulong userId,
        CancellationToken cancellationToken = default)
    {
        if (amount < MinimumPayment)
        {
            return SaveResult.Invalid(
                "amount",
                "The amount field must be at least "
                + MinimumPayment.ToString("0.##", CultureInfo.InvariantCulture)
                + ".");
        }

        if (note is { Length: > NoteMaxLength })
        {
            return SaveResult.Invalid(
                "note",
                $"The note field must not be greater than {NoteMaxLength} characters.");
        }

        await customers.RecordPaymentAsync(
            customerId,
            Money.Round(amount),
            note,
            userId,
            cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Distinct activity months (<c>Y-m</c>), newest first.</summary>
    private static List<string> MonthKeys(
        IReadOnlyList<CustomerSaleRow> sales,
        IReadOnlyList<CustomerPaymentRow> payments) =>
        sales.Select(s => s.MonthKey)
            .Concat(payments.Select(p => p.MonthKey))
            .Where(k => k.Length > 0)
            .Distinct(StringComparer.Ordinal)
            // A Y-m key sorts chronologically as text, which is why it is the
            // key rather than a formatted label.
            .OrderByDescending(k => k, StringComparer.Ordinal)
            .ToList();

    /// <summary>Month-by-month billed vs. paid, newest month first.</summary>
    private static List<MonthlyRow> Monthly(
        IReadOnlyList<CustomerSaleRow> sales,
        IReadOnlyList<CustomerPaymentRow> payments)
    {
        var billed = sales
            .Where(s => s.MonthKey.Length > 0)
            .GroupBy(s => s.MonthKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => Money.Round(g.Sum(s => s.Total)), StringComparer.Ordinal);

        var paid = payments
            .Where(p => p.MonthKey.Length > 0)
            .GroupBy(p => p.MonthKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => Money.Round(g.Sum(p => p.Amount)), StringComparer.Ordinal);

        return billed.Keys
            .Concat(paid.Keys)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(k => k, StringComparer.Ordinal)
            .Select(k => new MonthlyRow(
                Months.ShortLabel(k),
                billed.GetValueOrDefault(k),
                paid.GetValueOrDefault(k)))
            .ToList();
    }
}
