namespace Pharmacy.Core.Notifications;

/// <summary>
/// Port of <c>App\Services\NotificationService</c> — the inbox reads plus the
/// two alert generators that don't touch a filesystem.
///
/// Not ported: <c>notifyMonthlyReport</c> / <c>MonthlyReportService</c>. The
/// web writes the CSV to <c>storage_path('app/private')</c> on the server's
/// own disk; a desktop till on a different machine has no path to that file,
/// same reason product-image upload is not ported (see <c>ProductsViewModel</c>).
/// Monthly-report rows written by the web still show up in the inbox here —
/// title and message only, no download.
///
/// Not ported either: the web's <c>runDue</c> cache-marker gate that limits a
/// generator to once per day. That gate is a request-count optimisation, not
/// a correctness guard — <see cref="NotifyLowStockAsync"/> and
/// <see cref="NotifyCustomerDuesAsync"/> are already idempotent via the
/// unread-alert dedupe below, so calling them on every desktop poll is safe;
/// it just costs an extra query once the first alert is unread.
/// </summary>
public sealed class NotificationService(INotificationRepository repository)
{
    private const int DefaultLowStockThreshold = 5;

    public Task<IReadOnlyList<NotificationItem>> ListAsync(
        ulong userId, CancellationToken cancellationToken = default) =>
        repository.ListAsync(userId, cancellationToken);

    public Task<int> UnreadCountAsync(ulong userId, CancellationToken cancellationToken = default) =>
        repository.UnreadCountAsync(userId, cancellationToken);

    public Task MarkReadAsync(Guid notificationId, ulong userId, CancellationToken cancellationToken = default) =>
        repository.MarkReadAsync(notificationId, userId, cancellationToken);

    public Task MarkAllReadAsync(ulong userId, CancellationToken cancellationToken = default) =>
        repository.MarkAllReadAsync(userId, cancellationToken);

    /// <summary>Runs both generators. Called on startup and on a background timer; safe to call as often as wanted.</summary>
    public async Task RunDueAsync(CancellationToken cancellationToken = default)
    {
        await NotifyLowStockAsync(DefaultLowStockThreshold, cancellationToken);
        await NotifyCustomerDuesAsync(cancellationToken);
    }

    /// <summary>Alerts recipients about products under their reorder level. Returns how many new alerts went out.</summary>
    public async Task<int> NotifyLowStockAsync(
        int threshold = DefaultLowStockThreshold, CancellationToken cancellationToken = default)
    {
        var recipients = await repository.RecipientUserIdsAsync(cancellationToken);

        if (recipients.Count == 0)
        {
            return 0;
        }

        var count = 0;

        foreach (var product in await repository.LowStockProductsAsync(threshold, cancellationToken))
        {
            var value = product.ProductId.ToString();

            if (await repository.HasUnreadAsync(NotificationTypes.LowStock, "product_id", value, cancellationToken))
            {
                continue;
            }

            await repository.InsertAsync(
                recipients,
                NotificationTypes.LowStock,
                "Low stock",
                $"{product.ProductName} is down to {product.Remaining} pack(s) in stock.",
                new Dictionary<string, object?> { ["product_id"] = product.ProductId },
                cancellationToken);

            count++;
        }

        return count;
    }

    /// <summary>Alerts recipients about credit customers who owe money and haven't paid in over a month.</summary>
    public async Task<int> NotifyCustomerDuesAsync(CancellationToken cancellationToken = default)
    {
        var recipients = await repository.RecipientUserIdsAsync(cancellationToken);

        if (recipients.Count == 0)
        {
            return 0;
        }

        var since = DateTime.Now.AddMonths(-1);
        var count = 0;

        foreach (var customer in await repository.StaleDuesCustomersAsync(since, cancellationToken))
        {
            var value = customer.CustomerId.ToString();

            if (await repository.HasUnreadAsync(NotificationTypes.CustomerDues, "customer_id", value, cancellationToken))
            {
                continue;
            }

            await repository.InsertAsync(
                recipients,
                NotificationTypes.CustomerDues,
                "Overdue customer payment",
                $"{customer.CustomerName} owes {customer.Outstanding:N2} and has not paid in over a month.",
                new Dictionary<string, object?> { ["customer_id"] = customer.CustomerId },
                cancellationToken);

            count++;
        }

        return count;
    }
}
