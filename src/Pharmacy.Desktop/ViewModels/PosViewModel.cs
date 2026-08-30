using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core;
using Pharmacy.Core.Catalog;
using Pharmacy.Core.Customers;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Sales;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One cart line. Sell mode is fixed at the moment it's added — a loose-enabled
/// product always sells loose, everything else always by the pack — mirroring
/// the till grid's exclusive per-product sell mode (<c>pos.js</c>'s
/// <c>const loose = p.loose &amp;&amp; p.unit_price != null</c>). A cart line
/// never toggles between the two.
/// </summary>
public sealed partial class PosCartLine : ObservableObject
{
    private readonly Action _changed;

    public PosCartLine(PosProductOption product, Action changed)
    {
        _changed = changed;
        ProductId = product.Id;
        Name = product.Name;
        Mode = product.SaleMode;
        CataloguePrice = product.EffectivePrice;
        Stock = product.EffectiveStock;
        Quantity = 1;
    }

    /// <summary>Rebuilds a cart line from a resumed held sale — already re-priced/re-stocked by the server.</summary>
    public PosCartLine(ResumeCartLine line, Action changed)
    {
        _changed = changed;
        ProductId = line.ProductId;
        Name = line.Name;
        Mode = line.Mode;
        CataloguePrice = line.Price;
        Stock = line.Stock;
        Quantity = line.Quantity;
        OverridePrice = line.Override;
    }

    public ulong ProductId { get; }

    public string Name { get; }

    public string Mode { get; }

    public bool IsLoose => SaleUnits.IsLoose(Mode);

    public string ModeLabel => SaleUnits.Label(Mode);

    /// <summary>The catalogue price at the moment this line was added/resumed — never re-read live once in the cart.</summary>
    public decimal CataloguePrice { get; }

    public int Stock { get; }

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

    /// <summary>A one-off price for this line only; null keeps the catalogue price. Floored at 0, checked against cost server-side.</summary>
    [ObservableProperty]
    public partial decimal? OverridePrice { get; set; }

    partial void OnOverridePriceChanged(decimal? value) => Raise();

    public decimal EffectivePrice => OverridePrice ?? CataloguePrice;

    public decimal LineTotal => Money.Round(EffectivePrice * Quantity);

    public string LineTotalDisplay => "Rs " + LineTotal.ToString("N2", CultureInfo.InvariantCulture);

    private void Raise()
    {
        OnPropertyChanged(nameof(EffectivePrice));
        OnPropertyChanged(nameof(LineTotal));
        OnPropertyChanged(nameof(LineTotalDisplay));
        _changed();
    }

    public CartLineInput ToInput() => new(ProductId, Quantity, Mode, OverridePrice);
}

/// <summary>
/// The till. Port of <c>dashboard/pos/index.blade.php</c> + <c>pos.js</c>:
/// live product search, a cart priced and stocked server-side only at
/// checkout, held (parked) sales, a completed or credit checkout, a
/// printed receipt, and a "return last sale" shortcut.
/// Reached from the sidebar/topbar "POS" entry, gated on <c>sales.create</c>.
/// </summary>
public sealed partial class PosViewModel : ViewModelBase
{
    private readonly SaleService _sales;
    private readonly CompanyService _companies;
    private readonly CustomerService _customers;
    private readonly ReceiptPrinterService _printer;
    private readonly ulong _cashierId;
    private string _idempotencyKey = Guid.NewGuid().ToString("N");
    private ulong? _resumeId;
    private int _searchSeq;
    private int _customerSearchSeq;
    private int _regularsSearchSeq;
    private bool _companiesLoaded;
    private bool _suppressCustomerSearch;
    private ulong? _editingSaleId;
    private ulong _returnSaleId;
    private decimal _returnFactor = 1m;

    public PosViewModel(
        SaleService sales,
        CompanyService companies,
        CustomerService customers,
        ReceiptPrinterService printer,
        UserSession session)
    {
        _sales = sales;
        _companies = companies;
        _customers = customers;
        _printer = printer;
        _cashierId = session.Current.Id;

        CanUse = session.Current.Can("sales.create");
        CanRefund = session.Current.Can("sales.refund");

        _ = InitialiseAsync();
    }

