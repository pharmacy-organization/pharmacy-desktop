using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Stock;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// The stock-invoices screen. Port of
/// <c>dashboard/stock-invoices/index.blade.php</c> and its <c>show</c> page.
///
/// The web app navigates to a separate URL for the detail; here the same page
/// swaps between the list and the detail, with a Back link — a desktop shell
/// has no second URL to go to, and a modal is the wrong shape for a full table.
///
/// Read-only itself — invoices are created by the Add-quantities builder,
/// reached here via a button, same as on the web.
/// </summary>
public sealed partial class StockInvoicesViewModel : ListingViewModel<StockInvoiceRow>
{
    private readonly StockInvoiceService _invoices;

    public StockInvoicesViewModel(StockInvoiceService invoices)
    {
        _invoices = invoices;

        // The web table opens newest first.
        SortColumn = "created";
        SortDescending = true;

        _ = LoadAsync();
    }

    /// <summary>Lets the screen ask the shell to move elsewhere — the Add-quantities builder.</summary>
    public event Action<string>? NavigationRequested;

    [RelayCommand]
    private void OpenAddQuantities() => NavigationRequested?.Invoke("stock-quantities");

    protected override string LoadErrorPrefix => "Could not load stock invoices.";

    public string NameSortGlyph => SortGlyph("name");

    public string ProductsSortGlyph => SortGlyph("products");

    public string CreatedSortGlyph => SortGlyph("created");

    // ── detail view ───────────────────────────────────────────

    /// <summary>The batches under the open invoice; empty while the list is showing.</summary>
    public ObservableCollection<StockInvoiceLine> Lines { get; } = [];

    /// <summary>True while the detail is open, which hides the list.</summary>
    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    [ObservableProperty]
    public partial string DetailTitle { get; set; } = string.Empty;

    /// <summary>The "Created … · N product(s) · Cost total …" strapline.</summary>
    [ObservableProperty]
    public partial string DetailSummary { get; set; } = string.Empty;

    public bool DetailIsEmpty => Lines.Count == 0;

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<StockInvoiceRow>> FetchAsync(CancellationToken cancellationToken) =>
        _invoices.ListAsync(cancellationToken);

    /// <summary>
    /// The web table marks only the name and created_at columns searchable; the
    /// product count is excluded.
    /// </summary>
    protected override bool Matches(StockInvoiceRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.CreatedDisplay.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<StockInvoiceRow> Sort(
        IEnumerable<StockInvoiceRow> items,
        string column,
        bool descending) => column switch
        {
            "products" => descending
                ? items.OrderByDescending(i => i.ProductCount)
                : items.OrderBy(i => i.ProductCount),
            "created" => descending
                ? items.OrderByDescending(i => i.CreatedAt)
                : items.OrderBy(i => i.CreatedAt),
            _ => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(ProductsSortGlyph));
        OnPropertyChanged(nameof(CreatedSortGlyph));
    }

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private async Task ViewAsync(StockInvoiceRow item)
    {
        try
        {
            var detail = await _invoices.DetailAsync(item.Id, Closing);

            if (detail is null)
            {
                ErrorMessage = $"Invoice {item.Name} no longer exists.";
                await LoadAsync();
                return;
            }

            Lines.Clear();

            foreach (var line in detail.Lines)
            {
                Lines.Add(line);
            }

            DetailTitle = detail.Invoice.Name;

            // Same strapline the show page prints under the heading.
            DetailSummary =
                $"Created {detail.Invoice.CreatedDisplay} · {detail.Lines.Count} product(s) "
                + $"· Cost total Rs {detail.CostTotal:N2}";

            OnPropertyChanged(nameof(DetailIsEmpty));
            IsDetailOpen = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open invoice {item.Name}. {ex.Message}";
        }
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        Lines.Clear();
        OnPropertyChanged(nameof(DetailIsEmpty));
    }
}
