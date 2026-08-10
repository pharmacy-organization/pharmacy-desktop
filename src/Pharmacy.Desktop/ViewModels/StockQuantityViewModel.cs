using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Catalog;
using Pharmacy.Core.Stock;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One product picked into the side panel. Port of <c>product-quantities.js</c>'s
/// per-line state — cost is tracked against a pre-tax base so re-applying the
/// panel-wide tax rate always re-taxes from the original price rather than
/// stacking; selling price is never taxed and has no such base.
/// </summary>
public sealed partial class StockQuantityLine : ObservableObject
{
    private readonly Action _changed;
    private decimal _baseCost;
    private decimal _taxRate;
    private bool _recalculating;

    public StockQuantityLine(StockQuantityProductOption product, Action changed)
    {
        _changed = changed;
        ProductId = product.Id;
        Name = product.Name;
        UppKnown = product.UnitsPerPack is > 1;
        AllowsLooseSale = product.AllowsLooseSale;
        _baseCost = product.CostPrice;
        Cost = product.CostPrice;
        Sell = product.SellingPrice;
        Quantity = 1;
        UnitsPerPack = UppKnown ? product.UnitsPerPack : null;
    }

    public ulong ProductId { get; }

    public string Name { get; }

    /// <summary>Fixed at the moment the product was picked — whether it already had an established pack size.</summary>
    public bool UppKnown { get; }

    public bool AllowsLooseSale { get; }

    public string MetaText => UppKnown
        ? $"{UnitsPerPack} per pack"
        : AllowsLooseSale ? "Sold loose" : "No pack size set";

    /// <summary>Typing a pack size for a product that never had one will switch loose selling on for it.</summary>
    public bool EnablesLooseHint => !UppKnown && !AllowsLooseSale && UnitsPerPack is > 1;

    [ObservableProperty]
    public partial int Quantity { get; set; }

    partial void OnQuantityChanged(int value)
    {
        if (value < 1)
        {
            Quantity = 1;

            return;
        }

        Raise();
    }

    [ObservableProperty]
    public partial decimal Cost { get; set; }

    partial void OnCostChanged(decimal value)
    {
        if (!_recalculating)
        {
            _baseCost = value;
        }

        Raise();
    }

    [ObservableProperty]
    public partial decimal Sell { get; set; }

    partial void OnSellChanged(decimal value) => Raise();

    /// <summary>Blank leaves the product's established pack size in place at save.</summary>
    [ObservableProperty]
    public partial int? UnitsPerPack { get; set; }

    partial void OnUnitsPerPackChanged(int? value)
    {
        OnPropertyChanged(nameof(MetaText));
        OnPropertyChanged(nameof(EnablesLooseHint));
        _changed();
    }

    [ObservableProperty]
    public partial bool DiscountVisible { get; set; }

    /// <summary>Optional supplier discount %, baked into <see cref="Cost"/> — not all products have one.</summary>
    [ObservableProperty]
    public partial decimal? DiscountPercent { get; set; }

    partial void OnDiscountPercentChanged(decimal? value)
    {
        RecalcCost();
        Raise();
    }

    [RelayCommand]
    private void ShowDiscount() => DiscountVisible = true;

    /// <summary>Cost = pre-tax base × tax factor × (1 − supplier discount %); tax stays in, discount comes off the cost side only.</summary>
    public void ApplyTax(decimal rate)
    {
        _taxRate = rate;
        RecalcCost();
        Raise();
    }

    private void RecalcCost()
    {
        var factor = 1 + (_taxRate / 100m);
        var discount = 1 - ((DiscountPercent ?? 0m) / 100m);

        _recalculating = true;
        Cost = Math.Round(_baseCost * factor * discount, 2, MidpointRounding.AwayFromZero);
        _recalculating = false;
    }

    private void Raise()
    {
        OnPropertyChanged(nameof(LineTotal));
        OnPropertyChanged(nameof(LineTotalDisplay));
        _changed();
    }

    public decimal LineTotal => Math.Round(Quantity * Cost, 2, MidpointRounding.AwayFromZero);

    public string LineTotalDisplay => "Rs " + LineTotal.ToString("N2", CultureInfo.InvariantCulture);

    public StockQuantityLineInput ToInput() => new(
        ProductId,
        Quantity,
        Cost,
        Sell,
        _taxRate,
        DiscountPercent ?? 0m,
        UnitsPerPack is > 0 ? UnitsPerPack : null);
}

/// <summary>
/// The Add-quantities builder: pick products from the catalogue, set
/// quantity and prices in the side panel, then append a stock batch to each
/// in one go. Port of <c>dashboard/products/quantities.blade.php</c> /
/// <c>product-quantities.js</c>, reached from a button on the Products and
/// Stock Invoices screens rather than the sidebar — same as on the web.
///
/// Not ported: the web's localStorage draft recovery (a closed browser tab
/// can lose the panel; a desktop process does not) and its Enter-key field
/// walking — both are web-page conveniences, not part of the domain rule.
/// </summary>
public sealed partial class StockQuantityViewModel : ViewModelBase
{
    private readonly StockQuantityService _stock;
    private readonly CompanyService _companies;
    private string _idempotencyKey = Guid.NewGuid().ToString("N");
    private int _searchSeq;
    private bool _companiesLoaded;

