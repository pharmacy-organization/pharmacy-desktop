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
/// The formulas screen — the active-ingredient lookup a product points at.
/// Port of <c>dashboard/formulas/index.blade.php</c> plus its create modal and
/// edit page, folded into one modal here.
///
/// Two things separate it from companies: the name is <b>unique</b>, and there
/// is <b>no delete</b> — products reference formulas, so the web app registers
/// no destroy route and no <c>formulas.delete</c> permission. The sidebar has
/// no delete button here for the same reason.
/// </summary>
public sealed partial class FormulasViewModel : ListingViewModel<FormulaRow>
{
    private readonly FormulaService _formulas;

    public FormulasViewModel(FormulaService formulas, UserSession session)
    {
        _formulas = formulas;

        var user = session.Current;

        CanCreate = user.Can("formulas.create");
        CanUpdate = user.Can("formulas.update");

        SortColumn = "name";

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    public string NameSortGlyph => SortGlyph("name");

    public string ProductsSortGlyph => SortGlyph("products");

    protected override string LoadErrorPrefix => "Could not load formulas.";

    // ── editor modal ──────────────────────────────────────────

    /// <summary>Null while creating; the row's id while editing.</summary>
    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New formula";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create formula";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<FormulaRow>> FetchAsync(CancellationToken cancellationToken) =>
        _formulas.ListAsync(cancellationToken);

    /// <summary>Name is the only searchable column the web listing declares.</summary>
    protected override bool Matches(FormulaRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<FormulaRow> Sort(
        IEnumerable<FormulaRow> items,
        string column,
        bool descending) => column switch
        {
            "products" => descending
                ? items.OrderByDescending(i => i.ProductCount)
                : items.OrderBy(i => i.ProductCount),
            _ => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(ProductsSortGlyph));
    }

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private void NewFormula()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorTitle = "New formula";
        EditorSubmitLabel = "Create formula";
        EditorName = string.Empty;
        NameError = null;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void Edit(FormulaRow item)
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
            var input = new FormulaInput { Name = EditorName };
            var editing = _editingId;

            var result = editing is { } id
                ? await _formulas.UpdateAsync(id, input, Closing)
                : await _formulas.CreateAsync(input, Closing);

            if (!result.Succeeded)
            {
                NameError = result["name"];
                return;
            }

            // Same wording as the controller's redirect flash.
            StatusMessage = editing is null
                ? $"Created formula {input.Name.Trim()}."
                : $"Updated formula {input.Name.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the formula. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }
}
