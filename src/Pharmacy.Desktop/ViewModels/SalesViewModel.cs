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
using Pharmacy.Core.Sales;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One preset button in the filter bar. Selection is held here rather than on
/// the view model so the button can bind its own <c>is-active</c> class.
/// </summary>
public sealed partial class OrderPeriodOption(OrderPeriod period) : ObservableObject
{
    public OrderPeriod Period { get; } = period;

    public string Label { get; } = period.Label();

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

/// <summary>
/// One editable line in the return dialog. The quantity is typed into, and the
/// estimated refund below the table has to follow every keystroke.
/// </summary>
public sealed partial class ReturnLineViewModel : ObservableObject
{
    private readonly Action _changed;

    public ReturnLineViewModel(OrderItemRow item, int quantity, Action changed)
    {
        Item = item;
        _changed = changed;
        Quantity = quantity;
    }

    public OrderItemRow Item { get; }

    public string Name => Item.ProductName + Item.LooseNote;

    public decimal UnitPrice => Item.UnitPrice;

    public int Returnable => Item.ReturnableQuantity;

    /// <summary>"2 / 5" — what is left against what was sold.</summary>
    public string ReturnableDisplay =>
        $"{Item.ReturnableQuantity} / {Item.Quantity}";

    /// <summary>A fully returned line is listed but cannot be typed into.</summary>
    public bool IsEnabled => Item.ReturnableQuantity > 0;

    public bool IsReturned => Item.ReturnableQuantity == 0;

    [ObservableProperty]
    public partial int Quantity { get; set; }

    /// <summary>
    /// Clamped as it is typed, the way the web input's <c>min</c>/<c>max</c>
    /// clamp before the estimate is recalculated. The server-side check in the
    /// repository still has the final word.
    /// </summary>
    partial void OnQuantityChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, Item.ReturnableQuantity);

        if (clamped != value)
        {
            Quantity = clamped;

            return;
        }

        _changed();
    }

    public decimal Gross => Quantity * UnitPrice;
}

/// <summary>
/// The orders screen. Port of <c>dashboard/sales/index.blade.php</c>, its
/// <c>show</c> page, the return dialog <c>public/js/returns.js</c> opens, and
/// the update-payment dialog <c>public/js/sale-payment.js</c> opens.
///
/// As on the stock-invoices screen, the web app's second URL becomes an
/// in-place swap between the list and the detail — a desktop shell has nowhere
/// else to navigate to.
///
/// Not ported: the "+ New sale (POS)" button — the till screen is reached from
/// the sidebar/topbar instead, so it is absent rather than dead.
/// </summary>
public sealed partial class SalesViewModel : ListingViewModel<OrderRow>
{
    private readonly SaleService _sales;
    private readonly UserSession _session;

    public SalesViewModel(SaleService sales, UserSession session)
    {
        _sales = sales;
        _session = session;

        CanRefund = session.Current.Can("sales.refund");
        CanEditPaymentPermission = session.Current.Can("sales.create");

        Periods = new ObservableCollection<OrderPeriodOption>(
            OrderPeriods.All.Select(p => new OrderPeriodOption(p)));

        // DataTables opens the table on the Placed column, newest first.
        SortColumn = "created";
        SortDescending = true;

        _ = LoadAsync();
    }

    public bool CanRefund { get; }

    /// <summary>Whether this user holds <c>sales.create</c> at all — the detail screen's own IsCompleted/!IsCredit checks decide per-order whether the button actually shows.</summary>
    public bool CanEditPaymentPermission { get; }

    protected override string LoadErrorPrefix => "Could not load orders.";

    public string ReferenceSortGlyph => SortGlyph("reference");

    public string ItemsSortGlyph => SortGlyph("items");

    public string TotalSortGlyph => SortGlyph("total");

    public string CashierSortGlyph => SortGlyph("cashier");

    public string CreatedSortGlyph => SortGlyph("created");

    // ── filter bar ────────────────────────────────────────────

    public ObservableCollection<OrderPeriodOption> Periods { get; }

    [ObservableProperty]
    public partial DateTime? FilterDate { get; set; }

    partial void OnFilterDateChanged(DateTime? value)
    {
        // Picking a date clears the preset, exactly as the web page's change
        // handler does before it reloads.
        foreach (var option in Periods)
        {
            option.IsActive = false;
        }

        _period = null;
        Page = 0;
        _ = LoadAsync();
    }

    private OrderPeriod? _period;

    /// <summary>
    /// The Products column only exists while a search is running — the web
    /// table keeps it hidden otherwise, since it is there to show <em>why</em>
    /// an order matched.
    /// </summary>
    public bool ShowProducts => SearchText.Trim().Length > 0;

