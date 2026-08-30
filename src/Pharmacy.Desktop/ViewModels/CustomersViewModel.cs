using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Customers;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// Credit customers — the dues ledger. Port of
/// <c>dashboard/customers/index.blade.php</c> and <c>show.blade.php</c>, folded
/// into one page that swaps between list and detail, the way
/// <see cref="StockInvoicesViewModel"/> does.
///
/// Not ported: creating a customer (happens only via <c>CustomerService::resolve()</c>
/// at POS checkout, which is not built yet) and the printed payment receipt
/// (QZ printing, a separate feature). Recording a dues payment from this
/// screen works standalone — it needs no till.
/// </summary>
public sealed partial class CustomersViewModel : ListingViewModel<CustomerRow>
{
    private readonly CustomerService _customers;
    private readonly ulong _userId;

    public CustomersViewModel(CustomerService customers, UserSession session)
    {
        _customers = customers;

        var user = session.Current;
        _userId = user.Id;

        CanManage = user.Can("customers.manage");
        CanOrderInPos = user.Can("sales.create");

        SortColumn = "name";

        _ = LoadAsync();
    }

    public bool CanManage { get; }

    public bool CanOrderInPos { get; }

    /// <summary>Raised when "Edit in POS" is pressed — the shell jumps to the till and loads this sale for edit.</summary>
    public event Action<ulong>? EditInPosRequested;

    [RelayCommand]
    private void EditInPos(CustomerSaleRow sale)
    {
        if (CanOrderInPos && sale.IsEditable)
        {
            EditInPosRequested?.Invoke(sale.Id);
        }
    }

    protected override string LoadErrorPrefix => "Could not load customers.";

    public string NameSortGlyph => SortGlyph("name");

    public string OrdersSortGlyph => SortGlyph("orders");

    public string BilledSortGlyph => SortGlyph("billed");

    public string PaidSortGlyph => SortGlyph("paid");

    public string OutstandingSortGlyph => SortGlyph("outstanding");

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<CustomerRow>> FetchAsync(CancellationToken cancellationToken) =>
        _customers.ListAsync(cancellationToken);

    protected override bool Matches(CustomerRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.PhoneDisplay.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<CustomerRow> Sort(
        IEnumerable<CustomerRow> items,
        string column,
        bool descending) => column switch
        {
            "orders" => descending ? items.OrderByDescending(i => i.Orders) : items.OrderBy(i => i.Orders),
            "billed" => descending ? items.OrderByDescending(i => i.Billed) : items.OrderBy(i => i.Billed),
            "paid" => descending ? items.OrderByDescending(i => i.Paid) : items.OrderBy(i => i.Paid),
            "outstanding" => descending
                ? items.OrderByDescending(i => i.Outstanding)
                : items.OrderBy(i => i.Outstanding),
            _ => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(OrdersSortGlyph));
        OnPropertyChanged(nameof(BilledSortGlyph));
        OnPropertyChanged(nameof(PaidSortGlyph));
        OnPropertyChanged(nameof(OutstandingSortGlyph));
    }

    // ── detail ───────────────────────────────────────────────

    private ulong? _detailCustomerId;

    /// <summary>
    /// Set while <see cref="Populate"/> assigns <see cref="SelectedMonth"/> from
    /// a freshly loaded detail, so that assignment does not itself trigger a
    /// second, redundant reload.
    /// </summary>
    private bool _populating;

    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    [ObservableProperty]
    public partial bool DetailIsLoading { get; set; }

    [ObservableProperty]
    public partial string? DetailError { get; set; }

    public bool HasDetailError => DetailError is not null;

    partial void OnDetailErrorChanged(string? value) => OnPropertyChanged(nameof(HasDetailError));

    [ObservableProperty]
    public partial string DetailName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailPhoneLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int DetailOrders { get; set; }

    [ObservableProperty]
    public partial string DetailBilledDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailPaidDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailOutstandingDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DetailIsDue { get; set; }

    [ObservableProperty]
    public partial bool DetailHasMonths { get; set; }

    public ObservableCollection<MonthOption> MonthOptions { get; } = [];

    [ObservableProperty]
    public partial MonthOption? SelectedMonth { get; set; }

    partial void OnSelectedMonthChanged(MonthOption? value)
    {
        if (_populating)
        {
            return;
        }

        _ = LoadDetailAsync(value is null || value.IsAllTime ? null : value.Value);
    }

    [ObservableProperty]
    public partial bool HasMonthSummary { get; set; }

    [ObservableProperty]
    public partial string MonthSummaryLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int MonthSummaryOrders { get; set; }

    [ObservableProperty]
    public partial string MonthSummaryBilledDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthSummaryPaidDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthSummaryRemainingDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool MonthSummaryIsDue { get; set; }

    public ObservableCollection<MonthlyRow> Monthly { get; } = [];

    public bool MonthlyIsEmpty => Monthly.Count == 0;

    public ObservableCollection<CustomerSaleRow> Sales { get; } = [];

    public bool SalesIsEmpty => Sales.Count == 0;

    public ObservableCollection<CustomerPaymentRow> Payments { get; } = [];

    public bool PaymentsIsEmpty => Payments.Count == 0;

