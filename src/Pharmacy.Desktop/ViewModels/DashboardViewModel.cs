using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Dashboard;
using Pharmacy.Desktop.Controls;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// The dashboard page: greeting hero, monthly review line chart, inventory
/// doughnut and the administration shortcuts. Port of
/// resources/views/dashboard/index.blade.php.
/// </summary>
public sealed partial class DashboardViewModel : ViewModelBase, IDisposable
{
    /// <summary>The web page re-fetches its metrics on this cadence (REFRESH_MS).</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Chart.js palettes from the Blade template — SERIES for the three lines,
    /// PIE for the doughnut. Deliberately not theme tokens: they are the
    /// chart's own colours on the web too, and changing them here alone would
    /// make the two dashboards disagree at a glance.
    /// </summary>
    private static readonly Color[] SeriesColors =
    [
        Color.Parse("#0ea5e9"),
        Color.Parse("#10b981"),
        Color.Parse("#f59e0b"),
    ];

    private static readonly Color[] PieColors =
    [
        Color.Parse("#0ea5e9"),
        Color.Parse("#10b981"),
        Color.Parse("#f59e0b"),
        Color.Parse("#8b5cf6"),
        Color.Parse("#ef4444"),
    ];

    private readonly DashboardService _dashboard;
    private readonly DispatcherTimer _timer;
    private readonly CancellationTokenSource _closing = new();

    public DashboardViewModel(DashboardService dashboard, UserSession session)
    {
        _dashboard = dashboard;

        var user = session.Current;

        Greeting = $"{TimeOfDayGreeting(DateTime.Now)}, {user.Name} 👋";
        CanManageUsers = user.Can("users.view");

        // The web app also opens this to anyone with manageable roles
        // (Access::manageableRoles). That guard is not ported yet, so it is
        // gated on users.view alone — same deviation the sidebar carries.
        CanManageAccess = user.Can("users.view");

        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += (_, _) => _ = RefreshAsync();
        _timer.Start();

        _ = RefreshAsync();
    }

    /// <summary>Raised when an administration shortcut is clicked; the shell selects that nav entry.</summary>
    public event Action<string>? NavigationRequested;

    public string Greeting { get; }

    public bool CanManageUsers { get; }

    public bool CanManageAccess { get; }

    public bool ShowAdministration => CanManageUsers || CanManageAccess;

    [ObservableProperty]
    public partial IReadOnlyList<ChartSeries> MonthlySeries { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> MonthLabels { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ChartSlice> InventorySlices { get; set; } = [];

    public bool HasInventory => InventorySlices.Count > 0;

    partial void OnInventorySlicesChanged(IReadOnlyList<ChartSlice> value) =>
        OnPropertyChanged(nameof(HasInventory));

    /// <summary>
    /// Set when the database cannot be reached. The web page swallows a failed
    /// poll silently because the last render is still on screen; here the till
    /// may have been showing stale numbers for a while, so it says so.
    /// </summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [RelayCommand]
    private void OpenUsers() => NavigationRequested?.Invoke("users");

    [RelayCommand]
    private void OpenStaff() => NavigationRequested?.Invoke("staff");

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            var metrics = await _dashboard.MetricsAsync(_closing.Token);

            MonthLabels = metrics.Chart.Select(p => p.Label).ToList();

            // Whole new lists rather than in-place edits: the chart controls
            // observe the property, not the collection.
            MonthlySeries =
            [
                Line("Revenue", 0, metrics.Chart.Select(p => p.Revenue)),
                Line("Profit", 1, metrics.Chart.Select(p => p.Profit)),
                Line("Expenses", 2, metrics.Chart.Select(p => p.Expenses)),
            ];

            InventorySlices = metrics.Inventory
                .Select((slice, i) => new ChartSlice
                {
                    Label = slice.Category,
                    // Chart.js wraps a short backgroundColor array by index.
                    Color = PieColors[i % PieColors.Length],
                    Value = slice.Units,
                })
                .ToList();

            ErrorMessage = null;
        }
        catch (OperationCanceledException)
        {
            // Navigated away mid-request; nothing to report.
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not refresh dashboard metrics. {ex.Message}";
        }
    }

    private static ChartSeries Line(string label, int index, IEnumerable<decimal> values) => new()
    {
        Label = label,
        Color = SeriesColors[index],
        Values = values.Select(v => (double)v).ToList(),
    };

    /// <summary>Same cutoffs as the Blade template's inline greeting.</summary>
    private static string TimeOfDayGreeting(DateTime moment) => moment.Hour switch
    {
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening",
    };

    public void Dispose()
    {
        _timer.Stop();
        _closing.Cancel();
        _closing.Dispose();
    }
}
