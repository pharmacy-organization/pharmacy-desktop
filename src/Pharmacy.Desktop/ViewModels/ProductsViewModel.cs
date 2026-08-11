using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Catalog;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// A picker entry — a company or formula id paired with its name, plus the
/// "no selection" row the web app renders as an empty &lt;option&gt;.
/// </summary>
public sealed record LookupOption(ulong? Id, string Name);

/// <summary>
/// One editable stock batch inside the product editor. A mutable view model
/// rather than a record: the user types into these fields, and the derived
/// figures below the inputs have to keep up as they do.
/// </summary>
public sealed partial class BatchEditorViewModel : ObservableObject
{
    /// <summary>The stored batch this row came from, or null when it is being added.</summary>
    private readonly BatchRow? _stored;

    public BatchEditorViewModel(BatchRow? stored)
    {
        _stored = stored;

        Quantity = stored?.Quantity ?? 0;
        UnitsPerPack = stored?.PackSize ?? 1;
        LooseRemaining = stored?.LooseRemaining ?? 0;
        CostPrice = stored?.CostPrice ?? 0m;
        RetailPrice = stored?.RetailPrice ?? 0m;
        Expiry = stored?.ExpiryDate?.ToDateTime(TimeOnly.MinValue);
    }

    public ulong? Id => _stored?.Id;

    /// <summary>
    /// Packs already sold from this batch. Fixed at load: the edit form cannot
    /// change it, and <c>remaining</c> is recomputed from it on save.
    /// </summary>
    public int SoldPacks => _stored is null ? 0 : Math.Max(0, _stored.Quantity - _stored.Remaining);

    public bool IsStored => _stored is not null;

    /// <summary>Something has been sold from this batch — see <see cref="BatchRow.IsSold"/>.</summary>
    public bool IsSold => _stored?.IsSold ?? false;

    public bool IsDebt => _stored?.IsDebt ?? false;

    public bool IsSoldOut => _stored?.IsSoldOut ?? false;

    /// <summary>
    /// A batch is removable until something is sold from it; after that it can
    /// only be edited, as the web app's disabled Remove button says.
    /// </summary>
    public bool CanRemove => !IsSold;

    public string StateLabel => IsDebt
        ? $"· oversold — {Math.Abs(_stored!.UnitsRemaining)} owed"
        : IsSoldOut ? "· sold out"
        : IsSold ? "· sold — locked"
        : string.Empty;

    public bool HasState => StateLabel.Length > 0;

    [ObservableProperty]
    public partial int Quantity { get; set; }

    partial void OnQuantityChanged(int value) => RaiseDerived();

    [ObservableProperty]
    public partial int UnitsPerPack { get; set; }

    partial void OnUnitsPerPackChanged(int value) => RaiseDerived();

    [ObservableProperty]
    public partial int LooseRemaining { get; set; }

    [ObservableProperty]
    public partial decimal CostPrice { get; set; }

    partial void OnCostPriceChanged(decimal value) => RaiseDerived();

    [ObservableProperty]
    public partial decimal RetailPrice { get; set; }

    partial void OnRetailPriceChanged(decimal value) => RaiseDerived();

    [ObservableProperty]
    public partial DateTime? Expiry { get; set; }

    /// <summary>
    /// What <c>remaining</c> will become once saved: the new pack quantity minus
    /// what was already sold. The web page shows the same thing in a disabled
    /// input next to Quantity.
    /// </summary>
    public int RemainingPreview => Quantity - SoldPacks;

    /// <summary>Derived on save as pack price ÷ units per pack; previewed here.</summary>
    public decimal UnitPricePreview =>
        Math.Round(RetailPrice / Math.Max(1, UnitsPerPack), 2, MidpointRounding.AwayFromZero);

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(RemainingPreview));
        OnPropertyChanged(nameof(UnitPricePreview));
    }

    /// <summary>
    /// The row as the service expects it. <c>LooseRemaining</c> is withheld for
    /// a debt batch so its negative pool survives — the web form does not post
    /// that field either.
    /// </summary>
    public BatchInput ToInput() => new()
    {
        Id = Id,
        Quantity = Quantity,
        UnitsPerPack = Math.Max(1, UnitsPerPack),
        LooseRemaining = IsDebt ? null : LooseRemaining,
        CostPrice = CostPrice,
        RetailPrice = RetailPrice,
        ExpiryDate = Expiry is { } d ? DateOnly.FromDateTime(d) : null,
    };
}

