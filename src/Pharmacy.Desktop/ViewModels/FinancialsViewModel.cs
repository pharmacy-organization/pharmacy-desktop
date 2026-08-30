using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Financials;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One preset button in the period filter bar.</summary>
public sealed partial class FinancialPeriodOption(FinancialPeriod period) : ObservableObject
{
    public FinancialPeriod Period { get; } = period;

    public string Label { get; } = period.Label();

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

/// <summary>One row of the Top Products table.</summary>
public sealed record TopProductRow(string Name, int Units, string RevenueText)
{
    public static TopProductRow From(TopProduct p) => new(p.Name, p.Units, $"Rs {p.Revenue:N2}");
}

/// <summary>One row of the Outstanding to Suppliers table.</summary>
public sealed record SupplierOwedRow(string Name, string OutstandingText)
{
    public static SupplierOwedRow From(SupplierOwed s) => new(s.Name, $"Rs {s.Outstanding:N2}");
}

/// <summary>
/// The Financials report. Port of <c>dashboard/financials/index.blade.php</c>
/// — the period presets (plus a single custom date), the eleven KPI cards,
/// and the top-products / suppliers-owed tables. No search/sort/paging here;
/// unlike the admin listings this is a fixed, small report payload refetched
/// whole on every filter change, same as the web page reload.
/// </summary>
public sealed partial class FinancialsViewModel : ViewModelBase, IDisposable
{
    /// <summary>Extra access code gating this report, on top of the normal permission check. Matches <c>FinancialController::ACCESS_CODE</c> on the web side.</summary>
    private const string AccessCode = "12345";

    private readonly FinancialService _financials;
    private readonly UserSession _session;
    private readonly CancellationTokenSource _closing = new();

    public FinancialsViewModel(FinancialService financials, UserSession session)
    {
        _financials = financials;
        _session = session;

        PeriodOptions = new ObservableCollection<FinancialPeriodOption>(
            FinancialPeriods.All.Select(p => new FinancialPeriodOption(p)));

        foreach (var option in PeriodOptions)
        {
            option.IsActive = option.Period == FinancialPeriods.Default;
        }

        TopProducts = [];
        SuppliersOwed = [];

        IsUnlocked = _session.FinancialsUnlocked;

        if (IsUnlocked)
        {
            _ = LoadAsync();
        }
    }

    // ── access-code gate ─────────────────────────────────────────

    [ObservableProperty]
    public partial bool IsUnlocked { get; set; }

    [ObservableProperty]
    public partial string CodeInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? CodeError { get; set; }

    public bool HasCodeError => CodeError is not null;

    partial void OnCodeErrorChanged(string? value) => OnPropertyChanged(nameof(HasCodeError));

    [RelayCommand]
    private void Unlock()
    {
        if (CodeInput != AccessCode)
        {
            CodeError = "Incorrect code.";

            return;
        }

        CodeError = null;
        CodeInput = string.Empty;
        _session.FinancialsUnlocked = true;
        IsUnlocked = true;

        _ = LoadAsync();
    }

    public ObservableCollection<FinancialPeriodOption> PeriodOptions { get; }

    public ObservableCollection<TopProductRow> TopProducts { get; }

    public ObservableCollection<SupplierOwedRow> SuppliersOwed { get; }

    [ObservableProperty]
    public partial bool HasTopProducts { get; set; }

