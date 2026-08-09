namespace Pharmacy.Core.Enums;

/// <summary>Port of the web app's <c>App\Enums\ExpenseCategory</c> — spending bucket for a daily expense.</summary>
public enum ExpenseCategory
{
    Rent,
    Utilities,
    Salaries,
    Inventory,
    Maintenance,
    Transport,
    Marketing,
    Other,
}

public static class ExpenseCategories
{
    public static readonly IReadOnlyList<ExpenseCategory> All =
    [
        ExpenseCategory.Rent,
        ExpenseCategory.Utilities,
        ExpenseCategory.Salaries,
        ExpenseCategory.Inventory,
        ExpenseCategory.Maintenance,
        ExpenseCategory.Transport,
        ExpenseCategory.Marketing,
        ExpenseCategory.Other,
    ];

    public const ExpenseCategory Default = ExpenseCategory.Other;

    public static string Value(this ExpenseCategory category) => category switch
    {
        ExpenseCategory.Rent => "rent",
        ExpenseCategory.Utilities => "utilities",
        ExpenseCategory.Salaries => "salaries",
        ExpenseCategory.Inventory => "inventory",
        ExpenseCategory.Maintenance => "maintenance",
        ExpenseCategory.Transport => "transport",
        ExpenseCategory.Marketing => "marketing",
        ExpenseCategory.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    public static ExpenseCategory Parse(string value) => value switch
    {
        "rent" => ExpenseCategory.Rent,
        "utilities" => ExpenseCategory.Utilities,
        "salaries" => ExpenseCategory.Salaries,
        "inventory" => ExpenseCategory.Inventory,
        "maintenance" => ExpenseCategory.Maintenance,
        "transport" => ExpenseCategory.Transport,
        "marketing" => ExpenseCategory.Marketing,
        _ => ExpenseCategory.Other,
    };

    public static string Label(this ExpenseCategory category)
    {
        var value = category.Value();

        return char.ToUpperInvariant(value[0]) + value[1..];
    }
}