/// <summary>
/// The products screen. Port of <c>dashboard/products/index.blade.php</c> plus
/// the edit page's product fields and batch grid, folded into one modal.
///
/// The image field is editable as a remote http(s) URL only — the web form's
/// local file upload writes to Laravel's public disk, which this client
/// cannot reach; see <see cref="ProductInput.Image"/>. The multi-row "add
/// many products at once" create form, the Add-quantities builder and the
/// CSV importer are all reached from buttons here — see
/// <see cref="ProductBatchCreateViewModel"/>, <see cref="StockQuantityViewModel"/>
/// and <see cref="ProductImportViewModel"/>.
/// </summary>
public sealed partial class ProductsViewModel : ListingViewModel<ProductRow>
{
    private readonly ProductService _products;
    private readonly CompanyService _companies;
    private readonly FormulaService _formulas;

    public ProductsViewModel(
        ProductService products,
        CompanyService companies,
        FormulaService formulas,
        UserSession session)
    {
        _products = products;
        _companies = companies;
        _formulas = formulas;

        var user = session.Current;

        CanCreate = user.Can("products.create");
        CanUpdate = user.Can("products.update");
        CanDelete = user.Can("products.delete");
        CanAddQuantities = user.Can("products.quantities");
        CanImport = user.Can("products.import");

        // The web table opens lowest-remaining-first, so oversold (negative)
        // and low stock surface at the top.
        SortColumn = "remaining";

        _ = InitialiseAsync();
    }

    /// <summary>Lets the screen ask the shell to move elsewhere — the Add-quantities builder.</summary>
    public event Action<string>? NavigationRequested;

    [RelayCommand]
    private void OpenAddQuantities() => NavigationRequested?.Invoke("stock-quantities");

    [RelayCommand]
    private void OpenImport() => NavigationRequested?.Invoke("product-import");

    [RelayCommand]
    private void OpenBatchCreate() => NavigationRequested?.Invoke("product-batch-create");

    public bool CanCreate { get; }

    public bool CanAddQuantities { get; }

    public bool CanImport { get; }

    public bool CanUpdate { get; }

    public bool CanDelete { get; }

    protected override string LoadErrorPrefix => "Could not load products.";

    public string CodeSortGlyph => SortGlyph("code");

    public string NameSortGlyph => SortGlyph("name");

    public string FormulaSortGlyph => SortGlyph("formula");

    public string CompanySortGlyph => SortGlyph("company");

    public string BatchesSortGlyph => SortGlyph("batches");

    public string QuantitySortGlyph => SortGlyph("quantity");

    public string RemainingSortGlyph => SortGlyph("remaining");

    public string AmountSortGlyph => SortGlyph("amount");

    public string CostSortGlyph => SortGlyph("cost");

    // ── toolbar filters ───────────────────────────────────────

    /// <summary>Company picker above the table; the first entry shows everything.</summary>
    public ObservableCollection<LookupOption> CompanyFilterOptions { get; } =
        [new LookupOption(null, "All companies")];

    [ObservableProperty]
    public partial LookupOption? CompanyFilter { get; set; }

    partial void OnCompanyFilterChanged(LookupOption? value) => _ = LoadAsync();

    /// <summary>The "Low stock" chip toggle.</summary>
    [ObservableProperty]
    public partial bool LowStockOnly { get; set; }

    partial void OnLowStockOnlyChanged(bool value) => _ = LoadAsync();

    public string LowStockLabel => $"Low stock < {ProductRow.DefaultLowStockThreshold}";

    // ── editor modal ──────────────────────────────────────────

    /// <summary>Null while creating; the product's id while editing.</summary>
    private ulong? _editingId;

    /// <summary>Company and formula pickers inside the editor, each with a blank first row.</summary>
    public ObservableCollection<LookupOption> CompanyOptions { get; } =
        [new LookupOption(null, "Select…")];

    public ObservableCollection<LookupOption> FormulaOptions { get; } =
        [new LookupOption(null, "Select…")];

    public ObservableCollection<BatchEditorViewModel> Batches { get; } = [];

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New product";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create product";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorCode { get; set; } = string.Empty;

    /// <summary>A remote http(s) link only — see <see cref="ProductInput.Image"/> for why a local upload is not editable here.</summary>
    [ObservableProperty]
    public partial string EditorImageUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial LookupOption? EditorCompany { get; set; }

