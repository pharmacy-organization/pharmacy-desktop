using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Core.Access;
using Pharmacy.Core.Auth;
using Pharmacy.Core.Catalog;
using Pharmacy.Core.Customers;
using Pharmacy.Core.Dashboard;
using Pharmacy.Core.Discounts;
using Pharmacy.Core.Expenses;
using Pharmacy.Core.Expiry;
using Pharmacy.Core.Financials;
using Pharmacy.Core.Inventory;
using Pharmacy.Core.Loans;
using Pharmacy.Core.Notifications;
using Pharmacy.Core.Purchases;
using Pharmacy.Core.Reports;
using Pharmacy.Core.Sales;
using Pharmacy.Core.Searches;
using Pharmacy.Core.Stock;
using Pharmacy.Core.Suppliers;
using Pharmacy.Data.Context;
using Pharmacy.Data.Repositories;

namespace Pharmacy.Data;

public static class DependencyInjection
{
    /// <summary>
    /// The MariaDB version the schema is scaffolded against. Pinned rather
    /// than auto-detected so startup does not pay a round-trip and so the
    /// generated SQL is deterministic across machines.
    /// </summary>
    public static readonly MariaDbServerVersion ServerVersion = new(new Version(10, 11, 14));

    /// <summary>
    /// Registers <see cref="PharmacyDbContext"/> against the shared MariaDB
    /// instance that also backs the Laravel web app.
    ///
    /// The Laravel side owns the schema: it runs the migrations, this side
    /// only reads and writes rows. Never add EF migrations to this project —
    /// re-run the scaffold instead after a Laravel migration.
    /// </summary>
    public static IServiceCollection AddPharmacyData(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContextFactory<PharmacyDbContext>(options =>
            options.UseMySql(connectionString, ServerVersion, mySql =>
            {
                // A till on shop wifi drops packets; retry the transient ones
                // rather than surfacing them to the cashier mid-sale.
                mySql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(2), null);
            }));

        services.AddSingleton<IUserAuthRepository, UserAuthRepository>();
        services.AddSingleton<AuthService>();

        services.AddSingleton<IFinancialRepository, FinancialRepository>();
        services.AddSingleton<FinancialService>();

        services.AddSingleton<IDashboardRepository, DashboardRepository>();
        services.AddSingleton<DashboardService>();

        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<CategoryService>();

        services.AddSingleton<ICompanyRepository, CompanyRepository>();
        services.AddSingleton<CompanyService>();

        services.AddSingleton<IFormulaRepository, FormulaRepository>();
        services.AddSingleton<FormulaService>();

        services.AddSingleton<IProductRepository, ProductRepository>();
        services.AddSingleton<ProductService>();
        services.AddSingleton<ProductBatchCreateService>();

        services.AddSingleton<IStockInvoiceRepository, StockInvoiceRepository>();
        services.AddSingleton<StockInvoiceService>();

        services.AddSingleton<IInventoryRepository, InventoryRepository>();
        services.AddSingleton<InventoryService>();

        services.AddSingleton<ISaleRepository, SaleRepository>();
        services.AddSingleton<SaleService>();

        services.AddSingleton<IPurchaseRepository, PurchaseRepository>();
        services.AddSingleton<PurchaseService>();

        services.AddSingleton<ICustomerRepository, CustomerRepository>();
        services.AddSingleton<CustomerService>();

        services.AddSingleton<ISupplierRepository, SupplierRepository>();
        services.AddSingleton<SupplierService>();

        services.AddSingleton<IExpiryRepository, ExpiryRepository>();
        services.AddSingleton<ExpiryService>();

        services.AddSingleton<IDiscountReportRepository, DiscountReportRepository>();
        services.AddSingleton<DiscountReportService>();

        services.AddSingleton<IDailyReportRepository, DailyReportRepository>();
        services.AddSingleton<DailyReportService>();

        services.AddSingleton<ILoanRepository, LoanRepository>();
        services.AddSingleton<LoanService>();

        services.AddSingleton<IAccessRepository, AccessRepository>();
        services.AddSingleton<AccessService>();

        services.AddSingleton<IDiscountRepository, DiscountRepository>();
        services.AddSingleton<DiscountService>();

        services.AddSingleton<IExpenseRepository, ExpenseRepository>();
        services.AddSingleton<ExpenseService>();

        services.AddSingleton<ISearchRepository, SearchRepository>();
        services.AddSingleton<SearchService>();

        services.AddSingleton<INotificationRepository, NotificationRepository>();
        services.AddSingleton<NotificationService>();

        services.AddSingleton<IStockQuantityRepository, StockQuantityRepository>();
        services.AddSingleton<StockQuantityService>();

        services.AddSingleton<IImportProductsRepository, ImportProductsRepository>();
        services.AddSingleton<ImportProductsService>();

        return services;
    }
}
