using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Expiry;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One preset status card in the filter bar. Selection is held here rather
/// than on the view model so a card can bind its own <c>is-active</c> class,
/// same pattern as <see cref="OrderPeriodOption"/>.
/// </summary>
public sealed partial class ExpiryStatusOption(ExpiryStatus status, string label) : ObservableObject
{
    public ExpiryStatus Status { get; } = status;

    public string Label { get; } = label;

    [ObservableProperty]
    public partial int Count { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

/// <summary>
/// One listing row plus the inline expiry-date editor the web renders as a
/// small form per row (<c>dashboard/expiry/_actions.blade.php</c>).
/// </summary>
public sealed partial class ExpiryRowItem : ObservableObject
{
    public ExpiryRowItem(ExpiryBatchRow row)
    {
        Row = row;
        EditDate = row.ExpiryDate?.ToDateTime(TimeOnly.MinValue);
    }

    public ExpiryBatchRow Row { get; }

    public ulong Id => Row.Id;

    public string ProductName => Row.ProductName;

    public int Remaining => Row.Remaining;

    public string ExpiryText => Row.ExpiryDate?.ToString("dd MMM yyyy") ?? "Not set";

    public string StatusLabel => Row.Status.Label();

    public bool IsExpired => Row.Status == ExpiryStatus.Expired;

    public bool IsExpiringSoon => Row.Status == ExpiryStatus.ExpiringSoon;

    public bool IsOk => Row.Status == ExpiryStatus.Ok;

    public bool IsUnset => Row.Status == ExpiryStatus.Unset;

    [ObservableProperty]
    public partial DateTime? EditDate { get; set; }

    [ObservableProperty]
    public partial bool IsSaving { get; set; }

    public string SaveLabel => IsSaving ? "Saving…" : "Save";

    partial void OnIsSavingChanged(bool value) => OnPropertyChanged(nameof(SaveLabel));
}

/// <summary>
/// The Expiry Management screen. Port of <c>dashboard/expiry/index.blade.php</c>
/// — every stock batch with its expiry status, four status cards that double
/// as filters, and an inline date editor per row.
///
/// The status counts are a snapshot taken once at load, same as the web:
/// the controller only recomputes them on the full-page GET, not on every
/// DataTables AJAX reload, so setting a date here does not nudge the cards
/// until the screen is reopened.
/// </summary>
public sealed partial class ExpiryViewModel : ListingViewModel<ExpiryRowItem>
{
    private readonly ExpiryService _expiry;
    private ExpiryStatus? _statusFilter;

    public ExpiryViewModel(ExpiryService expiry, UserSession session)
    {
        _expiry = expiry;

        CanManage = session.Current.Can("products.expiry");

        SortColumn = "status";

        StatusOptions =
        [
            new ExpiryStatusOption(ExpiryStatus.Expired, ExpiryStatus.Expired.Label()),
            new ExpiryStatusOption(ExpiryStatus.ExpiringSoon, ExpiryStatus.ExpiringSoon.Label()),
            new ExpiryStatusOption(ExpiryStatus.Ok, ExpiryStatus.Ok.Label()),
            new ExpiryStatusOption(ExpiryStatus.Unset, ExpiryStatus.Unset.Label()),
        ];

        _ = LoadSummaryAsync();
        _ = LoadAsync();
    }

    public bool CanManage { get; }

    public ObservableCollection<ExpiryStatusOption> StatusOptions { get; }

    public bool HasStatusFilter => _statusFilter is not null;

    public string ProductSortGlyph => SortGlyph("product");

    public string RemainingSortGlyph => SortGlyph("remaining");

    public string ExpirySortGlyph => SortGlyph("expiry");

    public string StatusSortGlyph => SortGlyph("status");

    protected override string LoadErrorPrefix => "Could not load expiry batches.";

    private async Task LoadSummaryAsync()
    {
        try
        {
            var summary = await _expiry.SummaryAsync(Closing);

            foreach (var option in StatusOptions)
            {
                option.Count = option.Status switch
                {
                    ExpiryStatus.Expired => summary.Expired,
                    ExpiryStatus.ExpiringSoon => summary.ExpiringSoon,
                    ExpiryStatus.Ok => summary.Ok,
                    ExpiryStatus.Unset => summary.Unset,
                    _ => 0,
                };
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the status summary. {ex.Message}";
        }
    }

    protected override async Task<IReadOnlyList<ExpiryRowItem>> FetchAsync(
        CancellationToken cancellationToken)
    {
        var rows = await _expiry.ListAsync(_statusFilter, cancellationToken);

        return rows.Select(r => new ExpiryRowItem(r)).ToList();
    }

    protected override bool Matches(ExpiryRowItem item, string needle) =>
        item.ProductName.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<ExpiryRowItem> Sort(
        IEnumerable<ExpiryRowItem> items,
        string column,
        bool descending) => column switch
        {
            "product" => descending
                ? items.OrderByDescending(i => i.ProductName, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.ProductName, StringComparer.OrdinalIgnoreCase),
            "remaining" => descending
                ? items.OrderByDescending(i => i.Remaining)
                : items.OrderBy(i => i.Remaining),
            "expiry" => descending
                ? items.OrderByDescending(i => i.Row.ExpiryDate)
                : items.OrderBy(i => i.Row.ExpiryDate),
            _ => descending
                ? items.OrderByDescending(i => i.Row.Status)
                : items.OrderBy(i => i.Row.Status),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(ProductSortGlyph));
        OnPropertyChanged(nameof(RemainingSortGlyph));
        OnPropertyChanged(nameof(ExpirySortGlyph));
        OnPropertyChanged(nameof(StatusSortGlyph));
    }

    // ── status filter ─────────────────────────────────────────

    [RelayCommand]
    private void SelectStatus(ExpiryStatusOption option)
    {
        var turningOn = _statusFilter != option.Status;

        foreach (var item in StatusOptions)
        {
            item.IsActive = turningOn && ReferenceEquals(item, option);
        }

        _statusFilter = turningOn ? option.Status : null;
        OnPropertyChanged(nameof(HasStatusFilter));
        Page = 0;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void ClearStatusFilter()
    {
        foreach (var item in StatusOptions)
        {
            item.IsActive = false;
        }

        _statusFilter = null;
        OnPropertyChanged(nameof(HasStatusFilter));
        Page = 0;
        _ = LoadAsync();
    }

    // ── inline expiry editor ────────────────────────────────────

    private bool CanSaveExpiry(ExpiryRowItem item) => CanManage;

    [RelayCommand(CanExecute = nameof(CanSaveExpiry))]
    private async Task SaveExpiryAsync(ExpiryRowItem item)
    {
        if (item.IsSaving)
        {
            return;
        }

        item.IsSaving = true;

        try
        {
            var date = item.EditDate is { } d ? DateOnly.FromDateTime(d) : (DateOnly?)null;

            await _expiry.SetExpiryAsync(item.Id, date, Closing);
            StatusMessage = "Expiry updated.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not update expiry. {ex.Message}";
        }
        finally
        {
            item.IsSaving = false;
        }
    }
}
