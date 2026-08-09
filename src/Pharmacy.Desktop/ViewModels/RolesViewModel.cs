using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Access;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// Dynamic role & permission management. Port of <c>dashboard/roles/index.blade.php</c>
/// (roles list + permissions list) and <c>roles/create.blade.php</c> /
/// <c>edit.blade.php</c>, the latter two folded into one modal the way
/// <see cref="CategoriesViewModel"/> does. Reachable only with <c>roles.manage</c>
/// (gated by the shell's nav), so every action here is always available —
/// unlike Users/Staff there is no narrower per-action permission to check.
/// </summary>
public sealed partial class RolesViewModel : ListingViewModel<RoleRow>
{
    private readonly AccessService _access;

    public RolesViewModel(AccessService access)
    {
        _access = access;

        SortColumn = "name";

        _ = LoadPermissionsAsync();
        _ = LoadAsync();
    }

    protected override string LoadErrorPrefix => "Could not load roles.";

    public string NameSortGlyph => SortGlyph("name");

    public string PermissionsSortGlyph => SortGlyph("permissions");

    public string UsersSortGlyph => SortGlyph("users");

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<RoleRow>> FetchAsync(CancellationToken cancellationToken) =>
        _access.RolesListAsync(cancellationToken);

    protected override bool Matches(RoleRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<RoleRow> Sort(IEnumerable<RoleRow> items, string column, bool descending) => column switch
    {
        "permissions" => descending
            ? items.OrderByDescending(i => i.PermissionCount)
            : items.OrderBy(i => i.PermissionCount),
        "users" => descending ? items.OrderByDescending(i => i.UserCount) : items.OrderBy(i => i.UserCount),
        _ => descending
            ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
    };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(PermissionsSortGlyph));
        OnPropertyChanged(nameof(UsersSortGlyph));
    }

    // ── permissions list + "Add permission" form ─────────────────

    public ObservableCollection<PermissionRow> Permissions { get; } = [];

    public bool PermissionsIsEmpty => Permissions.Count == 0;

    [ObservableProperty]
    public partial string NewPermissionName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? NewPermissionError { get; set; }

    public bool HasNewPermissionError => NewPermissionError is not null;

    partial void OnNewPermissionErrorChanged(string? value) => OnPropertyChanged(nameof(HasNewPermissionError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddPermissionCommand))]
    public partial bool IsAddingPermission { get; set; }

    private async Task LoadPermissionsAsync()
    {
        try
        {
            var rows = await _access.PermissionsListAsync(Closing);

            Permissions.Clear();
            foreach (var row in rows)
            {
                Permissions.Add(row);
            }

            OnPropertyChanged(nameof(PermissionsIsEmpty));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load permissions. {ex.Message}";
        }
    }

    private bool CanAddPermission => !IsAddingPermission;

    [RelayCommand(CanExecute = nameof(CanAddPermission))]
    private async Task AddPermissionAsync()
    {
        IsAddingPermission = true;
        NewPermissionError = null;

        try
        {
            var result = await _access.CreatePermissionAsync(NewPermissionName, Closing);

            if (!result.Succeeded)
            {
                NewPermissionError = result["name"];

                return;
            }

            StatusMessage = $"Created the {NewPermissionName.Trim()} permission.";
            NewPermissionName = string.Empty;

            await LoadPermissionsAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not add the permission. {ex.Message}";
        }
        finally
        {
            IsAddingPermission = false;
        }
    }

    // ── role editor (create/edit) ─────────────────────────────────

    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New role";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create role";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? EditorNameError { get; set; }

    public bool HasEditorNameError => EditorNameError is not null;

    partial void OnEditorNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorNameError));

    public ObservableCollection<PermissionCheckItem> EditorPermissions { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [RelayCommand]
    private async Task NewRoleAsync()
    {
        _editingId = null;
        EditorTitle = "New role";
        EditorSubmitLabel = "Create role";
        EditorName = string.Empty;
        EditorNameError = null;

        await OpenEditorAsync([]);
    }

    [RelayCommand]
    private async Task EditAsync(RoleRow item)
    {
        if (item.IsProtected)
        {
            return;
        }

        try
        {
            var detail = await _access.RoleDetailAsync(item.Id, Closing);

            if (detail is null)
            {
                ErrorMessage = $"The {item.Name} role no longer exists.";
                await LoadAsync();

                return;
            }

            _editingId = item.Id;
            EditorTitle = $"Edit {detail.Name}";
            EditorSubmitLabel = "Save changes";
            EditorName = detail.Name;
            EditorNameError = null;

            await OpenEditorAsync(detail.PermissionNames);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open the {item.Name} role. {ex.Message}";
        }
    }

    private async Task OpenEditorAsync(IReadOnlyList<string> held)
    {
        // Roles create/edit picks from every permission that exists, not just
        // the catalog — matches the web's Permission::orderBy('name')->get().
        if (Permissions.Count == 0)
        {
            await LoadPermissionsAsync();
        }

        var heldSet = held.ToHashSet();

        EditorPermissions.Clear();
        foreach (var permission in Permissions)
        {
            EditorPermissions.Add(new PermissionCheckItem(permission.Name) { IsSelected = heldSet.Contains(permission.Name) });
        }

        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        EditorNameError = null;

        try
        {
            var input = new RoleInput(EditorName, EditorPermissions.Where(p => p.IsSelected).Select(p => p.Name).ToList());
            var editing = _editingId;

            var result = editing is { } id
                ? await _access.UpdateRoleAsync(id, input, Closing)
                : await _access.CreateRoleAsync(input, Closing);

            if (!result.Succeeded)
            {
                EditorNameError = result["name"] ?? result.Message;

                return;
            }

            StatusMessage = editing is null
                ? $"Created the {input.Name.Trim()} role."
                : $"Updated the {input.Name.Trim()} role.";

            IsEditorOpen = false;
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the role. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── delete confirmation ───────────────────────────────────────

    private RoleRow? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDelete(RoleRow item)
    {
        if (item.IsProtected)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete the {item.Name} role?";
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
            await _access.DeleteRoleAsync(target.Id, Closing);
            StatusMessage = $"Deleted the {target.Name} role.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the {target.Name} role. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }
}
