using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core;
using Pharmacy.Core.Purchases;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One product added to the invoice being built. Cost/selling are frozen at
/// the moment the card was clicked — the create screen never prompts for
/// them, matching <c>purchase.js</c>'s <c>addFromCard</c>. Only quantity is
/// editable here; cost and selling price are adjusted later on the invoice's
/// edit screen (see <see cref="PurchasesViewModel"/>'s item editor).
/// </summary>
public sealed partial class PurchaseCartLine : ObservableObject
{
    private readonly Action _changed;

    public PurchaseCartLine(PurchaseProductOption product, Action changed)
    {
        _changed = changed;
        ProductId = product.Id;
        Name = product.Name;
        CostPrice = product.CostPrice;
        SellingPrice = product.SellingPrice;
        Quantity = 1;
    }

    public ulong ProductId { get; }

    public string Name { get; }

    public decimal CostPrice { get; }

    public decimal SellingPrice { get; }

    [ObservableProperty]
    public partial int Quantity { get; set; }

    partial void OnQuantityChanged(int value)
    {
        if (value < 1)
        {
            Quantity = 1;

            return;
        }

        OnPropertyChanged(nameof(LineTotal));
        OnPropertyChanged(nameof(LineTotalDisplay));
        _changed();
    }

    public decimal LineTotal => Money.Round(CostPrice * Quantity);

    public string LineTotalDisplay => "Rs " + LineTotal.ToString("N2", CultureInfo.InvariantCulture);
}

/// <summary>
/// Purchase invoices — recording stock bought from a supplier and pushing it
/// into product stock. Port of <c>dashboard/purchases/index.blade.php</c>,
/// its create builder and its edit screen, folded into one page that swaps
/// between three panels (list / builder / detail) the way
/// <see cref="StockInvoicesViewModel"/> swaps between list and detail — a
/// desktop shell has no second URL to navigate to.
///
/// The whole-invoice replace endpoint is not ported; see
/// <see cref="Pharmacy.Core.Purchases.IPurchaseRepository"/> for why.
/// </summary>
public sealed partial class PurchasesViewModel : ListingViewModel<PurchaseInvoiceRow>
{
    private readonly PurchaseService _purchases;
    private readonly ulong _userId;