    public StockQuantityViewModel(StockQuantityService stock, CompanyService companies, UserSession session)
    {
        _stock = stock;
        _companies = companies;

        CanUse = session.Current.Can("products.quantities");

        _ = InitialiseAsync();
    }

    public bool CanUse { get; }

    /// <summary>Lets the screen ask the shell to move elsewhere — back to Products once saved.</summary>
    public event Action<string>? NavigationRequested;

    public ObservableCollection<LookupOption> CompanyOptions { get; } = [new LookupOption(null, "All companies")];

    [ObservableProperty]
    public partial LookupOption? Company { get; set; }

    partial void OnCompanyChanged(LookupOption? value) => _ = RunSearchAsync();

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    partial void OnSearchTextChanged(string value) => _ = RunSearchAsync();

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public bool HasStatus => StatusMessage is not null;

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));

    public ObservableCollection<StockQuantityProductOption> Products { get; } = [];

    public ObservableCollection<StockQuantityLine> Lines { get; } = [];

    public bool LinesEmpty => Lines.Count == 0;

    [ObservableProperty]
    public partial int LineCount { get; set; }

    [ObservableProperty]
    public partial decimal Total { get; set; }

    public string TotalDisplay => "Rs " + Total.ToString("N2", CultureInfo.InvariantCulture);

    [ObservableProperty]
    public partial string InvoiceName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool TaxInputVisible { get; set; }

    [ObservableProperty]
    public partial decimal? TaxRate { get; set; }

    private async Task InitialiseAsync()
    {
        if (!_companiesLoaded)
        {
            try
            {
                foreach (var company in await _companies.ListAsync())
                {
                    CompanyOptions.Add(new LookupOption(company.Id, company.Name));
                }

                _companiesLoaded = true;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Could not load companies. {ex.Message}";
            }
        }

        await RunSearchAsync();
    }

    private async Task RunSearchAsync()
    {
        var seq = ++_searchSeq;
        IsSearching = true;

        try
        {
            var products = await _stock.SearchAsync(SearchText.Trim(), Company?.Id);

            if (seq != _searchSeq)
            {
                return;
            }

            Products.Clear();

            foreach (var product in products)
            {
                Products.Add(product);
            }

            ErrorMessage = null;
        }
        catch (Exception ex)
        {
            if (seq == _searchSeq)
            {
                ErrorMessage = $"Could not load products. {ex.Message}";
            }
        }
        finally
        {
            if (seq == _searchSeq)
            {
                IsSearching = false;
            }
        }
    }

    [RelayCommand]
    private void Pick(StockQuantityProductOption product)
    {
        if (Lines.Any(l => l.ProductId == product.Id))
        {
            return;
        }

        var line = new StockQuantityLine(product, RecomputeTotals);

        if (TaxRate is { } rate)
        {
            line.ApplyTax(rate);
        }

        Lines.Add(line);
        RecomputeTotals();
    }

    [RelayCommand]
    private void RemoveLine(StockQuantityLine line)
    {
        Lines.Remove(line);
        RecomputeTotals();
    }

    [RelayCommand]
    private void ClearAll()
    {
        Lines.Clear();
        RecomputeTotals();
    }

    private void RecomputeTotals()
    {
        LineCount = Lines.Count;
        Total = Math.Round(Lines.Sum(l => l.LineTotal), 2, MidpointRounding.AwayFromZero);
        OnPropertyChanged(nameof(TotalDisplay));
        OnPropertyChanged(nameof(LinesEmpty));
    }

    [RelayCommand]
    private void ShowTaxInput() => TaxInputVisible = true;

    /// <summary>
    /// Recomputes every line's cost from its own pre-tax base at the current
    /// rate, so correcting the rate re-taxes from the original price rather
    /// than stacking on top of an already-taxed value.
    /// </summary>
    [RelayCommand]
    private void ApplyTax()
    {
        var rate = TaxRate ?? 0m;

        foreach (var line in Lines)
        {
            line.ApplyTax(rate);
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Lines.Count == 0)
        {
            return;
        }

        IsSaving = true;
        ErrorMessage = null;

        try
        {
            var outcome = await _stock.StoreAsync(
                Lines.Select(l => l.ToInput()).ToList(), InvoiceName, _idempotencyKey);

            if (!outcome.Result.Succeeded)
            {
                ErrorMessage = outcome.Result.Message;

                return;
            }

            var data = outcome.Data!;
            _idempotencyKey = Guid.NewGuid().ToString("N");

            Lines.Clear();
            RecomputeTotals();
            InvoiceName = string.Empty;
            TaxRate = null;
            TaxInputVisible = false;

            StatusMessage = data.Duplicate
                ? "These quantities were already stored."
                : BuildSuccessMessage(data);

            NavigationRequested?.Invoke("products");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the quantities. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private static string BuildSuccessMessage(StockQuantityResult data)
    {
        var message = $"{data.Batches} stock batch(es) created.";

        if (data.LooseEnabled.Count > 0)
        {
            message += $" Loose selling enabled for: {string.Join(", ", data.LooseEnabled)}.";
        }

        if (data.UppWarnings.Count > 0)
        {
            message += $" Check units-per-pack for: {string.Join(", ", data.UppWarnings)} — very different from their other batches.";
        }

        return message;
    }
}
