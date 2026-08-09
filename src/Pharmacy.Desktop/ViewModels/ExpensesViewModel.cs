using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Expenses;
using Pharmacy.Core.Financials;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One preset button in the period filter bar.</summary>
public sealed partial class ExpensePeriodOption(FinancialPeriod period) : ObservableObject
{
    public FinancialPeriod Period { get; } = period;

    public string Label { get; } = period.Label();

    [ObservableProperty]
    public partial bool IsActive { get; set; }
}

/// <summary>One expense category option in the editor's picker.</summary>
public sealed record ExpenseCategoryOption(ExpenseCategory Category, string Label);

/// <summary>One listing row, wrapped for display.</summary>
public sealed class ExpenseListItem(ExpenseRow row)
{
    public ExpenseRow Row { get; } = row;

    public ulong Id => Row.Id;

    public string Title => Row.Title;

    public string CategoryLabel => Row.Category.Label();

    public string AmountText => "Rs " + Row.Amount.ToString("N2", CultureInfo.InvariantCulture);

    public string SpentOnText => Row.SpentOn.ToString("dd MMM yyyy");

    public string RecordedBy => Row.RecordedBy;
}

/// <summary>
/// The daily expenses register. Port of <c>dashboard/expenses/index.blade.php</c>
/// — a period selector, three summary figures and the expense list with a
/// create/edit modal, the way <see cref="CategoriesViewModel"/> folds the
/// web's separate create/edit forms into one.
/// </summary>
public sealed partial class ExpensesViewModel : ListingViewModel<ExpenseListItem>
{
    private readonly ExpenseService _expenses;
    private readonly UserSession _session;

    private ReportRange _range = ReportRange.FromPeriod(FinancialPeriods.Default);

