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

/// <summary>One permission checkbox in a role's matrix. Locked (disabled) when the actor doesn't hold it themselves.</summary>
public sealed partial class PermissionMatrixItem(string key, string label, bool isGrantable) : ObservableObject
{
    public string Key { get; } = key;

    public string Label { get; } = label;

    public bool IsGrantable { get; } = isGrantable;

    public bool IsLocked => !IsGrantable;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>One catalog category within a role's permission matrix.</summary>
public sealed record CatalogGroupEditor(string Name, IReadOnlyList<PermissionMatrixItem> Permissions);

/// <summary>One manageable role's permission-matrix editor, with its own save state.</summary>
public sealed partial class RolePermissionEditor(ulong roleId, string roleName) : ObservableObject
{
    public ulong RoleId { get; } = roleId;

    public string RoleName { get; } = roleName;

    public ObservableCollection<CatalogGroupEditor> Groups { get; } = [];

    [ObservableProperty]
    public partial int HeldCount { get; set; }

    [ObservableProperty]
    public partial bool IsSaving { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));
}

/// <summary>
/// Port of <c>dashboard/staff.blade.php</c> — the staff roster (a plain
/// client-side table on the web, same as every other admin listing here) plus
/// a per-manageable-role permission-matrix editor below it. Permissions the
/// actor doesn't hold themselves render locked, same as the web's disabled
/// checkboxes — nobody can grant what they don't have.
/// </summary>
public sealed partial class StaffViewModel : ListingViewModel<StaffMember>
{
    private readonly AccessService _access;
    private readonly AuthenticatedUser _actor;

    public StaffViewModel(AccessService access, UserSession session)
    {
        _access = access;
        _actor = session.Current;

        SortColumn = "name";

        _ = LoadRoleEditorsAsync();
        _ = LoadAsync();
    }

    protected override string LoadErrorPrefix => "Could not load staff.";

    public string NameSortGlyph => SortGlyph("name");

    public string RoleSortGlyph => SortGlyph("role");

    public string PermissionsSortGlyph => SortGlyph("permissions");

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<StaffMember>> FetchAsync(CancellationToken cancellationToken) =>
        _access.StaffRosterAsync(cancellationToken);

    protected override bool Matches(StaffMember item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.Email.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<StaffMember> Sort(IEnumerable<StaffMember> items, string column, bool descending) => column switch
    {
        "role" => descending
            ? items.OrderByDescending(i => i.Role, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Role, StringComparer.OrdinalIgnoreCase),
        "permissions" => descending
            ? items.OrderByDescending(i => i.GrantedPermissionCount)
            : items.OrderBy(i => i.GrantedPermissionCount),
        _ => descending
            ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
            : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
    };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(RoleSortGlyph));
        OnPropertyChanged(nameof(PermissionsSortGlyph));
    }

    // ── per-role permission editors ─────────────────────────────

    public ObservableCollection<RolePermissionEditor> RoleEditors { get; } = [];

    public bool HasRoleEditors => RoleEditors.Count > 0;

    private async Task LoadRoleEditorsAsync()
    {
        try
        {
            var details = await _access.ManageableRoleDetailsAsync(_actor, Closing);
            var grantable = AccessService.GrantablePermissions(_actor).ToHashSet();

            RoleEditors.Clear();

            foreach (var detail in details)
            {
                var editor = new RolePermissionEditor(detail.Id, detail.Name);
                var held = detail.PermissionNames.ToHashSet();

                foreach (var group in PermissionCatalog.Groups)
                {
                    var items = group.Permissions
                        .Select(p => new PermissionMatrixItem(p.Key, p.Label, grantable.Contains(p.Key)) { IsSelected = held.Contains(p.Key) })
                        .ToList();

                    editor.Groups.Add(new CatalogGroupEditor(group.Name, items));
                }

                editor.HeldCount = held.Count;
                RoleEditors.Add(editor);
            }

            OnPropertyChanged(nameof(HasRoleEditors));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load role permissions. {ex.Message}";
        }
    }

    private static bool CanSaveRole(RolePermissionEditor editor) => !editor.IsSaving;

    [RelayCommand(CanExecute = nameof(CanSaveRole))]
    private async Task SaveRoleAsync(RolePermissionEditor editor)
    {
        editor.IsSaving = true;
        editor.Error = null;

        try
        {
            var selected = editor.Groups
                .SelectMany(g => g.Permissions)
                .Where(p => p.IsSelected)
                .Select(p => p.Key)
                .ToList();

            var result = await _access.UpdateStaffRolePermissionsAsync(_actor, editor.RoleId, selected, Closing);

            if (!result.Succeeded)
            {
                editor.Error = result.Message;

                return;
            }

            StatusMessage = $"Updated access for the {editor.RoleName} role.";
            editor.HeldCount = selected.Count;

            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            editor.Error = ex.Message;
        }
        finally
        {
            editor.IsSaving = false;
        }
    }
}