    // ── detail ────────────────────────────────────────────────

    public ObservableCollection<OrderItemRow> Items { get; } = [];

    public ObservableCollection<OrderReturnRow> Returns { get; } = [];

    private OrderDetail? _detail;

    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    [ObservableProperty]
    public partial OrderRow? DetailOrder { get; set; }

    [ObservableProperty]
    public partial string DetailSubtotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailDiscountLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailDiscount { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DetailShowTax { get; set; }

    [ObservableProperty]
    public partial string DetailTaxLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailTax { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailTotal { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DetailShowPaymentSplit { get; set; }

    [ObservableProperty]
    public partial string DetailCash { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailOnline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ItemsHeading { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasReturns { get; set; }

    [ObservableProperty]
    public partial string ReturnsHeading { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RefundedTotal { get; set; } = string.Empty;

    /// <summary>Whether the detail screen's "Return items" button shows.</summary>
    [ObservableProperty]
    public partial bool IsDetailRefundable { get; set; }

    /// <summary>Whether the detail screen's "Update payment" button shows — a completed, non-credit order and the user holds <c>sales.create</c>.</summary>
    [ObservableProperty]
    public partial bool IsDetailPaymentEditable { get; set; }

    /// <summary>The per-line Return column only appears on a completed order.</summary>
    [ObservableProperty]
    public partial bool ShowItemReturns { get; set; }

    // ── return dialog ─────────────────────────────────────────

    /// <summary>The order the open dialog belongs to.</summary>
    private ulong _returnSaleId;

    private decimal _returnFactor = 1m;

    public ObservableCollection<ReturnLineViewModel> ReturnLines { get; } = [];

    [ObservableProperty]
    public partial bool IsReturnOpen { get; set; }

    [ObservableProperty]
    public partial string ReturnTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReturnReason { get; set; } = string.Empty;

    /// <summary>
    /// Live estimate under the dialog's table. Only ever an estimate — the
    /// repository recomputes the refund from the stored prices on submit.
    /// </summary>
    [ObservableProperty]
    public partial string EstimatedRefund { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string? ReturnError { get; set; }

    public bool HasReturnError => ReturnError is not null;

    partial void OnReturnErrorChanged(string? value) => OnPropertyChanged(nameof(HasReturnError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitReturnCommand))]
    public partial bool IsProcessingReturn { get; set; }

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<OrderRow>> FetchAsync(CancellationToken cancellationToken) =>
        _sales.ListAsync(
            new OrderFilter(
                FilterDate is { } d ? DateOnly.FromDateTime(d) : null,
                _period),
            cancellationToken);

    /// <summary>
    /// The four searchable columns of the web table: reference, customer name,
    /// cashier name and the line items' product names. Totals and dates are
    /// not searchable there, and are not here.
    /// </summary>
    protected override bool Matches(OrderRow item, string needle) =>
        item.Reference.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || (item.CustomerName?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
        || (item.CashierName?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
        || item.ProductNames.Any(n => n.Contains(needle, StringComparison.OrdinalIgnoreCase));

    protected override IEnumerable<OrderRow> Sort(
        IEnumerable<OrderRow> items,
        string column,
        bool descending) => column switch
        {
            "items" => Number(items, i => i.ItemCount, descending),
            "total" => Number(items, i => i.Total, descending),
            "cashier" => Text(items, i => i.CashierDisplay, descending),
            "created" => Number(items, i => i.CreatedAt ?? DateTime.MinValue, descending),
            // Customer, Products, Status and the action column are not
            // orderable on the web table, so they have no case here.
            _ => Text(items, i => i.Reference, descending),
        };

    private static IEnumerable<OrderRow> Text(
        IEnumerable<OrderRow> items,
        Func<OrderRow, string> key,
        bool descending) => descending
        ? items.OrderByDescending(key, StringComparer.OrdinalIgnoreCase)
        : items.OrderBy(key, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<OrderRow> Number<TKey>(
        IEnumerable<OrderRow> items,
        Func<OrderRow, TKey> key,
        bool descending) => descending
        ? items.OrderByDescending(key)
        : items.OrderBy(key);

    protected override void Project()
    {
        base.Project();

        OnPropertyChanged(nameof(ShowProducts));
    }

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(ReferenceSortGlyph));
        OnPropertyChanged(nameof(ItemsSortGlyph));
        OnPropertyChanged(nameof(TotalSortGlyph));
        OnPropertyChanged(nameof(CashierSortGlyph));
        OnPropertyChanged(nameof(CreatedSortGlyph));
    }

    // ── filter commands ───────────────────────────────────────

    [RelayCommand]
    private void SelectPeriod(OrderPeriodOption option)
    {
        foreach (var item in Periods)
        {
            item.IsActive = ReferenceEquals(item, option);
        }

        _period = option.Period;
        Page = 0;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void ClearFilters()
    {
        foreach (var option in Periods)
        {
            option.IsActive = false;
        }

        _period = null;
        Page = 0;

        // The date's change handler reloads; assigning it last means one load,
        // not two. When it was already blank, reload here instead.
        if (FilterDate is null)
        {
            _ = LoadAsync();
        }
        else
        {
            FilterDate = null;
        }
    }

    // ── detail commands ───────────────────────────────────────

    [RelayCommand]
    private async Task ViewAsync(OrderRow item)
    {
        try
        {
            var detail = await _sales.DetailAsync(item.Id, Closing);

            if (detail is null)
            {
                ErrorMessage = $"Order {item.Reference} no longer exists.";
                await LoadAsync();

                return;
            }

            ShowDetail(detail);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open order {item.Reference}. {ex.Message}";
        }
    }

    private void ShowDetail(OrderDetail detail)
    {
        _detail = detail;

        DetailOrder = detail.Order;
        DetailSubtotal = Rs(detail.Subtotal);
        DetailDiscountLabel = detail.DiscountLabel;
        DetailDiscount = "-" + Rs(detail.DiscountAmount);
        DetailShowTax = detail.ShowTax;
        DetailTaxLabel = detail.TaxLabel;
        DetailTax = Rs(detail.TaxAmount);
        DetailTotal = Rs(detail.Order.Total);

        DetailShowPaymentSplit = detail.ShowPaymentSplit;
        DetailCash = Rs(detail.CashAmount);
        DetailOnline = Rs(detail.OnlineAmount);

        Items.Clear();

        foreach (var line in detail.Items)
        {
            Items.Add(line);
        }

        ItemsHeading = $"Items ({detail.Items.Count})";

        Returns.Clear();

        foreach (var booked in detail.Returns)
        {
            Returns.Add(booked);
        }

        HasReturns = detail.HasReturns;
        ReturnsHeading = $"Returns ({detail.Returns.Count})";
        RefundedTotal = $"Refunded {Rs(detail.RefundTotal)}";

        IsDetailRefundable = CanRefund && detail.IsRefundable;
        ShowItemReturns = CanRefund && detail.Order.IsCompleted;
        IsDetailPaymentEditable = CanEditPaymentPermission && detail.Order.IsCompleted && !detail.IsCredit;

        IsDetailOpen = true;
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        _detail = null;
        DetailOrder = null;
        Items.Clear();
        Returns.Clear();
    }

    // ── return commands ───────────────────────────────────────

    /// <summary>Opens the dialog on every returnable line of an order.</summary>
    [RelayCommand]
    private Task ReturnOrderAsync(OrderRow item) => OpenReturnAsync(item.Id, null);

    /// <summary>
    /// Opens the dialog on one line of the open order, pre-filled with its
    /// whole returnable quantity — what the per-row buttons on the web detail
    /// screen do.
    /// </summary>
    [RelayCommand]
    private Task ReturnItemAsync(OrderItemRow item) =>
        _detail is null ? Task.CompletedTask : OpenReturnAsync(_detail.Order.Id, item.Id);

    private async Task OpenReturnAsync(ulong saleId, ulong? focusItemId)
    {
        if (!CanRefund)
        {
            return;
        }

        try
        {
            // Re-read rather than reusing what the table holds: another till may
            // have returned against this order since the page loaded.
            var detail = await _sales.DetailAsync(saleId, Closing);

            if (detail is null)
            {
                ErrorMessage = "This order no longer exists.";
                await LoadAsync();

                return;
            }

            if (!detail.IsRefundable)
            {
                ErrorMessage = "Nothing to return — this order has no returnable items.";

                return;
            }

            _returnSaleId = saleId;
            _returnFactor = detail.RefundFactor;

            ReturnLines.Clear();

            var lines = focusItemId is { } id
                ? detail.Items.Where(i => i.Id == id)
                : detail.Items;

            foreach (var line in lines)
            {
                // A focused line opens with its full returnable quantity in the
                // box; an order-wide dialog opens empty.
                ReturnLines.Add(new ReturnLineViewModel(
                    line,
                    focusItemId is null ? 0 : line.ReturnableQuantity,
                    RecalculateRefund));
            }

            ReturnTitle = $"Return — {detail.Order.Reference}";
            ReturnReason = string.Empty;
            ReturnError = null;
            RecalculateRefund();

            IsReturnOpen = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the order's returnable lines. {ex.Message}";
        }
    }

    private void RecalculateRefund() =>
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
                _session.Current.Id,
                string.IsNullOrWhiteSpace(ReturnReason) ? null : ReturnReason.Trim(),
                Closing);

            if (!outcome.Succeeded)
            {
                ReturnError = outcome.Message;

                return;
            }

            IsReturnOpen = false;
            ReturnLines.Clear();

            await LoadAsync();

            // Set after the reload: a successful load clears the flashes.
            StatusMessage = outcome.StatusMessage;

            // The detail screen is showing stale quantities now, so it is
            // refreshed in place rather than closed under the user.
            if (IsDetailOpen)
            {
                var detail = await _sales.DetailAsync(_returnSaleId, Closing);

                if (detail is not null)
                {
                    ShowDetail(detail);
                }
            }
        }
        catch (OperationCanceledException)
        {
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

    // ── update payment ────────────────────────────────────────
    // Corrects a completed order's cash/online split after the fact — e.g. it
    // was rung up as cash in a hurry but was actually paid via bank transfer.
    // Port of public/js/sale-payment.js's modal.

    private ulong _paymentSaleId;

    [ObservableProperty]
    public partial bool IsPaymentOpen { get; set; }

    /// <summary>"cash" | "full" | "split" — which radio is picked.</summary>
    [ObservableProperty]
    public partial string PaymentMode { get; set; } = "cash";

    public bool IsSplitPayment => PaymentMode == "split";

    partial void OnPaymentModeChanged(string value) => OnPropertyChanged(nameof(IsSplitPayment));

    [ObservableProperty]
    public partial string PaymentTotalDisplay { get; set; } = string.Empty;

    private decimal _paymentTotal;

    /// <summary>The online amount typed for a split payment.</summary>
    [ObservableProperty]
    public partial decimal? PaymentOnlineAmount { get; set; }

    [ObservableProperty]
    public partial string? PaymentError { get; set; }

    public bool HasPaymentError => PaymentError is not null;

    partial void OnPaymentErrorChanged(string? value) => OnPropertyChanged(nameof(HasPaymentError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitPaymentCommand))]
    public partial bool IsSavingPayment { get; set; }

    [RelayCommand]
    private void OpenPayment()
    {
        if (_detail is null || !IsDetailPaymentEditable)
        {
            return;
        }

        _paymentSaleId = _detail.Order.Id;
        _paymentTotal = _detail.AmountPaid;
        PaymentTotalDisplay = Rs(_paymentTotal);

        var online = _detail.OnlineAmount;
        var isOnline = _detail.Order.IsOnlinePayment;

        PaymentMode = !isOnline ? "cash" : online >= _paymentTotal - 0.005m ? "full" : "split";
        PaymentOnlineAmount = PaymentMode == "split" ? online : null;
        PaymentError = null;

        IsPaymentOpen = true;
    }

    [RelayCommand]
    private void ClosePayment()
    {
        IsPaymentOpen = false;
        PaymentError = null;
    }

    private bool CanSubmitPayment => !IsSavingPayment;

    [RelayCommand(CanExecute = nameof(CanSubmitPayment))]
    private async Task SubmitPaymentAsync()
    {
        bool isOnline;
        decimal amount;

        switch (PaymentMode)
        {
            case "cash":
                isOnline = false;
                amount = 0m;

                break;
            case "full":
                isOnline = true;
                amount = _paymentTotal;

                break;
            default:
                if (PaymentOnlineAmount is not { } entered || entered <= 0 || entered > _paymentTotal)
                {
                    PaymentError = $"Enter an online amount between 0 and {Rs(_paymentTotal)}.";

                    return;
                }

                isOnline = true;
                amount = entered;

                break;
        }

        IsSavingPayment = true;
        PaymentError = null;

        try
        {
            var updated = await _sales.UpdatePaymentMethodAsync(_paymentSaleId, isOnline, amount, Closing);

            if (updated is null)
            {
                PaymentError = "This order can no longer have its payment updated.";

                return;
            }

            IsPaymentOpen = false;
            StatusMessage = "Payment updated.";

            await LoadAsync();

            if (IsDetailOpen)
            {
                ShowDetail(updated);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            PaymentError = $"Could not update the payment. {ex.Message}";
        }
        finally
        {
            IsSavingPayment = false;
        }
    }

    private static string Rs(decimal value) =>
        "Rs " + value.ToString("N2", CultureInfo.InvariantCulture);
}
