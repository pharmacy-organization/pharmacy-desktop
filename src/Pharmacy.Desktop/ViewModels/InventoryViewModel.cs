using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Inventory;
using Pharmacy.Desktop.Controls;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One button in the period filter bar, with its selected state.</summary>
public sealed partial class PeriodOption : ObservableObject
{
    public required InventoryPeriod Period { get; init; }

    public required string Label { get; init; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

/// <summary>
/// One row of the movement statement, pre-formatted for the view. The web
/// prints received with a leading "+" and sold with a leading "−", which is
/// signage rather than data — it belongs here, not in the Core record.
/// </summary>
public sealed class MovementRow(MovementMonth month)
{
    public string Month => month.Month;

    public string Opening => month.Opening.ToString("#,0");

    public string Received => "+" + month.Received.ToString("#,0");

    public string Sold => "−" + month.Sold.ToString("#,0");

    public string Returned => "+" + month.Returned.ToString("#,0");

    public string Closing => month.Closing.ToString("#,0");

    public string SalesValue => $"Rs {month.SoldValue:N2}";
}

/// <summary>
/// One row of the per-product rollup, with the remaining-stock badge the web
/// paints in <c>InventoryController::remainingBadge()</c>.
/// </summary>
public sealed class InventoryListItem(InventoryRow row)
{
    /// <summary>The amber band: at or below this (but above zero) is "low".</summary>
    private const int WarnThreshold = 10;

    public InventoryRow Row { get; } = row;

    public string Name => Row.Name;

    public string Category => Row.Category;

    public string PacksIn => Row.PacksIn.ToString("#,0");

    public string Sold => Row.Sold.ToString("#,0");

    public string Remaining => Row.Remaining.ToString("#,0");

    public string StockValue => Row.StockValue.ToString("N2");

    /// <summary>Red at zero, amber when low, green otherwise — the .b-* tag classes.</summary>
    public bool IsOut => Row.Remaining == 0;

    public bool IsWarn => Row.Remaining > 0 && Row.Remaining <= WarnThreshold;

    public bool IsOk => Row.Remaining > WarnThreshold;
}

/// <summary>
/// The inventory report. Port of
/// <c>dashboard/inventory/index.blade.php</c> — the period filter, the eight
/// headline cards, the twelve-month movement chart and statement, and the
/// per-product rollup table.
///
/// The web page reloads at a new URL when the period changes; here changing it
/// re-runs the queries in place.
/// </summary>
public sealed partial class InventoryViewModel : ListingViewModel<InventoryListItem>
{
    /// <summary>
    /// Chart.js dataset colours from the Blade template. Deliberately not theme
    /// tokens — they are the chart's own colours on the web too, and changing
    /// them here alone would make the two reports disagree at a glance.
    /// </summary>
    private static readonly Color ReceivedColor = Color.Parse("#0ea5e9");
    private static readonly Color SoldColor = Color.Parse("#f59e0b");

    private readonly InventoryService _inventory;

    public InventoryViewModel(InventoryService inventory)
    {
        _inventory = inventory;

        Periods = new ObservableCollection<PeriodOption>(
            InventoryPeriods.All.Select(p => new PeriodOption
            {
                Period = p,
                Label = p.Label(),
                IsActive = p == InventoryPeriod.All,
            }));

        // The web table opens on sold ascending.
        SortColumn = "sold";

        _ = LoadAsync();
    }

    protected override string LoadErrorPrefix => "Could not load the inventory report.";

    /// <summary>The window the whole report is scoped to; All is the default.</summary>
    public InventoryPeriod Period { get; private set; } = InventoryPeriod.All;

    public ObservableCollection<PeriodOption> Periods { get; }

    public string NameSortGlyph => SortGlyph("name");

    public string CategorySortGlyph => SortGlyph("category");

    public string PacksInSortGlyph => SortGlyph("packs_in");

    public string RemainingSortGlyph => SortGlyph("remaining");

    public string SoldSortGlyph => SortGlyph("sold");

    public string ValueSortGlyph => SortGlyph("value");

    // ── headline cards ────────────────────────────────────────

    [ObservableProperty]
    public partial string StockInLabel { get; set; } = "Total Stock In";

    [ObservableProperty]
    public partial string StockInValue { get; set; } = "0";

    [ObservableProperty]
    public partial string StockInSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RemainingValue { get; set; } = "0";

    [ObservableProperty]
    public partial string SoldLabel { get; set; } = "Sold";

    [ObservableProperty]
    public partial string SoldValue { get; set; } = "0";

    [ObservableProperty]
    public partial string SoldSub { get; set; } = "Packs dispensed";

    [ObservableProperty]
    public partial string StockValueText { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string RetailValueText { get; set; } = "Retail Rs 0.00";

    // ── comparison cards ──────────────────────────────────────

    [ObservableProperty]
    public partial string ReceivedCardLabel { get; set; } = "Received · This Month";

    [ObservableProperty]
    public partial string ReceivedCardValue { get; set; } = "0";

    [ObservableProperty]
    public partial string ReceivedCardSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceivedDelta { get; set; } = "+0.0%";

    [ObservableProperty]
    public partial bool ReceivedDeltaUp { get; set; } = true;

    [ObservableProperty]
    public partial string SoldCardLabel { get; set; } = "Sold · This Month";

    [ObservableProperty]
    public partial string SoldCardValue { get; set; } = "0";

    [ObservableProperty]
    public partial string SoldCardSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SoldDelta { get; set; } = "+0.0%";

    [ObservableProperty]
    public partial bool SoldDeltaUp { get; set; } = true;

    [ObservableProperty]
    public partial string OutOfStockValue { get; set; } = "0";

    [ObservableProperty]
    public partial bool HasOutOfStock { get; set; }

    [ObservableProperty]
    public partial string LowStockValue { get; set; } = "0";

    [ObservableProperty]
    public partial bool HasLowStock { get; set; }

    [ObservableProperty]
    public partial string LowStockSub { get; set; } = "≤ 10 packs remaining";

    // ── chart and statement ───────────────────────────────────

    [ObservableProperty]
    public partial IReadOnlyList<ChartSeries> MovementSeries { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> MovementLabels { get; set; } = [];

    /// <summary>The statement, newest month first — the web reverses the series for it.</summary>
    public ObservableCollection<MovementRow> Movement { get; } = [];

    /// <summary>Sub-line under the rollup table, which changes with the period.</summary>
    [ObservableProperty]
    public partial string RollupSub { get; set; } = "In, remaining, sold and value per product.";

    // ── listing hooks ─────────────────────────────────────────

    protected override async Task<IReadOnlyList<InventoryListItem>> FetchAsync(
        CancellationToken cancellationToken)
    {
        // The whole report reloads with the table: every figure on the page is
        // scoped to the same period, so they are fetched together and can never
        // be seen disagreeing.
        await LoadHeadlineAsync(cancellationToken);

        var rows = await _inventory.RollupAsync(Period, cancellationToken);

        return rows.Select(r => new InventoryListItem(r)).ToList();
    }

    /// <summary>The web table marks only the product and category columns searchable.</summary>
    protected override bool Matches(InventoryListItem item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.Category.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<InventoryListItem> Sort(
        IEnumerable<InventoryListItem> items,
        string column,
        bool descending) => column switch
        {
            "category" => Text(items, i => i.Category, descending),
            "packs_in" => Number(items, i => i.Row.PacksIn, descending),
            "remaining" => Number(items, i => i.Row.Remaining, descending),
            "sold" => Number(items, i => i.Row.Sold, descending),
            "value" => Number(items, i => i.Row.StockValue, descending),
            _ => Text(items, i => i.Name, descending),
        };

    private static IEnumerable<InventoryListItem> Text(
        IEnumerable<InventoryListItem> items,
        Func<InventoryListItem, string> key,
        bool descending) => descending
        ? items.OrderByDescending(key, StringComparer.OrdinalIgnoreCase)
        : items.OrderBy(key, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<InventoryListItem> Number<TKey>(
        IEnumerable<InventoryListItem> items,
        Func<InventoryListItem, TKey> key,
        bool descending) => descending
        ? items.OrderByDescending(key)
        : items.OrderBy(key);

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(CategorySortGlyph));
        OnPropertyChanged(nameof(PacksInSortGlyph));
        OnPropertyChanged(nameof(RemainingSortGlyph));
        OnPropertyChanged(nameof(SoldSortGlyph));
        OnPropertyChanged(nameof(ValueSortGlyph));
    }

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private async Task SelectPeriodAsync(PeriodOption option)
    {
        if (option.Period == Period)
        {
            return;
        }

        Period = option.Period;

        foreach (var item in Periods)
        {
            item.IsActive = item.Period == Period;
        }

        Page = 0;
        await LoadAsync();
    }

    /// <summary>Fills the cards, the chart and the statement for the current period.</summary>
    private async Task LoadHeadlineAsync(CancellationToken cancellationToken)
    {
        var summary = await _inventory.SummaryAsync(Period, cancellationToken);
        var comparison = await _inventory.PeriodComparisonAsync(Period, cancellationToken);
        var movement = await _inventory.MonthlyMovementAsync(cancellationToken);

        var label = Period.Label();

        StockInLabel = summary.Periodable ? $"Stock In · {label}" : "Total Stock In";
        StockInValue = summary.PacksIn.ToString("#,0");
        StockInSub = summary.Periodable ? "pieces received" : $"{summary.Products:#,0} products";

        RemainingValue = summary.Remaining.ToString("#,0");

        SoldLabel = summary.Periodable ? $"Sold · {label}" : "Sold";
        SoldValue = summary.Sold.ToString("#,0");
        SoldSub = summary.Periodable ? "pieces dispensed" : "Packs dispensed";

        StockValueText = $"Rs {summary.StockValue:N2}";
        RetailValueText = $"Retail Rs {summary.RetailValue:N2}";

        // The comparison cards fall back to month semantics for the all-time
        // view, which is what the Blade template labels them with.
        var currentLabel = Period == InventoryPeriod.All ? "This Month" : label;
        var previousLabel = Period == InventoryPeriod.All ? "last month" : "previous";

        ReceivedCardLabel = $"Received · {currentLabel}";
        ReceivedCardValue = comparison.In.Pieces.ToString("#,0");
        ReceivedCardSub = $"Rs {comparison.In.Value:N2} · {previousLabel} {comparison.In.Previous:#,0}";
        ReceivedDelta = comparison.In.Delta.Label;
        ReceivedDeltaUp = comparison.In.Delta.Up;

        SoldCardLabel = $"Sold · {currentLabel}";
        SoldCardValue = comparison.Sold.Pieces.ToString("#,0");
        SoldCardSub = $"Rs {comparison.Sold.Value:N2} · {previousLabel} {comparison.Sold.Previous:#,0}";
        SoldDelta = comparison.Sold.Delta.Label;
        SoldDeltaUp = comparison.Sold.Delta.Up;

        OutOfStockValue = summary.Out.ToString("#,0");
        HasOutOfStock = summary.Out > 0;
        LowStockValue = summary.Low.ToString("#,0");
        HasLowStock = summary.Low > 0;
        LowStockSub = $"≤ {summary.LowThreshold} packs remaining";

        RollupSub = summary.Periodable
            ? $"Received and sold (pieces) in the {label.ToLowerInvariant()} period; remaining and value are live."
            : "In, remaining, sold and value per product.";

        MovementLabels = movement.Select(m => m.Month).ToList();

        // Whole new lists rather than in-place edits: the chart observes the
        // property, not the collection.
        MovementSeries =
        [
            new ChartSeries
            {
                Label = "Received",
                Color = ReceivedColor,
                Values = movement.Select(m => (double)m.Received).ToList(),
            },
            new ChartSeries
            {
                Label = "Sold",
                Color = SoldColor,
                Values = movement.Select(m => (double)m.Sold).ToList(),
            },
        ];

        Movement.Clear();

        // The statement lists newest first; the chart runs oldest to newest.
        foreach (var month in movement.Reverse())
        {
            Movement.Add(new MovementRow(month));
        }
    }
}
