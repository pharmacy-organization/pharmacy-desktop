using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Notifications;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for the shared <c>notifications</c> table plus the two
/// generators' source queries. Port of <c>NotificationRepository</c>,
/// <c>ProductRepository::lowStock</c> and <c>CustomerRepository::staleDues</c>.
/// </summary>
public sealed class NotificationRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : INotificationRepository
{
    /// <summary>Spatie's morph type for the User model; must match the web app exactly.</summary>
    private const string UserModelType = @"App\Models\User";

    private const string SuperAdminRole = "super_admin";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(
        ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Notifications
            .AsNoTracking()
            .Where(n => n.NotifiableType == UserModelType && n.NotifiableId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync(cancellationToken);

        return rows.Select(ToItem).ToList();
    }

    public async Task<int> UnreadCountAsync(ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Notifications
            .AsNoTracking()
            .Where(n => n.NotifiableType == UserModelType && n.NotifiableId == userId && n.ReadAt == null)
            .CountAsync(cancellationToken);
    }

    public async Task MarkReadAsync(Guid notificationId, ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Notifications
            .Where(n => n.Id == notificationId && n.NotifiableType == UserModelType && n.NotifiableId == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(n => n.ReadAt, DateTime.Now)
                    .SetProperty(n => n.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task MarkAllReadAsync(ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Notifications
            .Where(n => n.NotifiableType == UserModelType && n.NotifiableId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(n => n.ReadAt, DateTime.Now)
                    .SetProperty(n => n.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task<IReadOnlyList<ulong>> RecipientUserIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.ModelHasRoles
            .AsNoTracking()
            .Where(m => m.ModelType == UserModelType && m.Role.Name == SuperAdminRole)
            .Select(m => m.ModelId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasUnreadAsync(
        string type, string key, string value, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // The `data->type`/`data->key` match is a JSON-path filter on the web
        // side; unread rows are few enough here to pull the JSON text and
        // check it in memory rather than reach for MySql.Json().
        var unread = await db.Notifications
            .AsNoTracking()
            .Where(n => n.ReadAt == null)
            .Select(n => n.Data)
            .ToListAsync(cancellationToken);

        foreach (var json in unread)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("type", out var t) && t.GetString() == type &&
                root.TryGetProperty(key, out var v) && ValueMatches(v, value))
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<LowStockCandidate>> LowStockProductsAsync(
        int threshold, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var candidates = await db.Products
            .AsNoTracking()
            .Where(p => p.Quantities.Any())
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.LowStockThreshold,
                RemainingStock = p.Quantities.Sum(q => q.Remaining),
            })
            .ToListAsync(cancellationToken);

        return candidates
            .Where(p => p.RemainingStock < (int)(p.LowStockThreshold ?? (uint)threshold))
            .OrderBy(p => p.RemainingStock)
            .Select(p => new LowStockCandidate(p.Id, p.Name, p.RemainingStock))
            .ToList();
    }

    public async Task<IReadOnlyList<CustomerDuesCandidate>> StaleDuesCustomersAsync(
        DateTime since, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var candidates = await db.Customers
            .AsNoTracking()
            .Where(c => !c.CustomerPayments.Any(p => p.PaidAt >= since))
            .Select(c => new
            {
                c.Id,
                c.Name,
                Billed = c.Sales.Sum(s => (decimal?)s.Total) ?? 0m,
                Paid = c.CustomerPayments.Sum(p => (decimal?)p.Amount) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        return candidates
            .Select(c => new CustomerDuesCandidate(c.Id, c.Name, Math.Round(c.Billed - c.Paid, 2)))
            .Where(c => c.Outstanding > 0)
            .ToList();
    }

    public async Task InsertAsync(
        IReadOnlyList<ulong> recipientUserIds,
        string type,
        string title,
        string message,
        IReadOnlyDictionary<string, object?> extraData,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.Now;

        var payload = new Dictionary<string, object?>(extraData)
        {
            ["type"] = type,
            ["title"] = title,
            ["message"] = message,
        };

        var data = JsonSerializer.Serialize(payload);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        foreach (var userId in recipientUserIds)
        {
            db.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                Type = NotificationClassName(type),
                NotifiableType = UserModelType,
                NotifiableId = userId,
                Data = data,
                ReadAt = null,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Laravel's `notifications.type` column holds the notification *class*
    /// name, not the semantic type in `data`. Stamping the same FQCN the web
    /// app would use keeps a row indistinguishable from one the web wrote.
    /// </summary>
    private static string NotificationClassName(string type) => type switch
    {
        NotificationTypes.LowStock => @"App\Notifications\LowStockNotification",
        NotificationTypes.CustomerDues => @"App\Notifications\CustomerDuesNotification",
        NotificationTypes.MonthlyReport => @"App\Notifications\MonthlyReportNotification",
        _ => @"App\Notifications\" + type,
    };

    private static bool ValueMatches(JsonElement element, string value) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() == value,
        JsonValueKind.Number => element.GetRawText() == value,
        _ => false,
    };

    private static NotificationItem ToItem(Notification n)
    {
        string title = "Notification";
        string message = string.Empty;
        string type = string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(n.Data);
            var root = doc.RootElement;

            if (root.TryGetProperty("title", out var t))
            {
                title = t.GetString() ?? title;
            }

            if (root.TryGetProperty("message", out var m))
            {
                message = m.GetString() ?? message;
            }

            if (root.TryGetProperty("type", out var ty))
            {
                type = ty.GetString() ?? type;
            }
        }
        catch (JsonException)
        {
            // A row this client doesn't understand; show it as a bare, unreadable notification rather than failing the whole list.
        }

        return new NotificationItem(n.Id, type, title, message, n.ReadAt is not null, n.CreatedAt ?? DateTime.Now);
    }
}