    public ExpensesViewModel(ExpenseService expenses, UserSession session)
    {
        _expenses = expenses;
        _session = session;

        var user = session.Current;

        CanCreate = user.Can("expenses.create");
        CanUpdate = user.Can("expenses.update");
        CanDelete = user.Can("expenses.delete");

        PeriodOptions = new ObservableCollection<ExpensePeriodOption>(
            FinancialPeriods.All.Select(p => new ExpensePeriodOption(p)));

        foreach (var option in PeriodOptions)
        {
            option.IsActive = option.Period == FinancialPeriods.Default;
        }

        CategoryOptions = new ObservableCollection<ExpenseCategoryOption>(
            ExpenseCategories.All.Select(c => new ExpenseCategoryOption(c, c.Label())));

        SortColumn = "spent_on";
        SortDescending = true;

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    public bool CanDelete { get; }

    public ObservableCollection<ExpensePeriodOption> PeriodOptions { get; }

    public ObservableCollection<ExpenseCategoryOption> CategoryOptions { get; }

    public string TitleSortGlyph => SortGlyph("title");

    public string SpentOnSortGlyph => SortGlyph("spent_on");

    public string AmountSortGlyph => SortGlyph("amount");

    protected override string LoadErrorPrefix => "Could not load expenses.";

    [ObservableProperty]
    public partial string TotalText { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string CountText { get; set; } = "0";

    [ObservableProperty]
    public partial string AverageText { get; set; } = "Rs 0.00";

    [RelayCommand]
    private void SelectPeriod(ExpensePeriodOption option)
    {
        foreach (var item in PeriodOptions)
        {
            item.IsActive = ReferenceEquals(item, option);
        }

        _range = ReportRange.FromPeriod(option.Period);
        _ = LoadAsync();
    }

    // ── listing hooks ─────────────────────────────────────────

    protected override async Task<IReadOnlyList<ExpenseListItem>> FetchAsync(CancellationToken cancellationToken)
    {
        var rows = await _expenses.ListAsync(_range, cancellationToken);
        var summary = await _expenses.SummaryAsync(_range, cancellationToken);

        TotalText = "Rs " + summary.Total.ToString("N2", CultureInfo.InvariantCulture);
        CountText = summary.Count.ToString(CultureInfo.InvariantCulture);
        AverageText = "Rs " + summary.Average.ToString("N2", CultureInfo.InvariantCulture);

        return rows.Select(r => new ExpenseListItem(r)).ToList();
    }

    protected override bool Matches(ExpenseListItem item, string needle) =>
        item.Title.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.CategoryLabel.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<ExpenseListItem> Sort(IEnumerable<ExpenseListItem> items, string column, bool descending) => column switch
    {
        "title" => descending
            ? items.OrderByDescending(i => i.Title, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
        "amount" => descending ? items.OrderByDescending(i => i.Row.Amount) : items.OrderBy(i => i.Row.Amount),
        _ => descending
            ? items.OrderByDescending(i => i.Row.SpentOn).ThenByDescending(i => i.Id)
            : items.OrderBy(i => i.Row.SpentOn).ThenBy(i => i.Id),
    };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(TitleSortGlyph));
        OnPropertyChanged(nameof(SpentOnSortGlyph));
        OnPropertyChanged(nameof(AmountSortGlyph));
    }

    // ── editor modal ──────────────────────────────────────────

    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorHeading { get; set; } = "New expense";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Record expense";

    [ObservableProperty]
    public partial string EditorExpenseTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ExpenseCategoryOption? EditorCategory { get; set; }

    [ObservableProperty]
    public partial string EditorAmount { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTime? EditorSpentOn { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial string? TitleError { get; set; }

    public bool HasTitleError => TitleError is not null;

    partial void OnTitleErrorChanged(string? value) => OnPropertyChanged(nameof(HasTitleError));

    [ObservableProperty]
    public partial string? AmountError { get; set; }

    public bool HasAmountError => AmountError is not null;

    partial void OnAmountErrorChanged(string? value) => OnPropertyChanged(nameof(HasAmountError));

    [ObservableProperty]
    public partial string? SpentOnError { get; set; }

    public bool HasSpentOnError => SpentOnError is not null;

    partial void OnSpentOnErrorChanged(string? value) => OnPropertyChanged(nameof(HasSpentOnError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [RelayCommand]
    private void NewExpense()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorHeading = "New expense";
        EditorSubmitLabel = "Record expense";
        EditorExpenseTitle = string.Empty;
        EditorCategory = CategoryOptions.FirstOrDefault(c => c.Category == ExpenseCategories.Default);
        EditorAmount = string.Empty;
        EditorNote = string.Empty;
        EditorSpentOn = DateTime.Now;
        ClearFieldErrors();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void Edit(ExpenseListItem item)
    {
        if (!CanUpdate)
        {
            return;
        }

        _editingId = item.Id;
        EditorHeading = $"Edit {item.Title}";
        EditorSubmitLabel = "Save changes";
        EditorExpenseTitle = item.Title;
        EditorCategory = CategoryOptions.FirstOrDefault(c => c.Category == item.Row.Category);
        EditorAmount = item.Row.Amount.ToString("0.##", CultureInfo.InvariantCulture);
        EditorNote = item.Row.Note ?? string.Empty;
        EditorSpentOn = item.Row.SpentOn.ToDateTime(TimeOnly.MinValue);
        ClearFieldErrors();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        ClearFieldErrors();

        try
        {
            if (!decimal.TryParse(EditorAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            {
                AmountError = "The amount field must be a number.";
                return;
            }

            var input = new ExpenseInput(
                EditorExpenseTitle,
                EditorCategory?.Category ?? ExpenseCategories.Default,
                amount,
                EditorNote,
                DateOnly.FromDateTime(EditorSpentOn ?? DateTime.Now));

            var editing = _editingId;

            var result = editing is { } id
                ? await _expenses.UpdateAsync(id, input, Closing)
                : await _expenses.RecordAsync(input, _session.Current, Closing);

            if (!result.Succeeded)
            {
                TitleError = result["title"];
                AmountError = result["amount"];
                SpentOnError = result["spent_on"];
                return;
            }

            StatusMessage = editing is null
                ? $"Recorded expense {input.Title.Trim()}."
                : $"Updated expense {input.Title.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the expense. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── delete confirmation ───────────────────────────────────

    private ExpenseListItem? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDelete(ExpenseListItem item)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete the {item.Title} expense?";
        IsDeleteOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        _deleteTarget = null;
        IsDeleteOpen = false;
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_deleteTarget is not { } target)
        {
            return;
        }

        IsDeleteOpen = false;

        try
        {
            await _expenses.DeleteAsync(target.Id, Closing);
            StatusMessage = $"Deleted expense {target.Title}.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the expense. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }

    private void ClearFieldErrors()
    {
        TitleError = null;
        AmountError = null;
        SpentOnError = null;
    }
}
