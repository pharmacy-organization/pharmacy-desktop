using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Reports;

namespace Pharmacy.Desktop.ViewModels;

public sealed record CardInvoiceDisplay(string Reference, string Time, string Cashier, string TotalText, string PaidText);

public sealed record ReturnDisplay(
    string Reference,
    string Time,
    string OriginalInvoice,
    string SoldOn,
    string TypeLabel,
    string HandledBy,
    string RefundText);

public sealed record LoanActivityDisplay(
    string Time,
    string TypeLabel,
    bool IsGiven,
    string Borrower,
    string Phone,
    string Staff,
    string DueOn,
    string AmountText,
    string RemainingText,
    string StatusLabel,
    bool HasStatus,
    bool StatusUnpaid,
    bool StatusPartial,
    bool StatusPaid,
    bool StatusOverdue);

public sealed record StockInvoiceDisplay(string Name, string Time, string Products, int BatchCount, string CostText);

public sealed record ExpenseDisplay(string Title, string Category, string RecordedBy, string AmountText);

/// <summary>
/// The Daily Report. Port of <c>dashboard/reports/daily.blade.php</c> — a
/// day picker (prev/next/today), eight roll-up stat cards, and five tables:
/// card/online invoices, returns, the combined loan ledger, stock added and
/// expenses recorded.
/// </summary>
public sealed partial class DailyReportViewModel : ViewModelBase, IDisposable
{
    private readonly DailyReportService _reports;
    private readonly CancellationTokenSource _closing = new();

    public DailyReportViewModel(DailyReportService reports)
    {
        _reports = reports;

        CardInvoices = [];
        Returns = [];
        LoanActivity = [];
        StockInvoices = [];
        Expenses = [];

        _ = LoadAsync(DateOnly.FromDateTime(DateTime.Now));
    }

    public ObservableCollection<CardInvoiceDisplay> CardInvoices { get; }

    public ObservableCollection<ReturnDisplay> Returns { get; }

    public ObservableCollection<LoanActivityDisplay> LoanActivity { get; }

    public ObservableCollection<StockInvoiceDisplay> StockInvoices { get; }

