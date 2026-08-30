using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Core.Sales;
using Pharmacy.Data;
using Pharmacy.Desktop.Services;
using Pharmacy.Desktop.ViewModels;

namespace Pharmacy.Desktop;

/// <summary>
/// Composition root. Reads appsettings.json (placeholders, committed) and
/// then appsettings.Local.json (real credentials, gitignored) so a checkout
/// never carries a working connection string.
/// </summary>
public static class AppHost
{
    private static IServiceProvider? _services;

    public static IServiceProvider Services =>
        _services ?? throw new InvalidOperationException(
            $"{nameof(AppHost)}.{nameof(Build)} has not been called yet.");

    public static void Build()
    {
        var baseDir = AppContext.BaseDirectory;

        var config = new ConfigurationBuilder()
            .SetBasePath(baseDir)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Local.json", optional: true)
            .AddEnvironmentVariables("PHARMACY_")
            .Build();

        var connectionString = config.GetConnectionString("Pharmacy")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Pharmacy is missing. Copy appsettings.json to "
                + "appsettings.Local.json and fill in the MariaDB credentials.");

        if (connectionString.Contains("REPLACE_ME", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Pharmacy still holds placeholders. Fill in "
                + Path.Combine(baseDir, "appsettings.Local.json") + ".");
        }

        var services = new ServiceCollection();
        services.AddPharmacyData(connectionString);

        services.AddSingleton(BuildReceiptSettings(config));
        services.AddSingleton<ReceiptPrinterService>();

        services.AddSingleton<UserSession>();
        services.AddSingleton<FilePickerService>();
        services.AddSingleton<MainViewModel>();

        // Transient: a fresh login screen after logout, with no stale
        // email/error left from the previous cashier.
        services.AddTransient<LoginViewModel>();

        // Transient too — the shell disposes a page when navigating away, so a
        // singleton would hand back a disposed instance on the way back.
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<CategoriesViewModel>();
        services.AddTransient<CompaniesViewModel>();
        services.AddTransient<FormulasViewModel>();
        services.AddTransient<ProductsViewModel>();
        services.AddTransient<StockInvoicesViewModel>();
        services.AddTransient<InventoryViewModel>();
        services.AddTransient<SalesViewModel>();
        services.AddTransient<PosViewModel>();
        services.AddTransient<PurchasesViewModel>();
        services.AddTransient<CustomersViewModel>();
        services.AddTransient<SuppliersViewModel>();
        services.AddTransient<ExpiryViewModel>();
        services.AddTransient<FinancialsViewModel>();
        services.AddTransient<DiscountReportViewModel>();
        services.AddTransient<DailyReportViewModel>();
        services.AddTransient<LoansViewModel>();
        services.AddTransient<UsersViewModel>();
        services.AddTransient<RolesViewModel>();
        services.AddTransient<StaffViewModel>();
        services.AddTransient<DiscountsViewModel>();
        services.AddTransient<ExpensesViewModel>();
        services.AddTransient<SearchInsightsViewModel>();
        services.AddTransient<NotificationsViewModel>();
        services.AddTransient<StockQuantityViewModel>();
        services.AddTransient<ProductImportViewModel>();
        services.AddTransient<ProductBatchCreateViewModel>();

        _services = services.BuildServiceProvider();
    }

    /// <summary>
    /// Shop identity for receipts, from the <c>Pharmacy</c> config section —
    /// desktop's equivalent of the web app's <c>config/pharmacy.php</c>.
    /// Defaults match that file's so an unconfigured install prints the same
    /// receipt.
    /// </summary>
    private static ReceiptSettings BuildReceiptSettings(IConfiguration config)
    {
        var section = config.GetSection("Pharmacy");
        var d = ReceiptSettings.Default;

        var notes = section.GetSection("ReceiptNotes").GetChildren()
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToArray();

        return new ReceiptSettings(
            section["Name"] ?? d.ShopName,
            section["TaglineAscii"] ?? "Aap Ki Sehat, Hamari Tarjeeh",
            section["Address"] ?? "Kasur Bypass near Sua-a-Asal Gol Chakkar Raiwind",
            section["Phone"] ?? "0324-5005536",
            notes!,
            section["ReceiptFooter"] ?? d.ReceiptFooter,
            section["PrinterName"]);
    }
}
