namespace Pharmacy.Core.Access;

/// <summary>One permission key + its display label within a catalog group.</summary>
public sealed record PermissionEntry(string Key, string Label);

/// <summary>One category of the permission-matrix UI.</summary>
public sealed record PermissionGroup(string Name, IReadOnlyList<PermissionEntry> Permissions);

/// <summary>
/// Port of <c>config/permissions.php</c>'s <c>catalog</c> array — the single
/// source of truth for every permission in the app, grouped by category for
/// the Staff permission-matrix screen. Keep this in lockstep with the web
/// config file; add a permission there first, then here.
/// </summary>
public static class PermissionCatalog
{
    public static readonly IReadOnlyList<PermissionGroup> Groups =
    [
        new("Dashboard", [
            new("dashboard.view", "View the dashboard"),
        ]),
        new("Inventory", [
            new("inventory.view", "View inventory report"),
            new("medicines.view", "View medicines"),
            new("medicines.create", "Add medicines"),
            new("medicines.update", "Edit medicines"),
            new("medicines.delete", "Delete medicines"),
        ]),
        new("Sales", [
            new("sales.view", "View sales"),
            new("sales.create", "Record a sale"),
            new("sales.refund", "Process sale returns / refunds"),
        ]),
        new("Credit customers", [
            new("customers.view", "View credit customers & ledgers"),
            new("customers.manage", "Record customer dues payments"),
        ]),
        new("Prescriptions", [
            new("prescriptions.view", "View prescriptions"),
            new("prescriptions.dispense", "Dispense prescriptions"),
        ]),
        new("Reports", [
            new("reports.view", "View reports"),
        ]),
        new("Search insights", [
            new("searches.view", "View failed product searches"),
            new("searches.delete", "Delete failed-search records"),
        ]),
        new("Expenses", [
            new("expenses.view", "View expenses"),
            new("expenses.create", "Add expenses"),
            new("expenses.update", "Edit expenses"),
            new("expenses.delete", "Delete expenses"),
        ]),
        new("Discounts", [
            new("discounts.view", "View discounts"),
            new("discounts.create", "Add discounts"),
            new("discounts.update", "Edit / enable / disable discounts"),
            new("discounts.delete", "Delete discounts"),
        ]),
        new("Loans", [
            new("loans.view", "View borrowers & loan ledgers"),
            new("loans.create", "Record money lent"),
            new("loans.manage", "Record loan repayments"),
            new("loans.delete", "Delete borrowers / loans"),
        ]),
        new("Catalog", [
            new("categories.view", "View categories"),
            new("categories.create", "Add categories"),
            new("categories.update", "Edit categories"),
            new("categories.delete", "Delete categories"),
            new("companies.view", "View companies"),
            new("companies.create", "Add companies"),
            new("companies.update", "Edit companies"),
            new("companies.delete", "Delete companies"),
            new("formulas.view", "View formulas"),
            new("formulas.create", "Add formulas"),
            new("formulas.update", "Edit formulas"),
            new("products.view", "View products"),
            new("products.create", "Add products"),
            new("products.import", "Bulk-import products"),
            new("products.update", "Edit products"),
            new("products.delete", "Delete products"),
            new("products.expiry", "Manage product expiry"),
            new("products.quantities", "Add stock quantities to products"),
        ]),
        new("Suppliers", [
            new("suppliers.view", "View suppliers"),
            new("suppliers.create", "Add suppliers"),
            new("suppliers.update", "Edit suppliers"),
            new("suppliers.delete", "Delete suppliers"),
        ]),
        new("Purchases", [
            new("purchases.view", "View purchase invoices"),
            new("purchases.create", "Create purchase invoices"),
            new("purchases.update", "Edit purchase invoices"),
        ]),
        new("Access control", [
            new("users.view", "View users"),
            new("users.manage", "Create users & assign roles"),
            new("roles.manage", "Create roles & permissions"),
            new("access.manage_pharmacist", "Define pharmacist access"),
            new("access.manage_helper", "Define helper access"),
        ]),
    ];

    /// <summary>Every permission key in the catalog, flattened. Port of <c>Access::allPermissions()</c>.</summary>
    public static IReadOnlyList<string> AllKeys { get; } =
        Groups.SelectMany(g => g.Permissions).Select(p => p.Key).ToList();
}
