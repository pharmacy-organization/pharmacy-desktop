using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core;
using Pharmacy.Core.Catalog;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One row of the "add many products" screen — a product with at most one
/// starting batch. Port of a <c>product-row</c> in
/// <c>dashboard/products/create.blade.php</c>: quantity is optional (a
/// name-only product), but once it is filled the web form requires pricing,
/// and a loose-sale row requires a pack size — the same two rules
/// <see cref="ProductBatchCreateService"/> checks on save.
/// </summary>
public sealed partial class NewProductRowViewModel : ObservableObject
{
    public NewProductRowViewModel(LookupOption company, LookupOption formula)
    {
        Company = company;
        Formula = formula;
    }

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Code { get; set; } = string.Empty;

    [ObservableProperty]
    public partial LookupOption Company { get; set; }

    [ObservableProperty]
    public partial LookupOption Formula { get; set; }

    [ObservableProperty]
    public partial int? LowStockThreshold { get; set; }

    [ObservableProperty]
    public partial int? Quantity { get; set; }

    partial void OnQuantityChanged(int? value) => OnPropertyChanged(nameof(RemainingDisplay));

    /// <summary>Read-only mirror of <see cref="Quantity"/> — the web form's disabled "Remaining quantity" field.</summary>
    public int? RemainingDisplay => Quantity;

    [ObservableProperty]
    public partial decimal? CostPrice { get; set; }

    [ObservableProperty]
    public partial decimal? RetailPrice { get; set; }

    partial void OnRetailPriceChanged(decimal? value) => OnPropertyChanged(nameof(UnitPricePreview));

    [ObservableProperty]
    public partial DateTime? ExpiryDate { get; set; }

    [ObservableProperty]
    public partial bool AllowsLooseSale { get; set; }

    [ObservableProperty]
    public partial int? UnitsPerPack { get; set; }

    partial void OnUnitsPerPackChanged(int? value) => OnPropertyChanged(nameof(UnitPricePreview));

    /// <summary>Live preview of the unit price the server will derive: pack price ÷ units per pack.</summary>
    public decimal? UnitPricePreview => RetailPrice is > 0 && UnitsPerPack is > 0
        ? Money.Round(RetailPrice.Value / UnitsPerPack.Value)
        : null;

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    public partial string? CodeError { get; set; }

    public bool HasCodeError => CodeError is not null;

    partial void OnCodeErrorChanged(string? value) => OnPropertyChanged(nameof(HasCodeError));

    [ObservableProperty]
    public partial string? CostPriceError { get; set; }

    public bool HasCostPriceError => CostPriceError is not null;

    partial void OnCostPriceErrorChanged(string? value) => OnPropertyChanged(nameof(HasCostPriceError));

    [ObservableProperty]
    public partial string? RetailPriceError { get; set; }

    public bool HasRetailPriceError => RetailPriceError is not null;

    partial void OnRetailPriceErrorChanged(string? value) => OnPropertyChanged(nameof(HasRetailPriceError));

    [ObservableProperty]
    public partial string? UnitsPerPackError { get; set; }

    public bool HasUnitsPerPackError => UnitsPerPackError is not null;

    partial void OnUnitsPerPackErrorChanged(string? value) => OnPropertyChanged(nameof(HasUnitsPerPackError));

    public void ClearErrors()
    {
        NameError = null;
        CodeError = null;
        CostPriceError = null;
        RetailPriceError = null;
        UnitsPerPackError = null;
    }

    public NewProductInput ToInput() => new(
        Name,
        Code,
        Company.Id,
        Formula.Id,
        LowStockThreshold is { } t and >= 0 ? (uint)t : null,
        Quantity,
        CostPrice,
        RetailPrice,
        ExpiryDate is { } d ? DateOnly.FromDateTime(d) : null,
        AllowsLooseSale,
        UnitsPerPack);
}

