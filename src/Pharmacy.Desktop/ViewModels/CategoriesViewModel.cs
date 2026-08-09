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
/// One listing row, wrapped so the view binds display strings rather than
/// re-deriving them in XAML. Mirrors the columns
/// <c>CategoryController::index()</c> maps for DataTables.
/// </summary>
public sealed class CategoryListItem(CategoryRow row)
{
    /// <summary>Web: <c>Str::limit($c->description, 60)</c>.</summary>
    private const int DescriptionLimit = 60;

    public CategoryRow Row { get; } = row;

    public ulong Id => Row.Id;

    public string Name => Row.Name;

    public string Slug => Row.Slug;

    public int ProductCount => Row.ProductCount;

    public bool IsActive => Row.IsActive;

    public bool AllowsLooseSale => Row.AllowsLooseSale;

    public string StatusText => Row.IsActive ? "active" : "inactive";

    public string LooseText => Row.AllowsLooseSale ? "loose" : "pack only";

    public string DescriptionShort => Truncate(Row.Description);

    private static string Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "—";
        }

        var text = value.Trim();

        return text.Length <= DescriptionLimit ? text : text[..DescriptionLimit] + "...";
    }
}

/// <summary>
/// The categories screen. Port of <c>dashboard/categories/index.blade.php</c>
/// plus the create/edit forms, which the web app splits between a modal
/// (create) and a full page (edit) — here one modal does both, because a
/// desktop shell has no page to navigate to.
///
/// Search, sort and paging come from <see cref="ListingViewModel{T}"/>.
/// </summary>
public sealed partial class CategoriesViewModel : ListingViewModel<CategoryListItem>
{
    private readonly CategoryService _categories;

    public CategoriesViewModel(CategoryService categories, UserSession session)
    {
        _categories = categories;

        var user = session.Current;

        // Same permission keys the Blade @can directives use.
        CanCreate = user.Can("categories.create");
        CanUpdate = user.Can("categories.update");
        CanDelete = user.Can("categories.delete");

        SortColumn = "name";

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    public bool CanDelete { get; }

    public string NameSortGlyph => SortGlyph("name");

    public string SlugSortGlyph => SortGlyph("slug");

    public string ProductsSortGlyph => SortGlyph("products");

    protected override string LoadErrorPrefix => "Could not load categories.";

    // ── editor modal ──────────────────────────────────────────

    /// <summary>Null while creating; the row's id while editing.</summary>
    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New category";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create category";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorSlug { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EditorIsActive { get; set; } = true;

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    public partial string? SlugError { get; set; }

    public bool HasSlugError => SlugError is not null;

    partial void OnSlugErrorChanged(string? value) => OnPropertyChanged(nameof(HasSlugError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    // ── delete confirmation ───────────────────────────────────

    private CategoryListItem? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    // ── listing hooks ─────────────────────────────────────────

    protected override async Task<IReadOnlyList<CategoryListItem>> FetchAsync(
        CancellationToken cancellationToken)
    {
        var rows = await _categories.ListAsync(cancellationToken);

        return rows.Select(r => new CategoryListItem(r)).ToList();
    }

    /// <summary>
    /// DataTables' global filter searches every searchable column; here that is
    /// name, slug and the full description (not the truncated one, so a match
    /// past 60 characters still finds the row).
    /// </summary>
    protected override bool Matches(CategoryListItem item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.Slug.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || (item.Row.Description?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Ordering is case-insensitive and, for the count column, numeric — so
    /// products sorts 2 before 10, not "10" before "2".
    /// </summary>
    protected override IEnumerable<CategoryListItem> Sort(
        IEnumerable<CategoryListItem> items,
        string column,
        bool descending) => column switch
        {
            "slug" => descending
                ? items.OrderByDescending(i => i.Slug, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Slug, StringComparer.OrdinalIgnoreCase),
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
        OnPropertyChanged(nameof(SlugSortGlyph));
        OnPropertyChanged(nameof(ProductsSortGlyph));
    }

    // ── commands ──────────────────────────────────────────────

    [RelayCommand]
    private void NewCategory()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorTitle = "New category";
        EditorSubmitLabel = "Create category";
        EditorName = string.Empty;
        EditorSlug = string.Empty;
        EditorDescription = string.Empty;
        EditorIsActive = true;
        ClearFieldErrors();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void Edit(CategoryListItem item)
    {
        if (!CanUpdate)
        {
            return;
        }

        _editingId = item.Id;
        EditorTitle = $"Edit {item.Name}";
        EditorSubmitLabel = "Save changes";
        EditorName = item.Name;
        EditorSlug = item.Slug;
        EditorDescription = item.Row.Description ?? string.Empty;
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
            var input = new CategoryInput
            {
                Name = EditorName,
                Slug = EditorSlug,
                Description = EditorDescription,
                IsActive = EditorIsActive,
            };

            var editing = _editingId;

            var result = editing is { } id
                ? await _categories.UpdateAsync(id, input, Closing)
                : await _categories.CreateAsync(input, Closing);

            if (!result.Succeeded)
            {
                NameError = result["name"];
                SlugError = result["slug"];
                return;
            }

            // Same wording as the controller's redirect flash.
            StatusMessage = editing is null
                ? $"Created category {input.Name.Trim()}."
                : $"Updated category {input.Name.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the category. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void ConfirmDelete(CategoryListItem item)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteTarget = item;

        // Same warning the web app puts on the form's data-confirm attribute —
        // products.category_id is cascadeOnDelete.
        DeletePrompt = $"Delete {item.Name}? This also removes its products.";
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
            await _categories.DeleteAsync(target.Id, Closing);
            StatusMessage = $"Deleted category {target.Name}.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the category. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }

    private void ClearFieldErrors()
    {
        NameError = null;
        SlugError = null;
    }
}
