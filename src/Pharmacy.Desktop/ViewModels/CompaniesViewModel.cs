using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Catalog;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// The companies screen. Port of <c>dashboard/companies/index.blade.php</c>
/// plus its create modal and edit page, folded into one modal here.
///
/// A company is name-only, so this is the same shape as the categories screen
/// with a single field — the difference that matters is the delete guard: the
/// web app hides Delete while the company still has products and refuses it
/// again in <c>destroy()</c>. Both halves are ported.
/// </summary>
public sealed partial class CompaniesViewModel : ListingViewModel<CompanyRow>
{
    private readonly CompanyService _companies;

    public CompaniesViewModel(CompanyService companies, UserSession session)
    {
        _companies = companies;

        var user = session.Current;

        CanCreate = user.Can("companies.create");
        CanUpdate = user.Can("companies.update");
        CanDelete = user.Can("companies.delete");

        SortColumn = "name";

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    public bool CanDelete { get; }

    public string NameSortGlyph => SortGlyph("name");

    public string ProductsSortGlyph => SortGlyph("products");

    public string SuppliersSortGlyph => SortGlyph("suppliers");

    protected override string LoadErrorPrefix => "Could not load companies.";

    // ── editor modal ──────────────────────────────────────────

    /// <summary>Null while creating; the row's id while editing.</summary>
    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New company";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create company";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    // ── delete confirmation ───────────────────────────────────

    private CompanyRow? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<CompanyRow>> FetchAsync(CancellationToken cancellationToken) =>
        _companies.ListAsync(cancellationToken);

    /// <summary>Name is the only searchable column the web listing declares.</summary>
    protected override bool Matches(CompanyRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<CompanyRow> Sort(
        IEnumerable<CompanyRow> items,
        string column,
        bool descending) => column switch
        {
            "products" => descending
                ? items.OrderByDescending(i => i.ProductCount)
                : items.OrderBy(i => i.ProductCount),
            "suppliers" => descending
                ? items.OrderByDescending(i => i.SupplierCount)
                : items.OrderBy(i => i.SupplierCount),
            _ => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(ProductsSortGlyph));
        OnPropertyChanged(nameof(SuppliersSortGlyph));
    }

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private void NewCompany()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorTitle = "New company";
        EditorSubmitLabel = "Create company";
        EditorName = string.Empty;
        NameError = null;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void Edit(CompanyRow item)
    {
        if (!CanUpdate)
        {
            return;
        }

        _editingId = item.Id;
        EditorTitle = $"Edit {item.Name}";
        EditorSubmitLabel = "Save changes";
        EditorName = item.Name;
        NameError = null;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        NameError = null;

        try
        {
            var input = new CompanyInput { Name = EditorName };
            var editing = _editingId;

            var result = editing is { } id
                ? await _companies.UpdateAsync(id, input, Closing)
                : await _companies.CreateAsync(input, Closing);

            if (!result.Succeeded)
            {
                NameError = result["name"];
                return;
            }

            // Same wording as the controller's redirect flash.
            StatusMessage = editing is null
                ? $"Created company {input.Name.Trim()}."
                : $"Updated company {input.Name.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the company. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void ConfirmDelete(CompanyRow item)
    {
        // The Delete button is already hidden for a company with products; this
        // repeats the guard so the command cannot be reached another way.
        if (!CanDelete || !item.IsDeletable)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete {item.Name}?";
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
            var result = await _companies.DeleteAsync(target.Id, target.Name, Closing);

            // Reload first: a successful load clears ErrorMessage, so setting
            // the flash afterwards is what keeps a refusal on screen.
            await LoadAsync();

            if (result.Succeeded)
            {
                StatusMessage = $"Deleted company {target.Name}.";
            }
            else
            {
                // Another till added a product since this list was fetched.
                ErrorMessage = result.Message;
                StatusMessage = null;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the company. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }
}