    public ObservableCollection<ExpenseDisplay> Expenses { get; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial DateTime? SelectedDate { get; set; } = DateTime.Now;

    private bool _suppressDateReload;

    partial void OnSelectedDateChanged(DateTime? value)
    {
        if (_suppressDateReload || value is not { } date)
        {
            return;
        }

        _ = LoadAsync(DateOnly.FromDateTime(date));
    }

    [ObservableProperty]
    public partial string DateHeading { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasCardInvoices { get; set; }

    [ObservableProperty]
    public partial bool HasReturns { get; set; }

    [ObservableProperty]
    public partial bool HasLoanActivity { get; set; }

    [ObservableProperty]
    public partial bool HasStockInvoices { get; set; }

    [ObservableProperty]
    public partial bool HasExpenses { get; set; }

    // ── stat cards ───────────────────────────────────────────

    [ObservableProperty]
    public partial string ExpensesValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string ExpensesSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StockCostValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string StockCostSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StockUnsoldValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string StockUnsoldSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OnlineValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string OnlineSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RefundsValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string RefundsSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NetCashValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string NetCashSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LoansGivenValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string LoansGivenSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LoansRepaidValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string LoansRepaidSub { get; set; } = string.Empty;

    // ── footer summary lines ────────────────────────────────

    [ObservableProperty]
    public partial string CardFooter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReturnsFooter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string LoanFooter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StockFooter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExpenseFooter { get; set; } = string.Empty;

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private void PreviousDay() => SetDate((DateOnly.FromDateTime(SelectedDate ?? DateTime.Now)).AddDays(-1));

    [RelayCommand]
    private void NextDay() => SetDate((DateOnly.FromDateTime(SelectedDate ?? DateTime.Now)).AddDays(1));

    [RelayCommand]
    private void JumpToToday() => SetDate(DateOnly.FromDateTime(DateTime.Now));

    private void SetDate(DateOnly date)
    {
        _suppressDateReload = true;
        SelectedDate = date.ToDateTime(TimeOnly.MinValue);
        _suppressDateReload = false;

        _ = LoadAsync(date);
    }

    private async Task LoadAsync(DateOnly date)
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var report = await _reports.ReportAsync(date, _closing.Token);
            Apply(report);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the daily report. {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Apply(DailyReport report)
    {
        var t = report.Totals;

        DateHeading = report.Date.ToDateTime(TimeOnly.MinValue).ToString("dddd, dd MMM yyyy", CultureInfo.InvariantCulture);

        ExpensesValue = $"Rs {t.Expenses:N2}";
        ExpensesSub = $"{t.ExpenseCount} {Plural("entry", "entries", t.ExpenseCount)}";

        StockCostValue = $"Rs {t.StockCost:N2}";
        StockCostSub = $"{t.StockBatchCount} {Plural("batch", "batches", t.StockBatchCount)} added";

        StockUnsoldValue = $"Rs {t.StockUnsold:N2}";
        StockUnsoldSub = $"Purchases − Sold (Rs {t.SoldFromTodayStock:N2})";

        OnlineValue = $"Rs {t.Online:N2}";
        OnlineSub = $"{t.CardCount} {Plural("invoice", "invoices", t.CardCount)}";

        RefundsValue = $"-Rs {t.Refunds:N2}";
        RefundsSub = $"{t.ReturnCount} {Plural("return", "returns", t.ReturnCount)} · cash Rs {t.CashRefunds:N2} · credit Rs {t.CreditRefunds:N2}";

        NetCashValue = $"Rs {t.NetCash:N2}";
        NetCashSub = $"Paid Rs {t.Paid:N2} − cash refunds Rs {t.CashRefunds:N2}";

        LoansGivenValue = $"Rs {t.LoansGiven:N2}";
        LoansGivenSub = $"{t.LoanGivenCount} {Plural("loan", "loans", t.LoanGivenCount)}";

        LoansRepaidValue = $"Rs {t.LoansRepaid:N2}";
        LoansRepaidSub = $"{t.LoanPaymentCount} {Plural("payment", "payments", t.LoanPaymentCount)}";

        CardFooter = $"Total ({t.CardCount}) · Rs {t.Online:N2}";
        ReturnsFooter = $"Total ({t.ReturnCount}) · -Rs {t.Refunds:N2}";
        LoanFooter = $"Given ({t.LoanGivenCount}) Rs {t.LoansGiven:N2} · Repaid ({t.LoanPaymentCount}) -Rs {t.LoansRepaid:N2} · Net lent out Rs {t.LoansNet:N2}";
        StockFooter = $"Total ({t.StockInvoiceCount}) · {t.StockBatchCount} batches · Rs {t.StockCost:N2}";
        ExpenseFooter = $"Total ({t.ExpenseCount}) · Rs {t.Expenses:N2}";

        CardInvoices.Clear();
        foreach (var row in report.CardInvoices)
        {
            CardInvoices.Add(new CardInvoiceDisplay(
                row.Reference,
                row.CreatedAt.ToString("hh:mm tt"),
                row.Cashier ?? "—",
                $"Rs {row.Total:N2}",
                $"Rs {row.AmountPaid:N2}"));
        }

        Returns.Clear();
        foreach (var row in report.Returns)
        {
            Returns.Add(new ReturnDisplay(
                row.Reference,
                row.CreatedAt.ToString("hh:mm tt"),
                row.SaleReference ?? (row.SaleId is { } id ? $"#{id}" : "—"),
                row.SoldOn?.ToString("dd MMM yyyy") ?? "—",
                row.IsCredit ? "Credit (debt cancelled)" : "Cash out",
                row.HandledBy ?? "—",
                $"-Rs {row.Refund:N2}"));
        }

        LoanActivity.Clear();
        foreach (var row in report.LoanActivity)
        {
            LoanActivity.Add(new LoanActivityDisplay(
                row.At?.ToString("hh:mm tt") ?? "—",
                row.Type.Label(),
                row.Type == LoanActivityType.Given,
                row.Borrower ?? "—",
                row.Phone ?? "—",
                row.Staff ?? "—",
                row.DueOn?.ToString("dd MMM yyyy") ?? "—",
                $"Rs {row.Amount:N2}",
                row.Remaining is { } rem ? $"Rs {rem:N2}" : "—",
                row.Status?.Label() ?? "—",
                row.Status is not null,
                row.Status == LoanStatus.Unpaid,
                row.Status == LoanStatus.Partial,
                row.Status == LoanStatus.Paid,
                row.Status == LoanStatus.Overdue));
        }

        StockInvoices.Clear();
        foreach (var row in report.StockInvoices)
        {
            StockInvoices.Add(new StockInvoiceDisplay(
                row.Name,
                row.CreatedAt.ToString("hh:mm tt"),
                row.ProductSummary,
                row.BatchCount,
                $"Rs {row.Cost:N2}"));
        }

        Expenses.Clear();
        foreach (var row in report.Expenses)
        {
            Expenses.Add(new ExpenseDisplay(row.Title, row.CategoryLabel, row.RecordedBy, $"Rs {row.Amount:N2}"));
        }

        HasCardInvoices = CardInvoices.Count > 0;
        HasReturns = Returns.Count > 0;
        HasLoanActivity = LoanActivity.Count > 0;
        HasStockInvoices = StockInvoices.Count > 0;
        HasExpenses = Expenses.Count > 0;
    }

    private static string Plural(string singular, string plural, int count) => count == 1 ? singular : plural;

    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
    }
}