/// <summary>
/// The "add many products at once" screen: port of
/// <c>dashboard/products/create.blade.php</c> / <c>ProductController::create()/store()</c>,
/// reached from a button on Products rather than the sidebar — same as the
/// Add-quantities builder and the CSV importer. Each row is one product with
/// at most one starting batch; there is no image field here, because the web
/// create form does not render one either (only the single-product editor
/// does, as a remote URL — see <see cref="ProductsViewModel.EditorImageUrl"/>).
/// </summary>
public sealed partial class ProductBatchCreateViewModel : ViewModelBase
{
    private readonly ProductBatchCreateService _create;
    private readonly CompanyService _companies;
    private readonly FormulaService _formulas;
    private string _idempotencyKey = Guid.NewGuid().ToString("N");

    public ProductBatchCreateViewModel(
        ProductBatchCreateService create,
        CompanyService companies,
        FormulaService formulas,
        UserSession session)
    {
        _create = create;
        _companies = companies;
        _formulas = formulas;

        CanUse = session.Current.Can("products.create");

        _ = InitialiseAsync();
    }

    public bool CanUse { get; }

    /// <summary>Lets the screen ask the shell to move elsewhere — back to Products.</summary>
    public event Action<string>? NavigationRequested;

    public ObservableCollection<LookupOption> CompanyOptions { get; } = [new LookupOption(null, "Select…")];

    public ObservableCollection<LookupOption> FormulaOptions { get; } = [new LookupOption(null, "Select…")];

    public ObservableCollection<NewProductRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public bool HasStatus => StatusMessage is not null;

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    private async Task InitialiseAsync()
    {
        try
        {
            foreach (var company in await _companies.ListAsync())
            {
                CompanyOptions.Add(new LookupOption(company.Id, company.Name));
            }

            foreach (var formula in await _formulas.ListAsync())
            {
                FormulaOptions.Add(new LookupOption(formula.Id, formula.Name));
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the company and formula pickers. {ex.Message}";
        }

        Rows.Add(NewRow());
    }

    private NewProductRowViewModel NewRow() => new(CompanyOptions[0], FormulaOptions[0]);

    [RelayCommand]
    private void AddRow() => Rows.Add(NewRow());

    [RelayCommand]
    private void RemoveRow(NewProductRowViewModel row)
    {
        // A blank last row would break the "add at least one product" rule on
        // save; the web form has the same floor.
        if (Rows.Count > 1)
        {
            Rows.Remove(row);
        }
    }

    [RelayCommand]
    private void BackToProducts() => NavigationRequested?.Invoke("products");

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        ErrorMessage = null;

        foreach (var row in Rows)
        {
            row.ClearErrors();
        }

        try
        {
            var result = await _create.CreateAsync(
                Rows.Select(r => r.ToInput()).ToList(), _idempotencyKey);

            if (!result.Succeeded)
            {
                ApplyErrors(result);

                return;
            }

            var count = Rows.Count;
            _idempotencyKey = Guid.NewGuid().ToString("N");

            // Same wording as the controller's redirect flash.
            StatusMessage = $"Created {count} product{(count == 1 ? "" : "s")}.";

            NavigationRequested?.Invoke("products");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the products. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    /// <summary>
    /// Fans a flat <c>products.{index}.{field}</c> error map back out onto the
    /// row it belongs to. An error under a plain <c>products</c> key (no row
    /// to hang it on — e.g. "add at least one product") goes to the banner.
    /// </summary>
    private void ApplyErrors(SaveResult result)
    {
        var banner = result["products"];

        if (banner is not null)
        {
            ErrorMessage = banner;
        }

        for (var i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];
            row.NameError = result[$"products.{i}.name"];
            row.CodeError = result[$"products.{i}.code"];
            row.CostPriceError = result[$"products.{i}.cost_price"];
            row.RetailPriceError = result[$"products.{i}.retail_price"];
            row.UnitsPerPackError = result[$"products.{i}.units_per_pack"];
        }

        if (banner is null && !Rows.Any(r => r.NameError is not null || r.CodeError is not null
            || r.CostPriceError is not null || r.RetailPriceError is not null || r.UnitsPerPackError is not null))
        {
            ErrorMessage = result.Message;
        }
    }
}