    public bool CanUse { get; }

    public bool CanRefund { get; }

    public ObservableCollection<LookupOption> CompanyOptions { get; } = [new LookupOption(null, "All companies")];

    [ObservableProperty]
    public partial LookupOption? Company { get; set; }

    partial void OnCompanyChanged(LookupOption? value) => _ = RunSearchAsync();

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    partial void OnSearchTextChanged(string value) => _ = RunSearchAsync();

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    public ObservableCollection<PosProductOption> Products { get; } = [];

    public ObservableCollection<PosCartLine> Cart { get; } = [];

    public bool CartEmpty => Cart.Count == 0;

    public ObservableCollection<HeldSaleSummary> HeldSales { get; } = [];

    public bool HasHeldSales => HeldSales.Count > 0;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public bool HasStatus => StatusMessage is not null;

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));

    // ── order-level fields ──────────────────────────────────────

    [ObservableProperty]
    public partial string CustomerName { get; set; } = string.Empty;

    /// <summary>Re-runs the type-ahead as the cashier types — suppressed while a suggestion is being applied, so picking one doesn't reopen the list against its own name.</summary>
    partial void OnCustomerNameChanged(string value)
    {
        if (!_suppressCustomerSearch)
        {
            _ = RunCustomerSearchAsync(value);
        }
    }

    [ObservableProperty]
    public partial string CustomerPhone { get; set; } = string.Empty;

    public ObservableCollection<CustomerLookup> CustomerSuggestions { get; } = [];

    [ObservableProperty]
    public partial bool ShowCustomerSuggestions { get; set; }

    private async Task RunCustomerSearchAsync(string term)
    {
        var seq = ++_customerSearchSeq;

        try
        {
            var results = await _customers.SearchAsync(term);

            if (seq != _customerSearchSeq)
            {
                return;
            }

            CustomerSuggestions.Clear();

            foreach (var result in results)
            {
                CustomerSuggestions.Add(result);
            }

            ShowCustomerSuggestions = CustomerSuggestions.Count > 0;
        }
        catch
        {
            // Suggestions are a convenience, not part of the sale — a dropped
            // lookup shouldn't surface as an error banner over the till.
        }
    }

    /// <summary>Fills the name/phone fields from a picked suggestion — the customer is still only resolved (or created) server-side at checkout.</summary>
    [RelayCommand]
    private void PickCustomer(CustomerLookup customer)
    {
        _suppressCustomerSearch = true;
        CustomerName = customer.Name;
        _suppressCustomerSearch = false;

        CustomerPhone = customer.Phone ?? string.Empty;
        CustomerSuggestions.Clear();
        ShowCustomerSuggestions = false;
    }

    // ── repeat-order picker ─────────────────────────────────────

    [ObservableProperty]
    public partial bool ShowRegularsPanel { get; set; }

    [ObservableProperty]
    public partial string RegularsSearchText { get; set; } = string.Empty;

    partial void OnRegularsSearchTextChanged(string value) => _ = RunRegularsSearchAsync(value);

    public ObservableCollection<CustomerRegular> Regulars { get; } = [];

    /// <summary>Opens the picker and loads the full regulars list — mirrors the web modal's open-triggers-load.</summary>
    [RelayCommand]
    private void OpenRegulars()
    {
        ShowRegularsPanel = true;
        RegularsSearchText = string.Empty;
        _ = RunRegularsSearchAsync(string.Empty);
    }

    [RelayCommand]
    private void CloseRegulars() => ShowRegularsPanel = false;

    private async Task RunRegularsSearchAsync(string term)
    {
        var seq = ++_regularsSearchSeq;

        try
        {
            var results = await _customers.RegularsAsync(term);

            if (seq != _regularsSearchSeq)
            {
                return;
            }

            Regulars.Clear();

            foreach (var result in results)
            {
                Regulars.Add(result);
            }
        }
        catch
        {
            // The picker is a convenience — a dropped lookup shouldn't surface as an error banner over the till.
        }
    }

    /// <summary>
    /// Loads a regular's usual order into a fresh cart, re-priced from today's
    /// catalogue. Mirrors <c>pos.js</c>'s <c>loadRepeatOrder()</c>: an empty
    /// result leaves the current cart untouched, a non-empty one replaces it.
    /// </summary>
    [RelayCommand]
    private async Task LoadRepeatOrderAsync(CustomerRegular customer)
    {
        ErrorMessage = null;

        try
        {
            var result = await _sales.RepeatOrderAsync(customer.Id);

            if (!result.Found)
            {
                ErrorMessage = "This customer is no longer available.";

                return;
            }

            if (result.Items.Count == 0)
            {
                StatusMessage = $"{result.CustomerName} has no past products that can be sold right now.";

                return;
            }

            ResetCart();

            _suppressCustomerSearch = true;
            CustomerName = result.CustomerName ?? string.Empty;
            _suppressCustomerSearch = false;
            CustomerPhone = result.CustomerPhone ?? string.Empty;

            foreach (var line in result.Items)
            {
                Cart.Add(new PosCartLine(line, RecomputeTotals));
            }

            RecomputeTotals();
            ShowRegularsPanel = false;

            StatusMessage = result.Dropped.Count > 0
                ? $"Loaded {result.CustomerName}'s usual order. Dropped: {string.Join(", ", result.Dropped)}."
                : $"Loaded {result.CustomerName}'s usual order.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load this customer's order. {ex.Message}";
        }
    }

    // ── in-place order edit ─────────────────────────────────────

    [ObservableProperty]
    public partial bool ShowEditOrdersPanel { get; set; }

    [ObservableProperty]
    public partial DateTime? EditOrdersDate { get; set; }

    partial void OnEditOrdersDateChanged(DateTime? value) => _ = LoadEditableOrdersAsync();

    public ObservableCollection<EditableOrderSummary> EditableOrders { get; } = [];

    [ObservableProperty]
    public partial string? EditingReference { get; set; }

    public bool IsEditing => EditingReference is not null;

    public string CheckoutLabel => IsEditing ? "Update order" : "Checkout";

    partial void OnEditingReferenceChanged(string? value)
    {
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(CheckoutLabel));
    }

    [RelayCommand]
    private void OpenEditOrders()
    {
        ShowEditOrdersPanel = true;
        EditOrdersDate = null;
        _ = LoadEditableOrdersAsync();
    }

    [RelayCommand]
    private void CloseEditOrders() => ShowEditOrdersPanel = false;

    private async Task LoadEditableOrdersAsync()
    {
        try
        {
            var date = EditOrdersDate is { } d ? DateOnly.FromDateTime(d) : (DateOnly?)null;
            var orders = await _sales.EditableOrdersAsync(date);

            EditableOrders.Clear();

            foreach (var order in orders)
            {
                EditableOrders.Add(order);
            }
        }
        catch
        {
            // The picker is a convenience — a dropped lookup shouldn't surface as an error banner over the till.
        }
    }

    /// <summary>Loads a completed sale into the cart as an in-place edit — mirrors <c>pos.js</c>'s <c>startEdit()</c>.</summary>
    [RelayCommand]
    private Task StartEditAsync(EditableOrderSummary order) => LoadOrderForEditAsync(order.Id);

    /// <summary>
    /// Loads a completed sale into the cart for in-place edit, by id — the
    /// Customers screen's "Edit in POS" button lands here directly (it
    /// already knows the sale is editable), bypassing the in-till picker
    /// <see cref="StartEditAsync"/> normally goes through.
    /// </summary>
    public async Task LoadOrderForEditAsync(ulong saleId)
    {
        ErrorMessage = null;

        try
        {
            var result = await _sales.OrderForEditAsync(saleId);

            if (!result.Found)
            {
                ErrorMessage = "This order can no longer be edited.";
                await LoadEditableOrdersAsync();

                return;
            }

            ResetCart();

            _editingSaleId = result.SaleId;
            EditingReference = result.Reference;

            _suppressCustomerSearch = true;
            CustomerName = result.CustomerName ?? string.Empty;
            _suppressCustomerSearch = false;

            DiscountType = result.DiscountType;
            DiscountValue = result.DiscountValue;
            OnPropertyChanged(nameof(IsPercentDiscount));

            foreach (var line in result.Items)
            {
                Cart.Add(new PosCartLine(line, RecomputeTotals));
            }

            RecomputeTotals();
            ShowEditOrdersPanel = false;

            StatusMessage = result.Dropped.Count > 0
                ? $"Editing {result.Reference}. Dropped: {string.Join(", ", result.Dropped)}."
                : $"Editing {result.Reference}.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load this order. {ex.Message}";
        }
    }

    /// <summary>Leaves edit mode without saving — mirrors <c>pos.js</c>'s <c>cancelEdit()</c>.</summary>
    [RelayCommand]
    private void CancelEdit()
    {
        if (!IsEditing)
        {
            return;
        }

        ResetCart();
        _ = RunSearchAsync();
    }

    [ObservableProperty]
    public partial bool IsCredit { get; set; }

    /// <summary>Credit and online payment are exclusive — same as the web till's two checkboxes.</summary>
    partial void OnIsCreditChanged(bool value)
    {
        AmountPaid = null;

        if (value)
        {
            IsOnlinePayment = false;
        }

        OnPropertyChanged(nameof(AmountPaidLabel));
    }

    /// <summary>
    /// The shared amount field: an up-front payment on a credit sale, or the
    /// online portion when paid online. Null/blank means "fully paid"/"fully
    /// online" respectively. Port of <c>pos.js</c>'s <c>cashValue()</c>, reused
    /// the same way across both modes.
    /// </summary>
    [ObservableProperty]
    public partial decimal? AmountPaid { get; set; }

    [ObservableProperty]
    public partial bool IsOnlinePayment { get; set; }

    /// <summary>Online and credit are exclusive — same as the web till's two checkboxes.</summary>
    partial void OnIsOnlinePaymentChanged(bool value)
    {
        AmountPaid = null;

        if (value)
        {
            IsCredit = false;
        }

        OnPropertyChanged(nameof(AmountPaidLabel));
    }

    /// <summary>"Amount Paying Now" while credit, "Online Amount" while online, "Cash Received" otherwise — mirrors <c>pos.js</c>'s <c>payCashLabel</c> toggle.</summary>
    public string AmountPaidLabel => IsCredit ? "Amount Paying Now" : IsOnlinePayment ? "Online Amount" : "Cash Received";

    [ObservableProperty]
    public partial string DiscountType { get; set; } = DiscountTypes.Fixed;

    public bool IsPercentDiscount => DiscountType == DiscountTypes.Percent;

    [RelayCommand]
    private void SetFixedDiscount() => SetDiscountType(DiscountTypes.Fixed);

    [RelayCommand]
    private void SetPercentDiscount() => SetDiscountType(DiscountTypes.Percent);

    private void SetDiscountType(string type)
    {
        DiscountType = type;
        OnPropertyChanged(nameof(IsPercentDiscount));
        RecomputeTotals();
    }

    [ObservableProperty]
    public partial decimal DiscountValue { get; set; }

    partial void OnDiscountValueChanged(decimal value) => RecomputeTotals();

    [ObservableProperty]
    public partial decimal TaxRate { get; set; }

    partial void OnTaxRateChanged(decimal value) => RecomputeTotals();

    // ── totals: a client-side preview only — the server recomputes authoritatively at checkout ──

    [ObservableProperty]
    public partial decimal Subtotal { get; set; }

    [ObservableProperty]
    public partial decimal DiscountAmount { get; set; }

    [ObservableProperty]
    public partial decimal TaxAmount { get; set; }

    [ObservableProperty]
    public partial decimal Total { get; set; }

    public string SubtotalDisplay => Rs(Subtotal);

    public string DiscountAmountDisplay => Rs(DiscountAmount);

    public bool HasDiscount => DiscountAmount > 0;

    public string TaxAmountDisplay => Rs(TaxAmount);

    public bool HasTax => TaxAmount > 0;

    public string TotalDisplay => Rs(Total);

    private static string Rs(decimal value) => "Rs " + value.ToString("N2", CultureInfo.InvariantCulture);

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

        await Task.WhenAll(RunSearchAsync(), LoadHeldAsync());
    }

    private async Task RunSearchAsync()
    {
        var seq = ++_searchSeq;
        IsSearching = true;

        try
        {
            var products = await _sales.SearchProductsAsync(SearchText.Trim(), Company?.Id);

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

    private async Task LoadHeldAsync()
    {
        try
        {
            var held = await _sales.HeldSalesAsync();

            HeldSales.Clear();

            foreach (var sale in held)
            {
                HeldSales.Add(sale);
            }

            OnPropertyChanged(nameof(HasHeldSales));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load held sales. {ex.Message}";
        }
    }

    /// <summary>Adding a product already in the cart (same product, same mode) just bumps its quantity.</summary>
    [RelayCommand]
    private void Pick(PosProductOption product)
    {
        var existing = Cart.FirstOrDefault(l => l.ProductId == product.Id && l.Mode == product.SaleMode);

        if (existing is not null)
        {
            existing.Quantity += 1;

            return;
        }

        Cart.Add(new PosCartLine(product, RecomputeTotals));
        RecomputeTotals();
    }

    [RelayCommand]
    private void RemoveLine(PosCartLine line)
    {
        Cart.Remove(line);
        RecomputeTotals();
    }

    [RelayCommand]
    private void ClearCart() => ResetCart();

    private void ResetCart()
    {
        Cart.Clear();
        _resumeId = null;
        _editingSaleId = null;
        EditingReference = null;
        CustomerName = string.Empty;
        CustomerPhone = string.Empty;
        CustomerSuggestions.Clear();
        ShowCustomerSuggestions = false;
        IsCredit = false;
        AmountPaid = null;
        IsOnlinePayment = false;
        DiscountType = DiscountTypes.Fixed;
        DiscountValue = 0m;
        TaxRate = 0m;
        OnPropertyChanged(nameof(IsPercentDiscount));
        RecomputeTotals();
    }

    private void RecomputeTotals()
    {
        var subtotal = Money.Round(Cart.Sum(l => l.LineTotal));
        var discountAmount = DiscountTypes.Parse(DiscountType).AmountOf(subtotal, DiscountValue);
        var taxable = Money.Round(subtotal - discountAmount);
        var taxAmount = Money.Round(taxable * (TaxRate / 100m));

        Subtotal = subtotal;
        DiscountAmount = discountAmount;
        TaxAmount = taxAmount;
        Total = Money.Round(taxable + taxAmount);

        OnPropertyChanged(nameof(SubtotalDisplay));
        OnPropertyChanged(nameof(DiscountAmountDisplay));
        OnPropertyChanged(nameof(HasDiscount));
        OnPropertyChanged(nameof(TaxAmountDisplay));
        OnPropertyChanged(nameof(HasTax));
        OnPropertyChanged(nameof(TotalDisplay));
        OnPropertyChanged(nameof(CartEmpty));
    }

    [RelayCommand]
    private async Task ResumeAsync(HeldSaleSummary held)
    {
        ErrorMessage = null;

        try
        {
            var result = await _sales.ResumeHeldAsync(held.Id);

            if (!result.Found)
            {
                ErrorMessage = "That held sale is no longer available.";
                await LoadHeldAsync();

                return;
            }

            Cart.Clear();

            foreach (var line in result.Items)
            {
                Cart.Add(new PosCartLine(line, RecomputeTotals));
            }

            _suppressCustomerSearch = true;
            CustomerName = result.CustomerName ?? string.Empty;
            _suppressCustomerSearch = false;

            DiscountType = result.DiscountType;
            DiscountValue = result.DiscountValue;
            OnPropertyChanged(nameof(IsPercentDiscount));
            _resumeId = held.Id;

            RecomputeTotals();

            StatusMessage = result.Dropped.Count > 0
                ? $"Resumed {held.Reference}. Dropped: {string.Join(", ", result.Dropped)}."
                : $"Resumed {held.Reference}.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not resume this sale. {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DiscardAsync(HeldSaleSummary held)
    {
        ErrorMessage = null;

        try
        {
            await _sales.DiscardHeldAsync(held.Id);
            HeldSales.Remove(held);
            OnPropertyChanged(nameof(HasHeldSales));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not discard this sale. {ex.Message}";
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckoutCommand))]
    [NotifyCanExecuteChangedFor(nameof(HoldCommand))]
    public partial bool IsSaving { get; set; }

    private bool CanSubmit => !IsSaving && Cart.Count > 0;

    /// <summary>The Checkout button doubles as "Update order" while editing — mirrors <c>pos.js</c>'s <c>onPayAction()</c>.</summary>
    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private Task CheckoutAsync() => IsEditing ? SaveEditAsync() : SubmitAsync(SaleStatuses.Completed);

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private Task HoldAsync() => SubmitAsync(SaleStatuses.Held);

    private async Task SaveEditAsync()
    {
        if (_editingSaleId is not { } saleId)
        {
            return;
        }

        IsSaving = true;
        ErrorMessage = null;

        try
        {
            var input = new SaleEditInput(
                Items: Cart.Select(l => l.ToInput()).ToList(),
                DiscountType: DiscountType,
                DiscountValue: DiscountValue,
                TaxRate: TaxRate,
                CustomerName: string.IsNullOrWhiteSpace(CustomerName) ? null : CustomerName.Trim());

            var outcome = await _sales.UpdateSaleAsync(saleId, input, _cashierId);

            if (!outcome.Succeeded)
            {
                ErrorMessage = outcome.Message;

                return;
            }

            var header = outcome.Order!.Order;

            StatusMessage = $"Order {header.Reference} updated — new total {Rs(header.Total)}.";

            ResetCart();
            // Stock moved (the old lines were restocked, the new ones deducted).
            await Task.WhenAll(RunSearchAsync(), LoadHeldAsync());
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not update this order. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task SubmitAsync(string status)
    {
        IsSaving = true;
        ErrorMessage = null;

        try
        {
            var input = new CheckoutInput(
                Items: Cart.Select(l => l.ToInput()).ToList(),
                DiscountType: DiscountType,
                DiscountValue: DiscountValue,
                TaxRate: TaxRate,
                Status: status,
                CustomerName: string.IsNullOrWhiteSpace(CustomerName) ? null : CustomerName.Trim(),
                CustomerPhone: string.IsNullOrWhiteSpace(CustomerPhone) ? null : CustomerPhone.Trim(),
                IsCredit: IsCredit,
                IsOnlinePayment: IsOnlinePayment,
                AmountPaid: IsCredit ? AmountPaid : null,
                OnlineAmount: IsOnlinePayment ? AmountPaid : null,
                ResumeId: _resumeId,
                IdempotencyKey: _idempotencyKey);

            var outcome = await _sales.CheckoutAsync(input, _cashierId);

            if (!outcome.Succeeded)
            {
                ErrorMessage = outcome.Message;

                return;
            }

            var header = outcome.Order!.Order;

            if (status == SaleStatuses.Completed)
            {
                await PrintReceiptAsync(outcome.Order!);
            }

            StatusMessage = status == SaleStatuses.Held
                ? $"Held as {header.Reference}."
                : $"Sale {header.Reference} recorded — total {Rs(header.Total)}.";

            _idempotencyKey = Guid.NewGuid().ToString("N");
            ResetCart();
            await Task.WhenAll(RunSearchAsync(), LoadHeldAsync());
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not record the sale. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    /// <summary>
    /// Prints the receipt for a just-completed sale. Best-effort: a print
    /// failure (no printer configured, spooler error) never blocks or reverses
    /// the sale that already recorded — it only surfaces as a status note,
    /// mirroring the web till's fire-and-forget QZ Tray print.
    /// </summary>
    private async Task PrintReceiptAsync(OrderDetail order)
    {
        try
        {
            await _printer.PrintAsync(order);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Sale {order.Order.Reference} recorded, but the receipt could not be printed. {ex.Message}";
        }
    }

    // ── return last sale ────────────────────────────────────────
    // Reuses the same server-side return service the order-detail screen's
    // "Return items" button calls; this just finds the most recent completed
    // sale so the cashier never has to leave the till to process a return.

    public ObservableCollection<ReturnLineViewModel> ReturnLines { get; } = [];

    [ObservableProperty]
    public partial bool IsReturnOpen { get; set; }

    [ObservableProperty]
    public partial string ReturnTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReturnReason { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EstimatedRefund { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string? ReturnError { get; set; }

    public bool HasReturnError => ReturnError is not null;

    partial void OnReturnErrorChanged(string? value) => OnPropertyChanged(nameof(HasReturnError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitReturnCommand))]
    public partial bool IsProcessingReturn { get; set; }

    [RelayCommand]
    private async Task OpenReturnLastSaleAsync()
    {
        if (!CanRefund)
        {
            return;
        }

        ErrorMessage = null;

        try
        {
            var last = await _sales.LastReturnableSaleAsync();

            if (!last.Found || last.SaleId is not { } saleId)
            {
                ErrorMessage = "No completed sale found to return from.";

                return;
            }

            var detail = await _sales.DetailAsync(saleId);

            if (detail is null)
            {
                ErrorMessage = "That order no longer exists.";

                return;
            }

            if (!detail.IsRefundable)
            {
                ErrorMessage = $"Order {detail.Order.Reference} has no returnable items.";

                return;
            }

            _returnSaleId = saleId;
            _returnFactor = detail.RefundFactor;

            ReturnLines.Clear();

            foreach (var line in detail.Items)
            {
                ReturnLines.Add(new ReturnLineViewModel(line, 0, RecalculateReturnRefund));
            }

            ReturnTitle = $"Return — {detail.Order.Reference}";
            ReturnReason = string.Empty;
            ReturnError = null;
            RecalculateReturnRefund();

            IsReturnOpen = true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the last sale. {ex.Message}";
        }
    }

    private void RecalculateReturnRefund() =>
        EstimatedRefund = Rs(Money.Round(ReturnLines.Sum(l => l.Gross) * _returnFactor));

    [RelayCommand]
    private void CloseReturn()
    {
        IsReturnOpen = false;
        ReturnLines.Clear();
        ReturnError = null;
    }

    private bool CanSubmitReturn => !IsProcessingReturn;

    [RelayCommand(CanExecute = nameof(CanSubmitReturn))]
    private async Task SubmitReturnAsync()
    {
        IsProcessingReturn = true;
        ReturnError = null;

        try
        {
            var lines = ReturnLines
                .Where(l => l.Quantity > 0)
                .Select(l => new ReturnLineInput(l.Item.Id, l.Quantity))
                .ToList();

            var outcome = await _sales.ProcessReturnAsync(
                _returnSaleId,
                lines,
                _cashierId,
                string.IsNullOrWhiteSpace(ReturnReason) ? null : ReturnReason.Trim());

            if (!outcome.Succeeded)
            {
                ReturnError = outcome.Message;

                return;
            }

            IsReturnOpen = false;
            ReturnLines.Clear();

            StatusMessage = outcome.StatusMessage;
        }
        catch (Exception ex)
        {
            ReturnError = $"Could not process the return. {ex.Message}";
        }
        finally
        {
            IsProcessingReturn = false;
        }
    }
}
