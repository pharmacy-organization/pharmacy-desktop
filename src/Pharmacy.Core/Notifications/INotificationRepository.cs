namespace Pharmacy.Core.Notifications;

public interface INotificationRepository
{
    /// <summary>A user's notifications, newest first. Port of <c>NotificationController::index</c> (unpaginated here — the desktop listing screens fetch-once-and-page in memory).</summary>
    Task<IReadOnlyList<NotificationItem>> ListAsync(ulong userId, CancellationToken cancellationToken = default);

    Task<int> UnreadCountAsync(ulong userId, CancellationToken cancellationToken = default);

    /// <summary>Marks one notification read; no-ops if it does not belong to <paramref name="userId"/> or is already gone.</summary>
    Task MarkReadAsync(Guid notificationId, ulong userId, CancellationToken cancellationToken = default);

    Task MarkAllReadAsync(ulong userId, CancellationToken cancellationToken = default);

    /// <summary>Who receives system alerts — super admins, port of <c>NotificationRepository::recipients</c>.</summary>
    Task<IReadOnlyList<ulong>> RecipientUserIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether any user already has an unread alert of <paramref name="type"/> referencing
    /// <paramref name="key"/> = <paramref name="value"/> — scans across all recipients, matching
    /// the web's dedupe query, so a desktop run and a web run never double-alert the same thing.
    /// </summary>
    Task<bool> HasUnreadAsync(string type, string key, string value, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LowStockCandidate>> LowStockProductsAsync(int threshold, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomerDuesCandidate>> StaleDuesCustomersAsync(DateTime since, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes one notification row per recipient, with the given semantic <paramref name="type"/>
    /// folded into <c>data</c> alongside <paramref name="title"/>/<paramref name="message"/> and
    /// whatever reference id the caller adds.
    /// </summary>
    Task InsertAsync(
        IReadOnlyList<ulong> recipientUserIds,
        string type,
        string title,
        string message,
        IReadOnlyDictionary<string, object?> extraData,
        CancellationToken cancellationToken = default);
}
