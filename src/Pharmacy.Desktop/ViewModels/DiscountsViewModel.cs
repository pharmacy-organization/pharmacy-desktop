using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Discounts;
using Pharmacy.Core.Enums;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One listing row, wrapped for display. Port of the state-badge logic in
/// <c>DiscountController::stateBadge()</c> and <c>Discount::valueLabel()</c>.
/// </summary>
public sealed class DiscountListItem(DiscountRow row)
{
    public DiscountRow Row { get; } = row;

    public ulong Id => Row.Id;

    public string Name => Row.Name;

    public DiscountType Type => Row.Type;

    public bool IsActive => Row.IsActive;

    public bool CanDelete => !Row.HasSales;

    public string TypeLabel => Row.Type.Label();

    /// <summary>Web: <c>Discount::valueLabel()</c> — "10%" or "Rs 50.00".</summary>
    public string ValueLabel => Row.Type == DiscountType.Percent
        ? Row.Value.ToString("0.##", CultureInfo.InvariantCulture) + "%"
        : "Rs " + Row.Value.ToString("N2", CultureInfo.InvariantCulture);

    public string WindowText =>
        (Row.StartsOn?.ToString("dd MMM yyyy") ?? "Any time")
        + " — "
        + (Row.EndsOn?.ToString("dd MMM yyyy") ?? "No end");

    public string StateLabel => State().Label;

    public string StateTagClass => State().TagClass;

    public bool IsStateRunning => StateTagClass == "done";

    public bool IsStateScheduled => StateTagClass == "hold";

    public bool IsStateExpired => StateTagClass == "exp-expired";

    public bool IsStateDisabled => StateTagClass == "exp-unset";

    public string ToggleLabel => IsActive ? "Disable" : "Enable";

    /// <summary>Port of <c>DiscountController::stateBadge()</c>.</summary>
    private (string Label, string TagClass) State()
    {
        if (!Row.IsActive)
        {
            return ("Disabled", "exp-unset");
        }

        var today = DateOnly.FromDateTime(DateTime.Now);

        if (IsRunningOn(today))
        {
            return ("Running", "done");
        }

        if (Row.StartsOn is { } starts && today < starts)
        {
            return ("Scheduled", "hold");
        }

        return ("Expired", "exp-expired");
    }

    /// <summary>Port of <c>Discount::isRunningOn()</c> (the active check is already handled by the caller here).</summary>
    private bool IsRunningOn(DateOnly today)
    {
        if (Row.StartsOn is { } starts && today < starts)
        {
            return false;
        }

        return !(Row.EndsOn is { } ends && today > ends);
    }
}

/// <summary>
/// Discount campaign management. Port of <c>dashboard/discounts/index.blade.php</c>
/// plus the create/edit forms, folded into one modal the way
/// <see cref="CategoriesViewModel"/> does.
/// </summary>
public sealed partial class DiscountsViewModel : ListingViewModel<DiscountListItem>
{
    private readonly DiscountService _discounts;

    public DiscountsViewModel(DiscountService discounts, UserSession session)
    {
        _discounts = discounts;

        var user = session.Current;

        CanCreate = user.Can("discounts.create");
        CanUpdate = user.Can("discounts.update");
        CanDelete = user.Can("discounts.delete");

        SortColumn = "name";

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    public bool CanDelete { get; }

    public string NameSortGlyph => SortGlyph("name");

    public string ValueSortGlyph => SortGlyph("value");

    protected override string LoadErrorPrefix => "Could not load discounts.";

    // ── listing hooks ─────────────────────────────────────────

    protected override async Task<IReadOnlyList<DiscountListItem>> FetchAsync(CancellationToken cancellationToken)
    {
        var rows = await _discounts.ListAsync(cancellationToken);

        return rows.Select(r => new DiscountListItem(r)).ToList();
    }

    protected override bool Matches(DiscountListItem item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<DiscountListItem> Sort(IEnumerable<DiscountListItem> items, string column, bool descending) => column switch
    {
        "value" => descending ? items.OrderByDescending(i => i.Row.Value) : items.OrderBy(i => i.Row.Value),
        _ => descending
            ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
    };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(ValueSortGlyph));
    }