    [RelayCommand]
    private async Task OpenCustomerAsync(CustomerRow row)
    {
        _detailCustomerId = row.Id;
        IsDetailOpen = true;

        Monthly.Clear();
        Sales.Clear();
        Payments.Clear();
        MonthOptions.Clear();
        PaymentAmount = 0;
        PaymentNote = string.Empty;
        ClearPaymentErrors();

        await LoadDetailAsync(null);
    }

    private async Task LoadDetailAsync(string? month)
    {
        if (_detailCustomerId is not { } id)
        {
            return;
        }

        DetailIsLoading = true;
        DetailError = null;

        try
        {
            var detail = await _customers.DetailAsync(id, month, Closing);

            if (detail is null)
            {
                ErrorMessage = "This customer no longer exists.";
                CloseDetail();

                return;
            }

            Populate(detail);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not load this customer. {ex.Message}";
        }
        finally
        {
            DetailIsLoading = false;
        }
    }

    private void Populate(CustomerDetail detail)
    {
        DetailName = detail.Customer.Name;
        DetailPhoneLine = detail.Customer.PhoneLine;
        DetailOrders = detail.Customer.Orders;
        DetailBilledDisplay = Rs(detail.Customer.Billed);
        DetailPaidDisplay = Rs(detail.Customer.Paid);
        DetailOutstandingDisplay = Rs(detail.Customer.Outstanding);
        DetailIsDue = detail.Customer.IsDue;
        DetailHasMonths = detail.HasMonths;

        _populating = true;

        MonthOptions.Clear();
        MonthOptions.Add(MonthOption.AllTime);

        foreach (var option in detail.MonthOptions)
        {
            MonthOptions.Add(option);
        }

        SelectedMonth = detail.SelectedMonth is { } selected
            ? MonthOptions.FirstOrDefault(o => o.Value == selected) ?? MonthOptions[0]
            : MonthOptions[0];

        _populating = false;

        HasMonthSummary = detail.MonthSummary is not null;

        if (detail.MonthSummary is { } summary)
        {
            MonthSummaryLabel = summary.Label;
            MonthSummaryOrders = summary.Orders;
            MonthSummaryBilledDisplay = Rs(summary.Billed);
            MonthSummaryPaidDisplay = Rs(summary.Paid);
            MonthSummaryRemainingDisplay = Rs(summary.Remaining);
            MonthSummaryIsDue = summary.IsDue;
        }

        Monthly.Clear();

        foreach (var row in detail.Monthly)
        {
            Monthly.Add(row);
        }

        Sales.Clear();

        foreach (var sale in detail.Sales)
        {
            Sales.Add(sale);
        }

        Payments.Clear();

        foreach (var payment in detail.Payments)
        {
            Payments.Add(payment);
        }

        OnPropertyChanged(nameof(MonthlyIsEmpty));
        OnPropertyChanged(nameof(SalesIsEmpty));
        OnPropertyChanged(nameof(PaymentsIsEmpty));
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        _detailCustomerId = null;
        Monthly.Clear();
        Sales.Clear();
        Payments.Clear();
        MonthOptions.Clear();
        _ = LoadAsync();
    }

    private static string Rs(decimal value) => "Rs " + value.ToString("N2", CultureInfo.InvariantCulture);

    // ── record dues payment ─────────────────────────────────────

    [ObservableProperty]
    public partial decimal PaymentAmount { get; set; }

    [ObservableProperty]
    public partial string PaymentNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? PaymentAmountError { get; set; }

    public bool HasPaymentAmountError => PaymentAmountError is not null;

    partial void OnPaymentAmountErrorChanged(string? value) => OnPropertyChanged(nameof(HasPaymentAmountError));

    [ObservableProperty]
    public partial string? PaymentNoteError { get; set; }

    public bool HasPaymentNoteError => PaymentNoteError is not null;

    partial void OnPaymentNoteErrorChanged(string? value) => OnPropertyChanged(nameof(HasPaymentNoteError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecordPaymentCommand))]
    public partial bool IsRecordingPayment { get; set; }

    private bool CanRecordPayment => CanManage && !IsRecordingPayment;

    [RelayCommand(CanExecute = nameof(CanRecordPayment))]
    private async Task RecordPaymentAsync()
    {
        if (_detailCustomerId is not { } id)
        {
            return;
        }

        IsRecordingPayment = true;
        ClearPaymentErrors();

        try
        {
            var note = string.IsNullOrWhiteSpace(PaymentNote) ? null : PaymentNote;
            var result = await _customers.RecordPaymentAsync(id, PaymentAmount, note, _userId, Closing);

            if (!result.Succeeded)
            {
                PaymentAmountError = result["amount"];
                PaymentNoteError = result["note"];

                return;
            }

            StatusMessage = $"Recorded a payment of {Rs(PaymentAmount)}.";
            PaymentAmount = 0;
            PaymentNote = string.Empty;

            await LoadDetailAsync(SelectedMonth is { IsAllTime: false } month ? month.Value : null);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not record the payment. {ex.Message}";
        }
        finally
        {
            IsRecordingPayment = false;
        }
    }

    private void ClearPaymentErrors()
    {
        PaymentAmountError = null;
        PaymentNoteError = null;
    }
}