    [ObservableProperty]
    public partial bool HasSuppliersOwed { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial DateTime? CustomDate { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial bool IsCustomRange { get; set; }

    [ObservableProperty]
    public partial string RangeLabel { get; set; } = string.Empty;

    // ── KPI display strings ─────────────────────────────────────

    [ObservableProperty]
    public partial string RevenueValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string RevenueSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RevenueDeltaLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RevenueDeltaUp { get; set; }

    [ObservableProperty]
    public partial string OnlineValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string OnlineSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CogsValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string ExpensesValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string ExpensesSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProfitLabel { get; set; } = "Gross Profit";

    [ObservableProperty]
    public partial string ProfitValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string ProfitSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ProfitUp { get; set; } = true;

    [ObservableProperty]
    public partial string ProfitDeltaLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ProfitDeltaUp { get; set; }

    [ObservableProperty]
    public partial string DailyLabel { get; set; } = "Daily Profit";

    [ObservableProperty]
    public partial string DailyValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DailySub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DailyUp { get; set; } = true;

    [ObservableProperty]
    public partial string DailyDeltaLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DailyDeltaUp { get; set; }

    [ObservableProperty]
    public partial string DebtValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DebtSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DebtOwed { get; set; }

    [ObservableProperty]
    public partial string SuppliersValue { get; set; } = "0";

    [ObservableProperty]
    public partial string SuppliersSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SuppliersAddedLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool SuppliersAddedUp { get; set; }

    [ObservableProperty]
    public partial string ReceivablesValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string ReceivablesSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ReceivablesOwed { get; set; }

    [ObservableProperty]
    public partial string AvgSaleValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DiscountValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DiscountSub { get; set; } = string.Empty;

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private void SelectPeriod(FinancialPeriodOption option)
    {
        foreach (var item in PeriodOptions)
        {
            item.IsActive = ReferenceEquals(item, option);
        }

        IsCustomRange = false;
        _ = LoadAsync(ReportRange.FromPeriod(option.Period));
    }

    private bool CanApplyCustomDate => CustomDate is not null;

    [RelayCommand(CanExecute = nameof(CanApplyCustomDate))]
    private void ApplyCustomDate()
    {
        if (CustomDate is not { } date)
        {
            return;
        }

        foreach (var item in PeriodOptions)
        {
            item.IsActive = false;
        }

        IsCustomRange = true;
        var day = DateOnly.FromDateTime(date);
        _ = LoadAsync(ReportRange.Resolve(null, day, day));
    }

    [RelayCommand]
    private void ClearCustomDate()
    {
        IsCustomRange = false;
        CustomDate = DateTime.Now;

        foreach (var item in PeriodOptions)
        {
            item.IsActive = item.Period == FinancialPeriods.Default;
        }

        _ = LoadAsync(ReportRange.FromPeriod(FinancialPeriods.Default));
    }

    private async Task LoadAsync(ReportRange? range = null)
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var report = await _financials.ReportAsync(
                range ?? ReportRange.FromPeriod(FinancialPeriods.Default),
                _closing.Token);

            Apply(report);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the financial report. {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Apply(FinancialReport report)
    {
        var k = report.Kpis;
        RangeLabel = report.Range.Label;

        RevenueValue = $"Rs {k.Revenue:N2}";
        RevenueSub = $"{k.Transactions} transactions · {report.Range.Label}";
        RevenueDeltaLabel = report.RevenueDelta.Label;
        RevenueDeltaUp = report.RevenueDelta.Up;

        OnlineValue = $"Rs {k.Online:N2}";
        OnlineSub = $"Received via transfer · {report.Range.Label}";

        CogsValue = $"Rs {k.Cogs:N2}";

        ExpensesValue = $"Rs {k.Expenses:N2}";
        ExpensesSub = $"Daily expenses · {report.Range.Label}";

        ProfitUp = k.Profit >= 0;
        ProfitLabel = ProfitUp ? "Gross Profit" : "Gross Loss";
        ProfitValue = $"Rs {Math.Abs(k.Profit):N2}";
        ProfitSub = $"{k.Margin.ToString("0.0", CultureInfo.InvariantCulture)}% margin";
        ProfitDeltaLabel = report.ProfitDelta.Label;
        ProfitDeltaUp = report.ProfitDelta.Up;

        var dp = report.DailyProfit;
        DailyUp = dp.Value >= 0;
        DailyLabel = DailyUp ? "Daily Profit" : "Daily Loss";
        DailyValue = $"Rs {Math.Abs(dp.Value):N2}";
        DailySub = $"Today · Rs {dp.Revenue:N2} sales · vs yesterday";
        DailyDeltaLabel = dp.Delta.Label;
        DailyDeltaUp = dp.Delta.Up;

        DebtOwed = report.Debt.Outstanding > 0;
        DebtValue = $"Rs {report.Debt.Outstanding:N2}";
        DebtSub = $"{report.Debt.UnpaidRecords} bills · {report.Debt.Suppliers} suppliers";

        SuppliersValue = k.Suppliers.ToString(CultureInfo.InvariantCulture);
        SuppliersSub = $"Active vendors · {k.SuppliersAdded} added this month";
        SuppliersAddedUp = k.SuppliersAdded > 0;
        SuppliersAddedLabel = (k.SuppliersAdded > 0 ? "+" : string.Empty) + k.SuppliersAdded;

        ReceivablesOwed = k.Receivables > 0;
        ReceivablesValue = $"Rs {k.Receivables:N2}";
        ReceivablesSub = $"Pay-later dues · {k.ReceivableCustomers} {(k.ReceivableCustomers == 1 ? "customer" : "customers")}";

        AvgSaleValue = $"Rs {k.AvgSale:N2}";

        DiscountValue = $"Rs {k.Discount:N2}";
        DiscountSub = $"Tax collected Rs {k.Tax:N2}";

        TopProducts.Clear();
        foreach (var row in report.TopProducts)
        {
            TopProducts.Add(TopProductRow.From(row));
        }

        SuppliersOwed.Clear();
        foreach (var row in report.SuppliersOwed)
        {
            SuppliersOwed.Add(SupplierOwedRow.From(row));
        }

        HasTopProducts = TopProducts.Count > 0;
        HasSuppliersOwed = SuppliersOwed.Count > 0;
    }

    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
    }
}