    [ObservableProperty]
    public partial LookupOption? EditorFormula { get; set; }

    /// <summary>Blank means "use the default"; the field is nullable for that reason.</summary>
    [ObservableProperty]
    public partial int? EditorLowStockThreshold { get; set; }

    [ObservableProperty]
    public partial bool EditorAllowsLooseSale { get; set; }

    public string LowStockHint =>
        $"alert below packs; blank = {ProductRow.DefaultLowStockThreshold}";

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    public partial string? CodeError { get; set; }

    public bool HasCodeError => CodeError is not null;

    partial void OnCodeErrorChanged(string? value) => OnPropertyChanged(nameof(HasCodeError));

    [ObservableProperty]
    public partial string? ImageError { get; set; }

    public bool HasImageError => ImageError is not null;

    partial void OnImageErrorChanged(string? value) => OnPropertyChanged(nameof(HasImageError));

    [ObservableProperty]
    public partial string? BatchError { get; set; }

    public bool HasBatchError => BatchError is not null;

    partial void OnBatchErrorChanged(string? value) => OnPropertyChanged(nameof(HasBatchError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    // ── delete confirmation ───────────────────────────────────

    private ProductRow? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<ProductRow>> FetchAsync(CancellationToken cancellationToken) =>
        _products.ListAsync(
            new ProductFilter(CompanyFilter?.Id, LowStockOnly),
            cancellationToken);

    /// <summary>
    /// The web table marks only code, name, formula.name and company.name
    /// searchable; the numeric columns are excluded so a search for "5" does
    /// not match every stock figure on the page.
    /// </summary>
    protected override bool Matches(ProductRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || (item.Code?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
        || (item.FormulaName?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
        || (item.CompanyName?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false);

    protected override IEnumerable<ProductRow> Sort(
        IEnumerable<ProductRow> items,
        string column,
        bool descending) => column switch
        {
            // Text sorts case-insensitively like the web table; the numeric
            // columns sort numerically, so 2 comes before 10.
            "code" => Text(items, i => i.CodeDisplay, descending),
            "formula" => Text(items, i => i.FormulaDisplay, descending),
            "company" => Text(items, i => i.CompanyDisplay, descending),
            "batches" => Number(items, i => i.BatchCount, descending),
            "quantity" => Number(items, i => i.Quantity, descending),
            "remaining" => Number(items, i => i.Remaining, descending),
            "amount" => Number(items, i => (double)i.Amount, descending),
            "cost" => Number(items, i => (double)i.CostAmount, descending),
            _ => Text(items, i => i.Name, descending),
        };

    private static IEnumerable<ProductRow> Text(
        IEnumerable<ProductRow> items,
        Func<ProductRow, string> key,
        bool descending) => descending
        ? items.OrderByDescending(key, StringComparer.OrdinalIgnoreCase)
        : items.OrderBy(key, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<ProductRow> Number<TKey>(
        IEnumerable<ProductRow> items,
        Func<ProductRow, TKey> key,
        bool descending) => descending
        ? items.OrderByDescending(key)
        : items.OrderBy(key);

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(CodeSortGlyph));
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(FormulaSortGlyph));
        OnPropertyChanged(nameof(CompanySortGlyph));
        OnPropertyChanged(nameof(BatchesSortGlyph));
        OnPropertyChanged(nameof(QuantitySortGlyph));
        OnPropertyChanged(nameof(RemainingSortGlyph));
        OnPropertyChanged(nameof(AmountSortGlyph));
        OnPropertyChanged(nameof(CostSortGlyph));
    }

    // ── commands ──────────────────────────────────────────────

    /// <summary>Fills the pickers once, then loads the table.</summary>
    private async Task InitialiseAsync()
    {
        try
        {
            foreach (var company in await _companies.ListAsync(Closing))
            {
                CompanyFilterOptions.Add(new LookupOption(company.Id, company.Name));
                CompanyOptions.Add(new LookupOption(company.Id, company.Name));
            }

            foreach (var formula in await _formulas.ListAsync(Closing))
            {
                FormulaOptions.Add(new LookupOption(formula.Id, formula.Name));
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the company and formula pickers. {ex.Message}";
        }

        // Assigning after the list is filled, so the change handler's reload is
        // the one that populates the table.
        CompanyFilter = CompanyFilterOptions[0];
    }

    [RelayCommand]
    private void ToggleLowStock() => LowStockOnly = !LowStockOnly;

    [RelayCommand]
    private void NewProduct()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorTitle = "New product";
        EditorSubmitLabel = "Create product";
        EditorName = string.Empty;
        EditorCode = string.Empty;
        EditorImageUrl = string.Empty;
        EditorCompany = CompanyOptions[0];
        EditorFormula = FormulaOptions[0];
        EditorLowStockThreshold = null;
        EditorAllowsLooseSale = false;

        // The form requires at least one batch, so a new product starts with a
        // blank row — the same thing the web create screen does.
        Batches.Clear();
        Batches.Add(new BatchEditorViewModel(null));

        ClearFieldErrors();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private async Task EditAsync(ProductRow item)
    {
        if (!CanUpdate)
        {
            return;
        }

        try
        {
            var detail = await _products.DetailAsync(item.Id, Closing);

            if (detail is null)
            {
                // Deleted from another till between the load and the click.
                ErrorMessage = $"{item.Name} no longer exists.";
                await LoadAsync();
                return;
            }

            _editingId = item.Id;
            EditorTitle = $"Edit {detail.Product.Name}";
            EditorSubmitLabel = "Save changes";
            EditorName = detail.Product.Name;
            EditorCode = detail.Product.Code ?? string.Empty;
            EditorImageUrl = detail.Product.Image ?? string.Empty;
            EditorCompany = Option(CompanyOptions, detail.Product.CompanyId);
            EditorFormula = Option(FormulaOptions, detail.Product.FormulaId);
            EditorLowStockThreshold = (int?)detail.Product.LowStockThreshold;
            EditorAllowsLooseSale = detail.Product.AllowsLooseSale;

            Batches.Clear();

            foreach (var batch in detail.Batches)
            {
                Batches.Add(new BatchEditorViewModel(batch));
            }

            if (Batches.Count == 0)
            {
                // A product with no batches still needs one blank row for the
                // min:1 rule, as the Blade template arranges.
                Batches.Add(new BatchEditorViewModel(null));
            }

            ClearFieldErrors();
            IsEditorOpen = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open {item.Name}. {ex.Message}";
        }
    }

    [RelayCommand]
    private void AddBatch() => Batches.Add(new BatchEditorViewModel(null));

    [RelayCommand]
    private void RemoveBatch(BatchEditorViewModel batch)
    {
        // Removing the last row would break the min:1 rule on save; the web
        // form has the same floor.
        if (batch.CanRemove && Batches.Count > 1)
        {
            Batches.Remove(batch);
        }
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        ClearFieldErrors();

        try
        {
            var input = new ProductInput
            {
                Name = EditorName,
                Code = EditorCode,
                Image = EditorImageUrl,
                CompanyId = EditorCompany?.Id,
                FormulaId = EditorFormula?.Id,
                LowStockThreshold = EditorLowStockThreshold is { } t and >= 0 ? (uint)t : null,
                AllowsLooseSale = EditorAllowsLooseSale,
                Batches = Batches.Select(b => b.ToInput()).ToList(),
            };

            var editing = _editingId;

            var result = editing is { } id
                ? await _products.UpdateAsync(id, input, Closing)
                : await _products.CreateAsync(input, Closing);

            if (!result.Succeeded)
            {
                NameError = result["name"];
                CodeError = result["code"];
                ImageError = result["image"];
                BatchError = result["batches"];
                return;
            }

            // Same wording as the controller's redirect flash.
            StatusMessage = editing is null
                ? $"Created {input.Name.Trim()}."
                : $"Updated {input.Name.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the product. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void ConfirmDelete(ProductRow item)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete {item.Name}?";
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
            await _products.DeleteAsync(target.Id, Closing);
            await LoadAsync();
            StatusMessage = $"Deleted {target.Name}.";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the product. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }

    private void ClearFieldErrors()
    {
        NameError = null;
        CodeError = null;
        ImageError = null;
        BatchError = null;
    }

    /// <summary>Opens a remote image URL in the system browser — the only kind reachable from this client.</summary>
    [RelayCommand]
    private void OpenImage(ProductRow item)
    {
        if (item.ImageUrl is not { } url)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open the image. {ex.Message}";
        }
    }

    private static LookupOption Option(ObservableCollection<LookupOption> options, ulong? id) =>
        options.FirstOrDefault(o => o.Id == id) ?? options[0];
}
