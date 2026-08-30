namespace Pharmacy.Core.Customers;

/// <summary>
/// Data access for the credit-customer ledger — port of the parts of
/// <c>CustomerRepository</c> the back-office screens use, plus the till's own
/// type-ahead (<see cref="SearchAsync"/>).
///
/// <c>firstOrCreate</c> is still absent, not overlooked — it belongs to
/// checkout's own customer resolve, which lives in <c>SaleRepository</c>
/// (see below) rather than here.
///
/// Checkout's own customer resolve + checkout-payment logging live in
/// <c>SaleRepository</c> instead of here, deliberately — they have to run
/// inside the same transaction as the sale write (a customer created for a
/// cart that then fails validation must roll back with it), which a separate
/// repository using its own <c>DbContext</c> cannot guarantee.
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

    /// <summary>Name/phone type-ahead for the till's customer picker, newest first.</summary>
    Task<IReadOnlyList<CustomerLookup>> SearchAsync(
        string term,
        int limit = 8,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Customers with at least one completed order, for the till's
    /// repeat-order picker — optionally narrowed by name/phone, newest order
    /// first.
    /// </summary>
    Task<IReadOnlyList<CustomerRegular>> RegularsAsync(
        string? term = null,
        int limit = 25,
        CancellationToken cancellationToken = default);
}
