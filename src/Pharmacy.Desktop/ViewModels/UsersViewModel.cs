using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Access;
using Pharmacy.Core.Auth;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One permission checkbox, shared by the Users editor and the Roles create/edit forms.</summary>
public sealed partial class PermissionCheckItem(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// A role name wrapped for its tag pill's colour class. Web: <c>class="tag {{ $role }}"</c> —
/// dashboard.css defines <c>.tag.admin/.pharmacist/.helper</c>; any other (custom) role
/// falls back to the default blue <c>.tag</c> look, same as an unstyled class there.
/// </summary>
public sealed record RoleTag(string Name)
{
    public bool IsAdmin => Name == "admin";

    public bool IsPharmacist => Name == "pharmacist";

    public bool IsHelper => Name == "helper";
}

/// <summary>
/// User accounts, their role and direct permissions. Port of
/// <c>dashboard/users.blade.php</c> (list + "Add a user" form) and
/// <c>users/edit.blade.php</c> (role + direct-permissions editor), the
/// latter folded into a modal the way <see cref="CategoriesViewModel"/> does.
/// </summary>
public sealed partial class UsersViewModel : ListingViewModel<UserRow>
{
    private readonly AccessService _access;
    private readonly AuthenticatedUser _actor;

    public UsersViewModel(AccessService access, UserSession session)
    {
        _access = access;
        _actor = session.Current;

        CanManage = _actor.Can("users.manage");

        SortColumn = "name";

        _ = LoadAssignableRolesAsync();
        _ = LoadAsync();
    }

    public bool CanManage { get; }

    protected override string LoadErrorPrefix => "Could not load users.";

    public string NameSortGlyph => SortGlyph("name");

    public string EmailSortGlyph => SortGlyph("email");

    public ObservableCollection<string> AssignableRoles { get; } = [];

    public bool HasAssignableRoles => AssignableRoles.Count > 0;

    private async Task LoadAssignableRolesAsync()
    {
        try
        {
            var roles = await _access.AssignableRolesAsync(_actor, Closing);

            AssignableRoles.Clear();
            foreach (var role in roles)
            {
                AssignableRoles.Add(role);
            }

            OnPropertyChanged(nameof(HasAssignableRoles));

            NewName = string.Empty;
            NewEmail = string.Empty;
            NewPassword = string.Empty;
            NewRole = AssignableRoles.FirstOrDefault();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load assignable roles. {ex.Message}";
        }
    }

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<UserRow>> FetchAsync(CancellationToken cancellationToken) =>
        _access.UsersListAsync(cancellationToken);

    protected override bool Matches(UserRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.Email.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<UserRow> Sort(IEnumerable<UserRow> items, string column, bool descending) => column switch
    {
        "email" => descending
            ? items.OrderByDescending(i => i.Email, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Email, StringComparer.OrdinalIgnoreCase),
        _ => descending
            ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
    };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(EmailSortGlyph));
    }

    // ── "Add a user" form ────────────────────────────────────────

    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? NewRole { get; set; }

    [ObservableProperty]
    public partial string? NewNameError { get; set; }

    public bool HasNewNameError => NewNameError is not null;

    partial void OnNewNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNewNameError));

    [ObservableProperty]
    public partial string? NewEmailError { get; set; }

    public bool HasNewEmailError => NewEmailError is not null;

    partial void OnNewEmailErrorChanged(string? value) => OnPropertyChanged(nameof(HasNewEmailError));

    [ObservableProperty]
    public partial string? NewPasswordError { get; set; }

    public bool HasNewPasswordError => NewPasswordError is not null;

    partial void OnNewPasswordErrorChanged(string? value) => OnPropertyChanged(nameof(HasNewPasswordError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateUserCommand))]
    public partial bool IsCreating { get; set; }

    private bool CanCreateUser => !IsCreating;

    [RelayCommand(CanExecute = nameof(CanCreateUser))]
    private async Task CreateUserAsync()
    {
        if (NewRole is not { } role)
        {
            return;
        }

        IsCreating = true;
        NewNameError = null;
        NewEmailError = null;
        NewPasswordError = null;

        try
        {
            var input = new CreateUserInput(NewName, NewEmail, NewPassword, role);
            var result = await _access.CreateUserAsync(_actor, input, Closing);

            if (!result.Succeeded)
            {
                NewNameError = result["name"];
                NewEmailError = result["email"];
                NewPasswordError = result["password"] ?? result["role"];

                return;
            }

            StatusMessage = $"Created {NewName.Trim()} as {role}.";
            NewName = string.Empty;
            NewEmail = string.Empty;
            NewPassword = string.Empty;

            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not create the user. {ex.Message}";
        }
        finally
        {
            IsCreating = false;
        }
    }

    // ── edit modal ───────────────────────────────────────────────

    private ulong? _editingId;

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? EditorRole { get; set; }

    [ObservableProperty]
    public partial string? EditorNameError { get; set; }

    public bool HasEditorNameError => EditorNameError is not null;

    partial void OnEditorNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorNameError));

    [ObservableProperty]
    public partial string? EditorEmailError { get; set; }

    public bool HasEditorEmailError => EditorEmailError is not null;

    partial void OnEditorEmailErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorEmailError));

    [ObservableProperty]
    public partial string? EditorRoleError { get; set; }

    public bool HasEditorRoleError => EditorRoleError is not null;

    partial void OnEditorRoleErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorRoleError));

    public ObservableCollection<PermissionCheckItem> EditorPermissions { get; } = [];

    public bool HasGrantablePermissions => EditorPermissions.Count > 0;

    [ObservableProperty]
    public partial bool EditorSelectAll { get; set; }

    private bool _syncingSelectAll;

    partial void OnEditorSelectAllChanged(bool value)
    {
        if (_syncingSelectAll)
        {
            return;
        }

        _syncingSelectAll = true;
        foreach (var item in EditorPermissions)
        {
            item.IsSelected = value;
        }

        _syncingSelectAll = false;
    }

    private void SyncSelectAll()
    {
        _syncingSelectAll = true;
        EditorSelectAll = EditorPermissions.Count > 0 && EditorPermissions.All(p => p.IsSelected);
        _syncingSelectAll = false;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveEditCommand))]
    public partial bool IsSavingEdit { get; set; }

    [RelayCommand]
    private async Task EditAsync(UserRow item)
    {
        if (!CanManage || item.IsSuperAdmin)
        {
            return;
        }

        try
        {
            var detail = await _access.UserDetailAsync(item.Id, Closing);

            if (detail is null)
            {
                ErrorMessage = $"{item.Name} no longer exists.";
                await LoadAsync();

                return;
            }

            _editingId = item.Id;
            EditorTitle = $"Edit {detail.Name}";
            EditorName = detail.Name;
            EditorEmail = detail.Email;
            EditorRole = AssignableRoles.Contains(detail.Role ?? string.Empty) ? detail.Role : AssignableRoles.FirstOrDefault();
            ClearEditorErrors();

            var grantable = AccessService.GrantablePermissions(_actor);
            var held = detail.DirectPermissions.ToHashSet();

            EditorPermissions.Clear();
            foreach (var name in grantable.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                EditorPermissions.Add(new PermissionCheckItem(name) { IsSelected = held.Contains(name) });
            }

            foreach (var perm in EditorPermissions)
            {
                perm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(PermissionCheckItem.IsSelected))
                    {
                        SyncSelectAll();
                    }
                };
            }

            OnPropertyChanged(nameof(HasGrantablePermissions));
            SyncSelectAll();

            IsEditorOpen = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open {item.Name}. {ex.Message}";
        }
    }

    private void ClearEditorErrors()
    {
        EditorNameError = null;
        EditorEmailError = null;
        EditorRoleError = null;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private bool CanSaveEdit => !IsSavingEdit;

    [RelayCommand(CanExecute = nameof(CanSaveEdit))]
    private async Task SaveEditAsync()
    {
        if (_editingId is not { } id || EditorRole is not { } role)
        {
            return;
        }

        IsSavingEdit = true;
        ClearEditorErrors();

        try
        {
            var input = new UpdateUserInput(
                EditorName,
                EditorEmail,
                role,
                EditorPermissions.Where(p => p.IsSelected).Select(p => p.Name).ToList());

            var result = await _access.UpdateUserAsync(_actor, id, input, Closing);

            if (!result.Succeeded)
            {
                EditorNameError = result["name"];
                EditorEmailError = result["email"];
                EditorRoleError = result["role"] ?? result["user"];

                return;
            }

            StatusMessage = $"Profile updated for {EditorName.Trim()}.";
            IsEditorOpen = false;

            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the user. {ex.Message}";
        }
        finally
        {
            IsSavingEdit = false;
        }
    }

    // ── delete confirmation ───────────────────────────────────────

    private UserRow? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDelete(UserRow item)
    {
        if (!CanManage || item.IsSuperAdmin)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete {item.Name}? They can be restored later.";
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
            var result = await _access.DeleteUserAsync(_actor, target.Id, Closing);

            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;

                return;
            }

            StatusMessage = $"Deleted {target.Name}.";
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete {target.Name}. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }
}
