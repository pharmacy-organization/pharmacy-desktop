using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Notifications;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One listing row, wrapped for display.</summary>
public sealed partial class NotificationListItem(NotificationItem item) : ObservableObject
{
    public NotificationItem Item { get; private set; } = item;

    public Guid Id => Item.Id;

    public string Title => Item.Title;

    public string Message => Item.Message;

    public string WhenText => Humanize(Item.CreatedAt);

    public bool IsUnread => !Item.IsRead;

    public bool HasTarget => Item.HasTarget;

    /// <summary>Re-wraps after a mark-read so the bound row updates without a full reload.</summary>
    public void MarkRead()
    {
        Item = Item with { IsRead = true };
        OnPropertyChanged(nameof(IsUnread));
    }

    private static string Humanize(DateTime at)
    {
        var span = DateTime.Now - at;

        if (span < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (span < TimeSpan.FromHours(1))
        {
            var minutes = (int)span.TotalMinutes;
            return $"{minutes} minute{(minutes == 1 ? "" : "s")} ago";
        }

        if (span < TimeSpan.FromDays(1))
        {
            var hours = (int)span.TotalHours;
            return $"{hours} hour{(hours == 1 ? "" : "s")} ago";
        }

        if (span < TimeSpan.FromDays(30))
        {
            var days = (int)span.TotalDays;
            return $"{days} day{(days == 1 ? "" : "s")} ago";
        }

        return at.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// The notifications inbox. Port of <c>dashboard/notifications/index.blade.php</c>
/// plus the topbar bell (which the desktop shell wires straight to this page —
/// see <c>ShellViewModel</c> — rather than porting the web's separate preview
/// dropdown).
/// </summary>
public sealed partial class NotificationsViewModel : ListingViewModel<NotificationListItem>
{
    private readonly NotificationService _notifications;
    private readonly ulong _userId;

    public NotificationsViewModel(NotificationService notifications, UserSession session)
    {
        _notifications = notifications;
        _userId = session.Current.Id;

        SortColumn = "when";
        SortDescending = true;

        _ = LoadAsync();
    }

    /// <summary>Lets the shell move to the screen a notification points at (inventory, customers, …).</summary>
    public event Action<string>? NavigationRequested;

    /// <summary>Raised after any read-state change, so the shell can refresh the topbar badge.</summary>
    public event Action? UnreadChanged;

    public bool HasUnread => All.Any(r => r.IsUnread);

    protected override string LoadErrorPrefix => "Could not load notifications.";

    protected override async Task<IReadOnlyList<NotificationListItem>> FetchAsync(CancellationToken cancellationToken)
    {
        var items = await _notifications.ListAsync(_userId, cancellationToken);

        return items.Select(i => new NotificationListItem(i)).ToList();
    }

    protected override bool Matches(NotificationListItem item, string needle) =>
        item.Title.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
        item.Message.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<NotificationListItem> Sort(
        IEnumerable<NotificationListItem> items, string column, bool descending) =>
        descending
            ? items.OrderByDescending(i => i.Item.CreatedAt)
            : items.OrderBy(i => i.Item.CreatedAt);

    /// <summary>Marks one notification read, then — for alerts with a target screen — navigates there.</summary>
    [RelayCommand]
    private async Task OpenAsync(NotificationListItem item)
    {
        if (item.IsUnread)
        {
            await MarkReadInternalAsync(item);
        }

        var key = item.Item.Type switch
        {
            NotificationTypes.LowStock => "inventory",
            NotificationTypes.CustomerDues => "customers",
            _ => null,
        };

        if (key is not null)
        {
            NavigationRequested?.Invoke(key);
        }
    }

    [RelayCommand]
    private async Task MarkAllReadAsync()
    {
        try
        {
            await _notifications.MarkAllReadAsync(_userId, Closing);

            foreach (var item in All)
            {
                item.MarkRead();
            }

            OnPropertyChanged(nameof(HasUnread));
            UnreadChanged?.Invoke();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not mark notifications read. {ex.Message}";
        }
    }

    private async Task MarkReadInternalAsync(NotificationListItem item)
    {
        try
        {
            await _notifications.MarkReadAsync(item.Id, _userId, Closing);
            item.MarkRead();
            OnPropertyChanged(nameof(HasUnread));
            UnreadChanged?.Invoke();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not mark the notification read. {ex.Message}";
        }
    }
}
