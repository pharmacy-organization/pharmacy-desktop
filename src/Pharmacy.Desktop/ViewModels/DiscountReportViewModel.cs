using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Discounts;
using Pharmacy.Core.Enums;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One preset button in the period filter bar.</summary>
public sealed partial class DiscountPeriodOption(FinancialPeriod period) : ObservableObject
{
    public FinancialPeriod Period { get; } = period;

    public string Label { get; } = period.Label();

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

public sealed record DiscountDailyDisplay(string Date, int Orders, string DiscountText);

public sealed record DiscountMonthlyDisplay(string Month, int Orders, string DiscountText);

public sealed record DiscountOrderDisplay(
    string Reference,
    string When,
    string Cashier,
    string TypeLabel,
    string SubtotalText,
    string DiscountText,
    string TotalText);

/// <summary>
/// The Discount Report. Port of <c>dashboard/reports/discounts.blade.php</c>
/// — a period selector, four KPI cards, per-day/per-month breakdowns and the
/// discounted orders list (capped at 100, newest first).
/// </summary>
public sealed partial class DiscountReportViewModel : ViewModelBase, IDisposable
{
    private readonly DiscountReportService _reports;
    private readonly CancellationTokenSource _closing = new();

    public DiscountReportViewModel(DiscountReportService reports)
    {
        _reports = reports;

        PeriodOptions = new ObservableCollection<DiscountPeriodOption>(
            FinancialPeriods.All.Select(p => new DiscountPeriodOption(p)));

        foreach (var option in PeriodOptions)
        {
            option.IsActive = option.Period == FinancialPeriods.Default;
        }

        Daily = [];
        Monthly = [];
        Orders = [];

        _ = LoadAsync(FinancialPeriods.Default);
    }

    public ObservableCollection<DiscountPeriodOption> PeriodOptions { get; }

    public ObservableCollection<DiscountDailyDisplay> Daily { get; }

    public ObservableCollection<DiscountMonthlyDisplay> Monthly { get; }

    public ObservableCollection<DiscountOrderDisplay> Orders { get; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial bool HasDaily { get; set; }

    [ObservableProperty]
    public partial bool HasMonthly { get; set; }

    [ObservableProperty]
    public partial bool HasOrders { get; set; }

    [ObservableProperty]
    public partial string DiscountValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DiscountSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OrdersValue { get; set; } = "0";

    [ObservableProperty]
    public partial string OrdersSub { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RateValue { get; set; } = "0.0%";

    [ObservableProperty]
    public partial string FixedValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string ByTypeSub { get; set; } = string.Empty;

    [RelayCommand]
    private void SelectPeriod(DiscountPeriodOption option)
    {
        foreach (var item in PeriodOptions)
        {
            item.IsActive = ReferenceEquals(item, option);
        }

        _ = LoadAsync(option.Period);
    }

    private async Task LoadAsync(FinancialPeriod period)
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var report = await _reports.ReportAsync(period, _closing.Token);
            Apply(report);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the discount report. {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Apply(DiscountReport report)
    {
        var k = report.Kpis;
        var periodLabel = report.Period.Label();

        DiscountValue = $"Rs {k.Discount:N2}";
        DiscountSub = periodLabel;

        OrdersValue = k.Orders.ToString(CultureInfo.InvariantCulture);
        OrdersSub = $"Avg Rs {k.Avg:N2} per order";

        RateValue = $"{k.Rate.ToString("0.0", CultureInfo.InvariantCulture)}%";

        FixedValue = $"Rs {k.Fixed:N2}";
        ByTypeSub = $"Rs {k.Percent:N2} percentage · Rs {k.Line:N2} per-line";

        Daily.Clear();
        foreach (var row in report.Daily)
        {
            Daily.Add(new DiscountDailyDisplay(
                row.Date.ToString("dd MMM yyyy"),
                row.Orders,
                $"Rs {row.Discount:N2}"));
        }

        Monthly.Clear();
        foreach (var row in report.Monthly)
        {
            Monthly.Add(new DiscountMonthlyDisplay(
                new DateOnly(row.Year, row.Month, 1).ToString("MMM yyyy"),
                row.Orders,
                $"Rs {row.Discount:N2}"));
        }

        Orders.Clear();
        foreach (var row in report.Orders)
        {
            Orders.Add(new DiscountOrderDisplay(
                row.Reference,
                row.CreatedAt.ToString("dd MMM yyyy, hh:mm tt"),
                row.CashierName ?? "—",
                TypeLabel(row),
                $"Rs {row.Subtotal:N2}",
                $"Rs {row.TotalDiscount:N2}",
                $"Rs {row.Total:N2}"));
        }

        HasDaily = Daily.Count > 0;
        HasMonthly = Monthly.Count > 0;
        HasOrders = Orders.Count > 0;
    }

    /// <summary>Port of the type cell logic in <c>reports/discounts.blade.php</c>.</summary>
    private static string TypeLabel(DiscountOrderRow row)
    {
        var lineSuffix = row.LineDiscount > 0 ? " + line" : string.Empty;

        if (row.DiscountAmount <= 0 && row.LineDiscount > 0)
        {
            return "Per-line";
        }

        return row.DiscountType == "percent"
            ? row.DiscountValue.ToString("0.##", CultureInfo.InvariantCulture) + "%" + lineSuffix
            : "Fixed" + lineSuffix;
    }

    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
    }
}
