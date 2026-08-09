using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Core.Auth;
using Pharmacy.Desktop.ViewModels.Navigation;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// The dashboard shell: sidebar + topbar + content host. Port of
/// dashboard/layout.blade.php. Sidebar entries are filtered by the same
/// permission keys the Blade @can directives use, so a helper sees exactly
/// what they see on the web.
/// </summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    private readonly AuthenticatedUser _user;
    private readonly IServiceProvider _services;

    public ShellViewModel(IServiceProvider services, AuthenticatedUser user)
    {
        _services = services;
        _user = user;
        Nav = new ObservableCollection<NavNode>(BuildNav(user));

        var first = Nav.OfType<NavLink>().FirstOrDefault();

        if (first is not null)
        {
            Select(first);
        }
    }

    /// <summary>Raised when the user logs out; the root view model swaps back to login.</summary>
    public event Action? SignedOut;

    public ObservableCollection<NavNode> Nav { get; }

    public string UserName => _user.Name;

    public string UserRole => _user.PrimaryRole;

    public string UserInitial => _user.Initial;

    public bool CanOpenPos => _user.Can("sales.create");

    [ObservableProperty]
    public partial NavLink? Selected { get; set; }

    /// <summary>
    /// The page for the selected nav entry, or <c>null</c> while that screen is
    /// still unported — the view falls back to a placeholder card then.
    /// </summary>
    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial string Heading { get; set; } = "Dashboard";

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>
    /// Unread notification count for the topbar bell. Left at zero until the
    /// notifications feature is ported; the badge hides itself when it is zero.
    /// </summary>
    [ObservableProperty]
    public partial int UnreadNotifications { get; set; }

    public bool HasUnreadNotifications => UnreadNotifications > 0;

    partial void OnUnreadNotificationsChanged(int value) =>
        OnPropertyChanged(nameof(HasUnreadNotifications));

    [RelayCommand]
    private void Navigate(NavLink link) => Select(link);

    [RelayCommand]
    private void ToggleGroup(NavGroup group) => group.IsExpanded = !group.IsExpanded;

    [RelayCommand]
    private void SignOut() => SignedOut?.Invoke();

    private void Select(NavLink link)
    {
        foreach (var item in AllLinks())
        {
            item.IsActive = ReferenceEquals(item, link);
        }

        // Opening a child keeps its group open, matching the `open` attribute
        // the Blade layout stamps on an active <details>.
        foreach (var group in Nav.OfType<NavGroup>())
        {
            if (group.Children.Contains(link))
            {
                group.IsExpanded = true;
            }
        }

        Selected = link;
        Heading = link.Title;

        // The outgoing page may own a poll timer or an in-flight query, so it
        // is disposed before the new one takes its place.
        (CurrentPage as IDisposable)?.Dispose();
        CurrentPage = CreatePage(link.Key);
    }

    /// <summary>
    /// Resolves a nav key to its page. Unported keys return <c>null</c>; add a
    /// case here as each screen lands.
    /// </summary>
    private ViewModelBase? CreatePage(string key)
    {
        switch (key)
        {
            case "dashboard":
                var dashboard = _services.GetRequiredService<DashboardViewModel>();
                dashboard.NavigationRequested += NavigateTo;
                return dashboard;

            case "categories":
                return _services.GetRequiredService<CategoriesViewModel>();

            case "companies":
                return _services.GetRequiredService<CompaniesViewModel>();

            case "formulas":
                return _services.GetRequiredService<FormulasViewModel>();

            case "products":
                return _services.GetRequiredService<ProductsViewModel>();

            case "stock-invoices":
                return _services.GetRequiredService<StockInvoicesViewModel>();

            case "inventory":
                return _services.GetRequiredService<InventoryViewModel>();

            case "sales":
                return _services.GetRequiredService<SalesViewModel>();

            case "purchases":
                return _services.GetRequiredService<PurchasesViewModel>();

            case "customers":
                return _services.GetRequiredService<CustomersViewModel>();

            case "suppliers":
                return _services.GetRequiredService<SuppliersViewModel>();

            case "expiry":
                return _services.GetRequiredService<ExpiryViewModel>();

            case "financials":
                return _services.GetRequiredService<FinancialsViewModel>();

            case "reports.discounts":
                return _services.GetRequiredService<DiscountReportViewModel>();

            case "reports.daily":
                return _services.GetRequiredService<DailyReportViewModel>();

            case "loans":
                return _services.GetRequiredService<LoansViewModel>();

            case "users":
                return _services.GetRequiredService<UsersViewModel>();

            case "roles":
                return _services.GetRequiredService<RolesViewModel>();

            case "staff":
                return _services.GetRequiredService<StaffViewModel>();

            case "discounts":
                return _services.GetRequiredService<DiscountsViewModel>();

            case "expenses":
                return _services.GetRequiredService<ExpensesViewModel>();

            case "searches":
                return _services.GetRequiredService<SearchInsightsViewModel>();

            default:
                return null;
        }
    }

    /// <summary>Lets a page ask the shell to move to another nav entry by key.</summary>
    private void NavigateTo(string key)
    {
        var link = AllLinks().FirstOrDefault(l => l.Key == key);

        if (link is not null)
        {
            Select(link);
        }
    }

    private IEnumerable<NavLink> AllLinks() =>
        Nav.SelectMany(node => node switch
        {
            NavLink link => [link],
            NavGroup group => group.Children,
            _ => Array.Empty<NavLink>(),
        });

    /// <summary>
    /// Same order and same permission gates as the Blade sidebar. When a
    /// permission is added to config/permissions.php on the web side, add the
    /// matching entry here.
    /// </summary>
    private static List<NavNode> BuildNav(AuthenticatedUser user)
    {
        var nav = new List<NavNode>
        {
            new NavLink { Key = "dashboard", Title = "Dashboard", IconKey = "IconDashboard" },
        };

        void Link(string permission, string key, string title, string icon)
        {
            if (user.Can(permission))
            {
                nav.Add(new NavLink { Key = key, Title = title, IconKey = icon });
            }
        }

        Link("categories.view", "categories", "Categories", "IconCategories");
        Link("companies.view", "companies", "Companies", "IconCompanies");
        Link("formulas.view", "formulas", "Formulas", "IconFormulas");
        Link("products.view", "products", "Products", "IconProducts");
        Link("products.quantities", "stock-invoices", "Invoices", "IconInvoices");
        Link("inventory.view", "inventory", "Inventory", "IconInventory");
        Link("sales.create", "pos", "Sales & POS", "IconPos");
        Link("sales.view", "sales", "Sales & Orders", "IconSales");
        Link("customers.view", "customers", "Credit Customers", "IconCustomers");
        Link("suppliers.view", "suppliers", "Suppliers", "IconSuppliers");
        Link("purchases.view", "purchases", "Purchases", "IconPurchases");
        Link("products.expiry", "expiry", "Expiry Management", "IconExpiry");

        // Reports group — shown when either of its two permissions is held.
        var reports = new List<NavLink>();

        if (user.Can("reports.view"))
        {
            reports.Add(new NavLink { Key = "financials", Title = "Financial Report", IconKey = "IconFinancial" });
            reports.Add(new NavLink { Key = "reports.discounts", Title = "Discount Report", IconKey = "IconDiscountReport" });
            reports.Add(new NavLink { Key = "reports.daily", Title = "Daily Report", IconKey = "IconDailyReport" });
        }

        if (user.Can("loans.view"))
        {
            reports.Add(new NavLink { Key = "loans", Title = "Loans", IconKey = "IconLoans" });
        }

        if (reports.Count > 0)
        {
            nav.Add(new NavGroup { Title = "Reports", IconKey = "IconReports", Children = reports });
        }

        Link("discounts.view", "discounts", "Discounts", "IconDiscounts");
        Link("expenses.view", "expenses", "Daily Expenses", "IconExpenses");
        Link("searches.view", "searches", "Search Insights", "IconSearch");

        // User management group.
        var users = new List<NavLink>();

        if (user.Can("users.view"))
        {
            users.Add(new NavLink { Key = "users", Title = "Users", IconKey = "IconUsers" });
        }

        // The web app also shows Staff Management to anyone with manageable
        // roles (Access::manageableRoles). That guard is not ported yet, so
        // this is gated on users.view alone — revisit with the access-control
        // port and widen it then.
        if (user.Can("users.view"))
        {
            users.Add(new NavLink { Key = "staff", Title = "Staff Management", IconKey = "IconStaff" });
        }

        if (user.Can("roles.manage"))
        {
            users.Add(new NavLink { Key = "roles", Title = "Roles & Permissions", IconKey = "IconRoles" });
        }

        if (users.Count > 0)
        {
            nav.Add(new NavGroup { Title = "User Management", IconKey = "IconUsers", Children = users });
        }

        nav.Add(new NavLink { Key = "settings", Title = "Settings", IconKey = "IconSettings" });

        return nav;
    }
}
