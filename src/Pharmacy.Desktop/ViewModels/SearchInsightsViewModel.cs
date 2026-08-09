using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Searches;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One preset button in the period filter bar.</summary>
public sealed partial class SearchPeriodOption(FinancialPeriod period) : ObservableObject
{
    public FinancialPeriod Period { get; } = period;

    public string Label { get; } = period.Label();

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

/// <summary>One listing row, wrapped for display.</summary>
public sealed class SearchListItem(SearchTermRow row)
{
    public SearchTermRow Row { get; } = row;

    public string Term => Row.Term;

    public string NormalizedTerm => Row.NormalizedTerm;

    public string SearchesText => Row.Searches.ToString(CultureInfo.InvariantCulture);

    public string LastSearchedText => Row.LastSearched.ToString("dd MMM yyyy, hh:mm tt");
}

/// <summary>
/// Search Insights. Port of <c>dashboard/searches/index.blade.php</c> — a
/// period selector, two summary figures, and the grouped list of storefront
/// search terms that returned no products, with a dismiss (purge) action.
/// </summary>
public sealed partial class SearchInsightsViewModel : ListingViewModel<SearchListItem>
{
    private readonly SearchService _searches;

    private FinancialPeriod _period = FinancialPeriods.Default;

    public SearchInsightsViewModel(SearchService searches, UserSession session)
    {
        _searches = searches;

        CanDelete = session.Current.Can("searches.delete");

        PeriodOptions = new ObservableCollection<SearchPeriodOption>(
            FinancialPeriods.All.Select(p => new SearchPeriodOption(p)));

        foreach (var option in PeriodOptions)
        {
            option.IsActive = option.Period == FinancialPeriods.Default;
        }

        SortColumn = "searches";
        SortDescending = true;

        _ = LoadAsync();
    }

    public bool CanDelete { get; }

    public ObservableCollection<SearchPeriodOption> PeriodOptions { get; }

    public string TermSortGlyph => SortGlyph("term");

    public string SearchesSortGlyph => SortGlyph("searches");

    public string LastSearchedSortGlyph => SortGlyph("last_searched");

    protected override string LoadErrorPrefix => "Could not load search insights.";

    [ObservableProperty]
    public partial string TotalText { get; set; } = "0";

    [ObservableProperty]
    public partial string DistinctText { get; set; } = "0";

    [RelayCommand]
    private void SelectPeriod(SearchPeriodOption option)
    {
        foreach (var item in PeriodOptions)
        {
            item.IsActive = ReferenceEquals(item, option);
        }

        _period = option.Period;
        _ = LoadAsync();
    }

    // ── listing hooks ─────────────────────────────────────────

    protected override async Task<IReadOnlyList<SearchListItem>> FetchAsync(CancellationToken cancellationToken)
    {
        var rows = await _searches.ListAsync(_period, cancellationToken);

        TotalText = rows.Sum(r => r.Searches).ToString(CultureInfo.InvariantCulture);
        DistinctText = rows.Count.ToString(CultureInfo.InvariantCulture);

        return rows.Select(r => new SearchListItem(r)).ToList();
    }

    protected override bool Matches(SearchListItem item, string needle) =>
        item.Term.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<SearchListItem> Sort(IEnumerable<SearchListItem> items, string column, bool descending) => column switch
    {
        "term" => descending
            ? items.OrderByDescending(i => i.Term, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Term, StringComparer.OrdinalIgnoreCase),
        "last_searched" => descending
            ? items.OrderByDescending(i => i.Row.LastSearched)
            : items.OrderBy(i => i.Row.LastSearched),
        _ => descending
            ? items.OrderByDescending(i => i.Row.Searches)
            : items.OrderBy(i => i.Row.Searches),
    };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(TermSortGlyph));
        OnPropertyChanged(nameof(SearchesSortGlyph));
        OnPropertyChanged(nameof(LastSearchedSortGlyph));
    }

    // ── delete (purge) confirmation ────────────────────────────

    private SearchListItem? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDelete(SearchListItem item)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Remove \"{item.Term}\" from search insights?";
        IsDeleteOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        _deleteTarget = null;
        IsDeleteOpen = false;
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_deleteTarget is not { } target)
        {
            return;
        }

        IsDeleteOpen = false;

        try
        {
            await _searches.PurgeAsync(target.NormalizedTerm, Closing);
            StatusMessage = "Search removed from insights.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not remove the search. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }
}