    public PurchasesViewModel(PurchaseService purchases, UserSession session)
    {
        _purchases = purchases;

        var user = session.Current;
        _userId = user.Id;

        CanCreate = user.Can("purchases.create");
        CanUpdate = user.Can("purchases.update");

        SortColumn = "created";
        SortDescending = true;

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    protected override string LoadErrorPrefix => "Could not load purchase invoices.";

    public string ReferenceSortGlyph => SortGlyph("reference");

    public string SupplierSortGlyph => SortGlyph("supplier");

    public string TotalSortGlyph => SortGlyph("total");

    public string CreatedSortGlyph => SortGlyph("created");

    // ── mode: exactly one of these three panels shows at a time ─

    [ObservableProperty]
    public partial bool IsBuilderOpen { get; set; }

    partial void OnIsBuilderOpenChanged(bool value) => OnPropertyChanged(nameof(IsListOpen));

    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    partial void OnIsDetailOpenChanged(bool value) => OnPropertyChanged(nameof(IsListOpen));

    public bool IsListOpen => !IsBuilderOpen && !IsDetailOpen;

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<PurchaseInvoiceRow>> FetchAsync(CancellationToken cancellationToken) =>
        _purchases.ListAsync(cancellationToken);

    protected override bool Matches(PurchaseInvoiceRow item, string needle) =>
        item.Reference.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.SupplierDisplay.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<PurchaseInvoiceRow> Sort(
        IEnumerable<PurchaseInvoiceRow> items,
        string column,
        bool descending) => column switch
        {
            "supplier" => descending
                ? items.OrderByDescending(i => i.SupplierDisplay, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.SupplierDisplay, StringComparer.OrdinalIgnoreCase),
            "total" => descending
                ? items.OrderByDescending(i => i.Total)
                : items.OrderBy(i => i.Total),
            "created" => descending
                ? items.OrderByDescending(i => i.CreatedAt)
                : items.OrderBy(i => i.CreatedAt),
            _ => descending
                ? items.OrderByDescending(i => i.Reference, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Reference, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(ReferenceSortGlyph));
        OnPropertyChanged(nameof(SupplierSortGlyph));
        OnPropertyChanged(nameof(TotalSortGlyph));
        OnPropertyChanged(nameof(CreatedSortGlyph));
    }

    // ── builder (create) ─────────────────────────────────────────

    public ObservableCollection<LookupOption> BuilderCompanyOptions { get; } =
        [new LookupOption(null, "All companies")];

    public ObservableCollection<LookupOption> BuilderSupplierOptions { get; } =
        [new LookupOption(null, "All suppliers")];

    private bool _builderLookupsLoaded;

    [ObservableProperty]
    public partial LookupOption? BuilderCompany { get; set; }

    partial void OnBuilderCompanyChanged(LookupOption? value) => _ = RunBuilderSearchAsync();

    [ObservableProperty]
    public partial LookupOption? BuilderSupplier { get; set; }

    partial void OnBuilderSupplierChanged(LookupOption? value) => _ = RunBuilderSearchAsync();

    [ObservableProperty]
    public partial string BuilderSearchText { get; set; } = string.Empty;

    partial void OnBuilderSearchTextChanged(string value) => _ = RunBuilderSearchAsync();

    [ObservableProperty]
    public partial bool BuilderZeroStockOnly { get; set; }

    partial void OnBuilderZeroStockOnlyChanged(bool value) => _ = RunBuilderSearchAsync();

    [RelayCommand]
    private void ToggleZeroStock() => BuilderZeroStockOnly = !BuilderZeroStockOnly;

    [ObservableProperty]
    public partial bool BuilderIsLoading { get; set; }

    [ObservableProperty]
    public partial string? BuilderError { get; set; }

    public bool HasBuilderError => BuilderError is not null;

    partial void OnBuilderErrorChanged(string? value) => OnPropertyChanged(nameof(HasBuilderError));

    public ObservableCollection<PurchaseProductOption> BuilderProducts { get; } = [];

    public ObservableCollection<PurchaseCartLine> BuilderCart { get; } = [];

    public bool BuilderCartIsEmpty => BuilderCart.Count == 0;

    [ObservableProperty]
    public partial int BuilderItemCount { get; set; }

    [ObservableProperty]
    public partial decimal BuilderTotal { get; set; }

    public string BuilderTotalDisplay => "Rs " + BuilderTotal.ToString("N2", CultureInfo.InvariantCulture);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveBuilderCommand))]
    public partial bool BuilderIsSaving { get; set; }

    private string _builderIdempotencyKey = Guid.NewGuid().ToString("N");
    private int _builderSearchSeq;

    [RelayCommand]
    private void NewPurchase()
    {
        if (!CanCreate)
        {
            return;
        }

        BuilderSearchText = string.Empty;
        BuilderCompany = BuilderCompanyOptions[0];
        BuilderSupplier = BuilderSupplierOptions[0];
        BuilderZeroStockOnly = false;
        BuilderError = null;
        BuilderCart.Clear();
        RaiseBuilderCartChanged();
        _builderIdempotencyKey = Guid.NewGuid().ToString("N");

        IsBuilderOpen = true;

        _ = InitialiseBuilderAsync();
    }

    private async Task InitialiseBuilderAsync()
    {
        if (!_builderLookupsLoaded)
        {
            try
            {
                foreach (var company in await _purchases.CompaniesAsync(Closing))
                {
                    BuilderCompanyOptions.Add(new LookupOption(company.Id, company.Name));
                }

                foreach (var supplier in await _purchases.SuppliersAsync(Closing))
                {
                    BuilderSupplierOptions.Add(new LookupOption(supplier.Id, supplier.Name));
                }

                _builderLookupsLoaded = true;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                BuilderError = $"Could not load the company and supplier pickers. {ex.Message}";
            }
        }

        await RunBuilderSearchAsync();
    }

    private async Task RunBuilderSearchAsync()
    {
        if (!IsBuilderOpen)
        {
            return;
        }

        var seq = ++_builderSearchSeq;
        BuilderIsLoading = true;

        try
        {
            var products = await _purchases.SearchAsync(
                BuilderSearchText.Trim(),
                BuilderCompany?.Id,
                BuilderSupplier?.Id,
                BuilderZeroStockOnly,
                Closing);

            if (seq != _builderSearchSeq)
            {
                return;
            }

            BuilderProducts.Clear();

            foreach (var product in products)
            {
                BuilderProducts.Add(product);
            }

            BuilderError = null;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (seq == _builderSearchSeq)
            {
                BuilderError = $"Could not load products. {ex.Message}";
            }
        }
        finally
        {
            if (seq == _builderSearchSeq)
            {
                BuilderIsLoading = false;
            }
        }
    }

    [RelayCommand]
    private void AddToCart(PurchaseProductOption product)
    {
        var existing = BuilderCart.FirstOrDefault(l => l.ProductId == product.Id);

        if (existing is not null)
        {
            existing.Quantity += 1;
        }
        else
        {
            BuilderCart.Add(new PurchaseCartLine(product, RecomputeBuilderTotals));
        }

        RaiseBuilderCartChanged();
    }

    [RelayCommand]
    private void RemoveCartLine(PurchaseCartLine line)
    {
        BuilderCart.Remove(line);
        RaiseBuilderCartChanged();
    }

    [RelayCommand]
    private void DiscardCart()
    {
        BuilderCart.Clear();
        RaiseBuilderCartChanged();
    }

    private void RaiseBuilderCartChanged()
    {
        RecomputeBuilderTotals();
        OnPropertyChanged(nameof(BuilderCartIsEmpty));
    }

    private void RecomputeBuilderTotals()
    {
        BuilderItemCount = BuilderCart.Count;
        BuilderTotal = Money.Round(BuilderCart.Sum(l => l.LineTotal));
        OnPropertyChanged(nameof(BuilderTotalDisplay));
    }

    [RelayCommand]
    private void CloseBuilder()
    {
        IsBuilderOpen = false;
        BuilderProducts.Clear();
        BuilderCart.Clear();
    }

    private bool CanSaveBuilder => !BuilderIsSaving;

    [RelayCommand(CanExecute = nameof(CanSaveBuilder))]
    private async Task SaveBuilderAsync()
    {
        if (BuilderCart.Count == 0)
        {
            return;
        }

        BuilderIsSaving = true;
        BuilderError = null;

        try
        {
            var input = new PurchaseInvoiceInput
            {
                SupplierId = BuilderSupplier?.Id,
                CompanyId = BuilderCompany?.Id,
                IdempotencyKey = _builderIdempotencyKey,
                Items = BuilderCart
                    .Select(l => new PurchaseLineInput(l.ProductId, l.Quantity, l.CostPrice, l.SellingPrice))
                    .ToList(),
            };

            var detail = await _purchases.StoreAsync(input, _userId, Closing);

            _builderIdempotencyKey = Guid.NewGuid().ToString("N");
            IsBuilderOpen = false;
            BuilderProducts.Clear();
            BuilderCart.Clear();

            StatusMessage = $"Created invoice {detail.Reference}.";
            await LoadAsync();

            // Straight into the edit screen — pushing the new stock into
            // product batches is almost always the very next step.
            OpenDetail(detail);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            BuilderError = $"Could not save the invoice. {ex.Message}";
        }
        finally
        {
            BuilderIsSaving = false;
        }
    }

    // ── detail (edit) ─────────────────────────────────────────

    public ObservableCollection<PurchaseInvoiceItemRow> DetailItems { get; } = [];

    private ulong? _detailInvoiceId;

    [ObservableProperty]
    public partial string DetailReference { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailSubheading { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int DetailItemCount { get; set; }

    [ObservableProperty]
    public partial string DetailTotalDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DetailStockSaved { get; set; }

    partial void OnDetailStockSavedChanged(bool value)
    {
        OnPropertyChanged(nameof(DetailCanEdit));
        OnPropertyChanged(nameof(DetailSaveStockLabel));
    }

    [ObservableProperty]
    public partial string DetailStockStatus { get; set; } = string.Empty;

    public bool DetailIsEmpty => DetailItems.Count == 0;

    /// <summary>Editing/deleting/save-to-stock are all closed once stock is saved.</summary>
    public bool DetailCanEdit => CanUpdate && !DetailStockSaved;

    public string DetailSaveStockLabel => DetailStockSaved ? "Saved to stock" : "Save to product";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveToStockCommand))]
    public partial bool DetailIsSavingStock { get; set; }

    [RelayCommand]
    private async Task OpenPurchaseAsync(PurchaseInvoiceRow row)
    {
        try
        {
            var detail = await _purchases.DetailAsync(row.Id, Closing);

            if (detail is null)
            {
                ErrorMessage = $"Invoice {row.Reference} no longer exists.";
                await LoadAsync();

                return;
            }

            OpenDetail(detail);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open invoice {row.Reference}. {ex.Message}";
        }
    }

    private void OpenDetail(PurchaseInvoiceDetail detail)
    {
        PopulateDetail(detail);
        IsDetailOpen = true;
    }

    private void PopulateDetail(PurchaseInvoiceDetail detail)
    {
        _detailInvoiceId = detail.Id;
        DetailReference = detail.Reference;
        DetailSubheading =
            $"Supplier: {detail.SupplierDisplay} · Company: {detail.CompanyDisplay} · "
            + (detail.CreatedAt?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "—");
        DetailItemCount = detail.Items.Count;
        DetailTotalDisplay = "Rs " + detail.Total.ToString("N2", CultureInfo.InvariantCulture);
        DetailStockSaved = detail.StockSaved;
        DetailStockStatus = detail.StockSaved
            ? "Saved " + detail.StockSavedAt!.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)
            : "Not saved";

        DetailItems.Clear();

        foreach (var item in detail.Items)
        {
            DetailItems.Add(item);
        }

        OnPropertyChanged(nameof(DetailIsEmpty));
        OnPropertyChanged(nameof(DetailCanEdit));
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        DetailItems.Clear();
        _detailInvoiceId = null;
        _ = LoadAsync();
    }

    // ── item editor modal ───────────────────────────────────────

    private ulong? _editingItemId;

    [ObservableProperty]
    public partial bool IsItemEditorOpen { get; set; }

    [ObservableProperty]
    public partial string ItemEditorProductName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int ItemEditorQuantity { get; set; } = 1;

    [ObservableProperty]
    public partial decimal ItemEditorCostPrice { get; set; }

    [ObservableProperty]
    public partial decimal ItemEditorSellingPrice { get; set; }

    /// <summary>Blank leaves the product's established pack size in place at save-to-stock.</summary>
    [ObservableProperty]
    public partial int? ItemEditorUnitsPerPack { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveItemCommand))]
    public partial bool IsSavingItem { get; set; }

    [RelayCommand]
    private void EditItem(PurchaseInvoiceItemRow item)
    {
        if (!DetailCanEdit)
        {
            return;
        }

        _editingItemId = item.Id;
        ItemEditorProductName = item.ProductName;
        ItemEditorQuantity = item.Quantity;
        ItemEditorCostPrice = item.CostPrice;
        ItemEditorSellingPrice = item.SellingPrice;
        ItemEditorUnitsPerPack = item.UnitsPerPack;
        IsItemEditorOpen = true;
    }

    [RelayCommand]
    private void CloseItemEditor() => IsItemEditorOpen = false;

    private bool CanSaveItem => !IsSavingItem;

    [RelayCommand(CanExecute = nameof(CanSaveItem))]
    private async Task SaveItemAsync()
    {
        if (_editingItemId is not { } itemId)
        {
            return;
        }

        IsSavingItem = true;

        try
        {
            var input = new PurchaseItemUpdateInput(
                Math.Max(1, ItemEditorQuantity),
                Math.Max(0, ItemEditorCostPrice),
                Math.Max(0, ItemEditorSellingPrice),
                ItemEditorUnitsPerPack is { } upp and >= 1 ? upp : null);

            var detail = await _purchases.UpdateItemAsync(itemId, input, Closing);

            if (detail is null)
            {
                ErrorMessage = "This invoice no longer exists.";
                IsItemEditorOpen = false;
                CloseDetail();

                return;
            }

            PopulateDetail(detail);
            IsItemEditorOpen = false;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the line. {ex.Message}";
        }
        finally
        {
            IsSavingItem = false;
        }
    }

    // ── delete line confirmation ─────────────────────────────────

    private PurchaseInvoiceItemRow? _deleteItemTarget;

    [ObservableProperty]
    public partial bool IsDeleteItemOpen { get; set; }

    [ObservableProperty]
    public partial string DeleteItemPrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDeleteItem(PurchaseInvoiceItemRow item)
    {
        if (!DetailCanEdit)
        {
            return;
        }

        _deleteItemTarget = item;
        DeleteItemPrompt = $"Remove {item.ProductName} from this invoice?";
        IsDeleteItemOpen = true;
    }

    [RelayCommand]
    private void CancelDeleteItem()
    {
        _deleteItemTarget = null;
        IsDeleteItemOpen = false;
    }

    [RelayCommand]
    private async Task DeleteItemAsync()
    {
        if (_deleteItemTarget is not { } target)
        {
            return;
        }

        IsDeleteItemOpen = false;

        try
        {
            var detail = await _purchases.DeleteItemAsync(target.Id, Closing);

            if (detail is null)
            {
                // That was the last line — the invoice went with it.
                StatusMessage = $"Deleted invoice {DetailReference}.";
                CloseDetail();

                return;
            }

            PopulateDetail(detail);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not remove {target.ProductName}. {ex.Message}";
        }
        finally
        {
            _deleteItemTarget = null;
        }
    }

    // ── save to stock ─────────────────────────────────────────

    private bool CanSaveToStock => !DetailIsSavingStock;

    [RelayCommand(CanExecute = nameof(CanSaveToStock))]
    private async Task SaveToStockAsync()
    {
        if (_detailInvoiceId is not { } id || DetailStockSaved || DetailItems.Count == 0)
        {
            return;
        }

        DetailIsSavingStock = true;

        try
        {
            var detail = await _purchases.SaveToStockAsync(id, Closing);

            if (detail is null)
            {
                ErrorMessage = "This invoice no longer exists.";
                CloseDetail();

                return;
            }

            PopulateDetail(detail);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save to stock. {ex.Message}";
        }
        finally
        {
            DetailIsSavingStock = false;
        }
    }
}
