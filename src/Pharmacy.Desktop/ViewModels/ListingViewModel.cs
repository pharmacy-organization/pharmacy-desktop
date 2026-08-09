using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One numbered button in the pager. Rebuilt from scratch on every projection,
/// so it carries its selected state as a plain value rather than raising
/// change notifications.
/// </summary>
/// <param name="Number">The 1-based page number shown on the button.</param>
public sealed record PageLink(int Number, bool IsCurrent);

/// <summary>
/// Shared behaviour for the admin listing screens — the desktop stand-in for
/// the web app's server-side DataTables.
///
/// On the web every keystroke and page click is an AJAX round-trip, because
/// DataTables is built that way. These are lookup tables of tens to a few
/// hundred rows, so here the set is fetched once and searched, sorted and paged
/// in memory. Behaviour matches what the DataTable does: a global filter across
/// the searchable columns, click-to-sort headers that toggle direction, and ten
/// rows a page with a "Showing x to y of z" line.
///
/// A screen supplies the three things that differ — how to fetch, what counts
/// as a search hit, and how each sortable column orders.
/// </summary>
public abstract partial class ListingViewModel<T> : ViewModelBase, IDisposable
{
    /// <summary>DataTables' default page length.</summary>
    protected const int PageSize = 10;

    private readonly CancellationTokenSource _closing = new();

    /// <summary>Cancelled when the shell navigates away; pass it to every query.</summary>
    protected CancellationToken Closing => _closing.Token;

    /// <summary>The full fetched set, before search/sort/paging.</summary>
    protected IReadOnlyList<T> All { get; private set; } = [];

    /// <summary>How many numbered buttons the pager shows before it starts sliding.</summary>
    private const int PagerWindow = 7;

    /// <summary>The rows on the current page.</summary>
    public ObservableCollection<T> Rows { get; } = [];

    /// <summary>
    /// The numbered page buttons. DataTables renders a window of these with
    /// first/last ellipsis links; this is the same window, minus the ellipsis —
    /// Previous and Next already walk past the edges.
    /// </summary>
    public ObservableCollection<PageLink> Pages { get; } = [];

    /// <summary>Hidden when everything fits on one page, as DataTables does.</summary>
    public bool ShowPager => PageCount > 1;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Twin of the web app's <c>session('status')</c> flash after a write.</summary>
    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public bool HasStatus => StatusMessage is not null;

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));

    /// <summary>Twin of <c>session('error')</c> — a refused write or an unreachable DB.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    // ── search / sort / page ──────────────────────────────────

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    partial void OnSearchTextChanged(string value)
    {
        Page = 0;
        Project();
    }

    /// <summary>Key of the column currently sorted on; the screen defines the keys.</summary>
    [ObservableProperty]
    public partial string SortColumn { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool SortDescending { get; set; }

    [ObservableProperty]
    public partial int Page { get; set; }

    [ObservableProperty]
    public partial int MatchCount { get; set; }

    public int PageCount => Math.Max(1, (MatchCount + PageSize - 1) / PageSize);

    public bool CanGoPrevious => Page > 0;

    public bool CanGoNext => Page < PageCount - 1;

    public bool IsEmpty => MatchCount == 0;

    /// <summary>DataTables' "Showing x to y of z entries" line.</summary>
    public string PageSummary => MatchCount == 0
        ? "Nothing to show"
        : $"Showing {(Page * PageSize) + 1} to {Math.Min((Page + 1) * PageSize, MatchCount)} of {MatchCount}";

    /// <summary>The ▲/▼ marker for a header, blank unless the table is sorted on it.</summary>
    protected string SortGlyph(string column) =>
        SortColumn != column ? string.Empty : SortDescending ? "▼" : "▲";

    // ── what a screen supplies ────────────────────────────────

    /// <summary>Reads the whole set. Called on first show and after every write.</summary>
    protected abstract Task<IReadOnlyList<T>> FetchAsync(CancellationToken cancellationToken);

    /// <summary>Whether a row matches the global filter. <paramref name="needle"/> is never empty.</summary>
    protected abstract bool Matches(T item, string needle);

    /// <summary>Orders the matched rows for the given column key.</summary>
    protected abstract IEnumerable<T> Sort(IEnumerable<T> items, string column, bool descending);

    /// <summary>
    /// Raise the change notifications for the screen's per-header sort glyphs.
    /// The base cannot know their names, so each screen names its own.
    /// </summary>
    protected virtual void OnSortChanged()
    {
    }

    /// <summary>What the load failure banner says. Screens name their own noun.</summary>
    protected abstract string LoadErrorPrefix { get; }

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    protected async Task LoadAsync()
    {
        IsLoading = true;

        try
        {
            All = await FetchAsync(Closing);
            ErrorMessage = null;
            Project();
        }
        catch (OperationCanceledException)
        {
            // Navigated away mid-request; nothing to report.
        }
        catch (Exception ex)
        {
            ErrorMessage = $"{LoadErrorPrefix} {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void SortBy(string column)
    {
        if (SortColumn == column)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = false;
        }

        OnSortChanged();

        Page = 0;
        Project();
    }

    [RelayCommand]
    private void PreviousPage()
    {
        if (CanGoPrevious)
        {
            Page--;
            Project();
        }
    }

    [RelayCommand]
    private void NextPage()
    {
        if (CanGoNext)
        {
            Page++;
            Project();
        }
    }

    /// <summary>Jumps straight to a numbered page. <paramref name="number"/> is 1-based.</summary>
    [RelayCommand]
    private void GoToPage(int number)
    {
        var target = number - 1;

        if (target == Page || target < 0 || target > PageCount - 1)
        {
            return;
        }

        Page = target;
        Project();
    }

    /// <summary>
    /// Applies search, sort and paging to the fetched set. Virtual so a screen
    /// whose chrome depends on the current search — a column that only exists
    /// while one is running, say — can raise its own notifications here.
    /// </summary>
    protected virtual void Project()
    {
        var needle = SearchText.Trim();

        var matches = needle.Length == 0
            ? All.ToList()
            : All.Where(item => Matches(item, needle)).ToList();

        MatchCount = matches.Count;

        // A delete or a tightened search can leave the cursor past the end.
        if (Page > PageCount - 1)
        {
            Page = PageCount - 1;
        }

        Rows.Clear();

        foreach (var item in Sort(matches, SortColumn, SortDescending).Skip(Page * PageSize).Take(PageSize))
        {
            Rows.Add(item);
        }

        BuildPager();

        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(PageSummary));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowPager));
    }

    /// <summary>
    /// Fills <see cref="Pages"/> with a window of at most
    /// <see cref="PagerWindow"/> numbers centred on the current page and
    /// clamped to the ends, so the pager stays a fixed width however many
    /// pages there are.
    /// </summary>
    private void BuildPager()
    {
        Pages.Clear();

        var total = PageCount;
        var first = Math.Max(0, Page - (PagerWindow / 2));
        var last = Math.Min(total - 1, first + PagerWindow - 1);

        // Re-anchor when the window ran off the end, so it keeps its full width
        // on the last pages instead of shrinking.
        first = Math.Max(0, last - PagerWindow + 1);

        for (var i = first; i <= last; i++)
        {
            Pages.Add(new PageLink(i + 1, i == Page));
        }
    }

    public virtual void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
    }
}
