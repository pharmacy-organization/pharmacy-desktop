namespace Pharmacy.Core.Customers;

/// <summary>
/// Data access for the credit-customer ledger — port of the parts of
/// <c>CustomerRepository</c> the back-office screens use.
///
/// The POS-side reads (<c>search</c>, <c>regulars</c>, <c>firstOrCreate</c>)
/// are absent, not overlooked: they belong to the till screen, which is not
/// ported yet.
/// </summary>
public interface ICustomerRepository
{
    /// <summary>Every credit customer with their billed / paid / order totals.</summary>
    Task<IReadOnlyList<CustomerRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>One customer with the same totals, or null if they are gone.</summary>
    Task<CustomerRow?> FindAsync(ulong customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The customer's whole order history, newest first. Unfiltered: the month
    /// filter is applied over this in the service, exactly as the web app
    /// filters the loaded collection rather than re-querying.
    /// </summary>
    Task<IReadOnlyList<CustomerSaleRow>> SalesForAsync(
        ulong customerId,
        CancellationToken cancellationToken = default);

    /// <summary>The customer's whole payment history, newest paid_at first.</summary>
    Task<IReadOnlyList<CustomerPaymentRow>> PaymentsForAsync(
        ulong customerId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a dues payment against the customer's balance. Not tied to a
    /// sale — <c>sale_id</c> is null, which is what marks it a later collection
    /// rather than money taken at checkout.
    /// </summary>
    Task RecordPaymentAsync(
        ulong customerId,
        decimal amount,
        string? note,
        ulong userId,
        CancellationToken cancellationToken = default);
}