    // ── editor modal ──────────────────────────────────────────

    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New discount";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create discount";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EditorIsPercent { get; set; }

    [ObservableProperty]
    public partial string EditorValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTime? EditorStartsOn { get; set; }

    [ObservableProperty]
    public partial DateTime? EditorEndsOn { get; set; }

    [ObservableProperty]
    public partial bool EditorIsActive { get; set; } = true;

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    public partial string? ValueError { get; set; }

    public bool HasValueError => ValueError is not null;

    partial void OnValueErrorChanged(string? value) => OnPropertyChanged(nameof(HasValueError));

    [ObservableProperty]
    public partial string? EndsOnError { get; set; }

    public bool HasEndsOnError => EndsOnError is not null;

    partial void OnEndsOnErrorChanged(string? value) => OnPropertyChanged(nameof(HasEndsOnError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [RelayCommand]
    private void NewDiscount()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorTitle = "New discount";
        EditorSubmitLabel = "Create discount";
        EditorName = string.Empty;
        EditorIsPercent = false;
        EditorValue = string.Empty;
        EditorStartsOn = null;
        EditorEndsOn = null;
        EditorIsActive = true;
        ClearFieldErrors();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void Edit(DiscountListItem item)
    {
        if (!CanUpdate)
        {
            return;
        }

        _editingId = item.Id;
        EditorTitle = $"Edit {item.Name}";
        EditorSubmitLabel = "Save changes";
        EditorName = item.Name;
        EditorIsPercent = item.Type == DiscountType.Percent;
        EditorValue = item.Row.Value.ToString("0.##", CultureInfo.InvariantCulture);
        EditorStartsOn = item.Row.StartsOn?.ToDateTime(TimeOnly.MinValue);
        EditorEndsOn = item.Row.EndsOn?.ToDateTime(TimeOnly.MinValue);
        EditorIsActive = item.IsActive;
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
            if (!decimal.TryParse(EditorValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            {
                ValueError = "The value field must be a number.";
                return;
            }

            var input = new DiscountInput(
                EditorName,
                EditorIsPercent ? DiscountType.Percent : DiscountType.Fixed,
                value,
                EditorStartsOn is { } s ? DateOnly.FromDateTime(s) : null,
                EditorEndsOn is { } e ? DateOnly.FromDateTime(e) : null,
                EditorIsActive);

            var editing = _editingId;

            var result = editing is { } id
                ? await _discounts.UpdateAsync(id, input, Closing)
                : await _discounts.CreateAsync(input, Closing);

            if (!result.Succeeded)
            {
                NameError = result["name"];
                ValueError = result["value"];
                EndsOnError = result["ends_on"];
                return;
            }

            StatusMessage = editing is null
                ? $"Created discount {input.Name.Trim()}."
                : $"Updated discount {input.Name.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the discount. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private async Task ToggleAsync(DiscountListItem item)
    {
        if (!CanUpdate)
        {
            return;
        }

        try
        {
            await _discounts.ToggleAsync(item.Id, Closing);
            StatusMessage = item.IsActive
                ? $"Disabled discount {item.Name}."
                : $"Enabled discount {item.Name}.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not update the discount. {ex.Message}";
        }
    }

    // ── delete confirmation ───────────────────────────────────

    private DiscountListItem? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDelete(DiscountListItem item)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete the {item.Name} discount?";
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
            var result = await _discounts.DeleteAsync(target.Id, target.Name, Closing);

            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;
                return;
            }

            StatusMessage = $"Deleted discount {target.Name}.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the discount. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }

    private void ClearFieldErrors()
    {
        NameError = null;
        ValueError = null;
        EndsOnError = null;
    }
}
