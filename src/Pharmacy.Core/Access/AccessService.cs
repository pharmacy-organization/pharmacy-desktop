using System.Text.RegularExpressions;
using Pharmacy.Core.Auth;
using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Access;

/// <summary>
/// Port of <c>App\Support\Access</c> (the escalation guard) plus the
/// validation/orchestration <c>UserController</c>, <c>RoleController</c> and
/// <c>RolePermissionController</c> do around it. Central rule: nobody may
/// grant a role or permission they do not themselves hold, except
/// super_admin, which bypasses everything.
/// </summary>
public sealed partial class AccessService(IAccessRepository repo)
{
    private const int NameMaxLength = 255;
    private const int EmailMaxLength = 255;
    private const int PasswordMinLength = 8;

    // ── the escalation guard (Access::*) ────────────────────────

    /// <summary>Roles whose permission set <paramref name="actor"/> may edit.</summary>
    public async Task<IReadOnlyList<string>> ManageableRolesAsync(AuthenticatedUser actor, CancellationToken cancellationToken = default)
    {
        var all = await repo.DynamicRoleNamesAsync(cancellationToken);

        return actor.IsSuperAdmin ? all : all.Where(r => actor.Can(ManageGate(r))).ToList();
    }

    /// <summary>Roles <paramref name="actor"/> may assign to other users.</summary>
    public async Task<IReadOnlyList<string>> AssignableRolesAsync(AuthenticatedUser actor, CancellationToken cancellationToken = default)
    {
        if (actor.IsSuperAdmin)
        {
            return await repo.DynamicRoleNamesAsync(cancellationToken);
        }

        return actor.Can("users.manage")
            ? await ManageableRolesAsync(actor, cancellationToken)
            : [];
    }

    /// <summary>Permission names <paramref name="actor"/> may toggle on a managed role or user.</summary>
    public static IReadOnlyList<string> GrantablePermissions(AuthenticatedUser actor) =>
        actor.IsSuperAdmin ? PermissionCatalog.AllKeys : actor.Permissions.ToList();

    /// <summary>The permission name that gates managing/assigning a given role.</summary>
    public static string ManageGate(string role) => "access.manage_" + role;

    // ── roles & permissions ─────────────────────────────────────

    public Task<IReadOnlyList<RoleRow>> RolesListAsync(CancellationToken cancellationToken = default) =>
        repo.RolesListAsync(cancellationToken);

    public Task<RoleDetail?> RoleDetailAsync(ulong roleId, CancellationToken cancellationToken = default) =>
        repo.RoleDetailAsync(roleId, cancellationToken);

    public Task<IReadOnlyList<PermissionRow>> PermissionsListAsync(CancellationToken cancellationToken = default) =>
        repo.PermissionsListAsync(cancellationToken);

    /// <summary>The roles <paramref name="actor"/> may edit, permissions attached — the Staff screen's per-role editors.</summary>
    public async Task<IReadOnlyList<RoleDetail>> ManageableRoleDetailsAsync(AuthenticatedUser actor, CancellationToken cancellationToken = default)
    {
        var manageable = await ManageableRolesAsync(actor, cancellationToken);

        return manageable.Count == 0 ? [] : await repo.RoleDetailsByNamesAsync(manageable, cancellationToken);
    }

    public async Task<SaveResult> CreateRoleAsync(RoleInput input, CancellationToken cancellationToken = default)
    {
        var name = input.Name.Trim();
        var nameError = RoleNameError(name) ?? await UniqueRoleNameError(name, null, cancellationToken);

        if (nameError is not null)
        {
            return SaveResult.Invalid("name", nameError);
        }

        await repo.CreateRoleAsync(new RoleInput(name, input.Permissions), cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>
    /// Port of <c>RoleController::update()</c>. Deliberately uncapped: unlike
    /// the Staff screen's per-role editor (<see cref="UpdateStaffRolePermissionsAsync"/>),
    /// the web's role editor here only requires <c>roles.manage</c> and syncs
    /// whatever permissions were submitted with no grantable-cap or
    /// preserve-locked step. Mirrored as-is rather than "fixed" — match the
    /// two code paths' actual behavior, not a unified one.
    /// </summary>
    public async Task<SaveResult> UpdateRoleAsync(
        ulong roleId,
        RoleInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name.Trim();
        var nameError = RoleNameError(name) ?? await UniqueRoleNameError(name, roleId, cancellationToken);

        if (nameError is not null)
        {
            return SaveResult.Invalid("name", nameError);
        }

        await repo.UpdateRoleAsync(roleId, new RoleInput(name, input.Permissions), cancellationToken);

        return SaveResult.Ok();
    }

    public Task DeleteRoleAsync(ulong roleId, CancellationToken cancellationToken = default) =>
        repo.DeleteRoleAsync(roleId, cancellationToken);

    public async Task<SaveResult> CreatePermissionAsync(string name, CancellationToken cancellationToken = default)
    {
        var trimmed = name.Trim();

        if (trimmed.Length == 0)
        {
            return SaveResult.Invalid("name", "The name field is required.");
        }

        if (trimmed.Length > NameMaxLength)
        {
            return SaveResult.Invalid("name", $"The name field must not be greater than {NameMaxLength} characters.");
        }

        if (await repo.PermissionNameExistsAsync(trimmed, cancellationToken))
        {
            return SaveResult.Invalid("name", "The name has already been taken.");
        }

        await repo.CreatePermissionAsync(trimmed, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Updates a manageable role's permissions from the Staff screen's per-role editor.</summary>
    public async Task<SaveResult> UpdateStaffRolePermissionsAsync(
        AuthenticatedUser actor,
        ulong roleId,
        IReadOnlyList<string> permissions,
        CancellationToken cancellationToken = default)
    {
        var current = await repo.RoleDetailAsync(roleId, cancellationToken);

        if (current is null)
        {
            return SaveResult.Invalid("role", "This role no longer exists.");
        }

        var manageable = await ManageableRolesAsync(actor, cancellationToken);

        if (!manageable.Contains(current.Name))
        {
            return SaveResult.Invalid("role", "You may not manage this role.");
        }

        var grantable = GrantablePermissions(actor);
        var selected = permissions.Where(grantable.Contains);
        var locked = current.PermissionNames.Where(p => !grantable.Contains(p));
        var final = selected.Concat(locked).Distinct().ToList();

        await repo.UpdateRoleAsync(roleId, new RoleInput(current.Name, final), cancellationToken);

        return SaveResult.Ok();
    }

    private static string? RoleNameError(string name)
    {
        if (name.Length == 0)
        {
            return "The name field is required.";
        }

        return name.Length > NameMaxLength
            ? $"The name field must not be greater than {NameMaxLength} characters."
            : null;
    }

    private async Task<string?> UniqueRoleNameError(string name, ulong? ignoreId, CancellationToken cancellationToken) =>
        await repo.RoleNameExistsAsync(name, ignoreId, cancellationToken)
            ? "The name has already been taken."
            : null;

    // ── users ────────────────────────────────────────────────────

    public Task<IReadOnlyList<UserRow>> UsersListAsync(CancellationToken cancellationToken = default) =>
        repo.UsersListAsync(cancellationToken);

    public Task<UserDetail?> UserDetailAsync(ulong userId, CancellationToken cancellationToken = default) =>
        repo.UserDetailAsync(userId, cancellationToken);

    public async Task<SaveResult> CreateUserAsync(
        AuthenticatedUser actor,
        CreateUserInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name.Trim();
        var email = input.Email.Trim();

        if (name.Length == 0)
        {
            return SaveResult.Invalid("name", "The name field is required.");
        }

        if (name.Length > NameMaxLength)
        {
            return SaveResult.Invalid("name", $"The name field must not be greater than {NameMaxLength} characters.");
        }

        if (EmailError(email) is { } emailError)
        {
            return SaveResult.Invalid("email", emailError);
        }

        if (await repo.EmailExistsAsync(email, null, cancellationToken))
        {
            return SaveResult.Invalid("email", "The email has already been taken.");
        }

        if (input.Password.Length < PasswordMinLength)
        {
            return SaveResult.Invalid("password", $"The password field must be at least {PasswordMinLength} characters.");
        }

        var assignable = await AssignableRolesAsync(actor, cancellationToken);

        if (!assignable.Contains(input.Role))
        {
            return SaveResult.Invalid("role", "The selected role is invalid.");
        }

        await repo.CreateUserAsync(input with { Name = name, Email = email }, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateUserAsync(
        AuthenticatedUser actor,
        ulong userId,
        UpdateUserInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name.Trim();
        var email = input.Email.Trim();

        if (name.Length == 0)
        {
            return SaveResult.Invalid("name", "The name field is required.");
        }

        if (name.Length > NameMaxLength)
        {
            return SaveResult.Invalid("name", $"The name field must not be greater than {NameMaxLength} characters.");
        }

        if (EmailError(email) is { } emailError)
        {
            return SaveResult.Invalid("email", emailError);
        }

        if (await repo.EmailExistsAsync(email, userId, cancellationToken))
        {
            return SaveResult.Invalid("email", "The email has already been taken.");
        }

        var assignable = await AssignableRolesAsync(actor, cancellationToken);

        if (!assignable.Contains(input.Role))
        {
            return SaveResult.Invalid("role", "The selected role is invalid.");
        }

        var current = await repo.UserDetailAsync(userId, cancellationToken);

        if (current is null)
        {
            return SaveResult.Invalid("user", "This user no longer exists.");
        }

        var grantable = GrantablePermissions(actor);
        var selected = input.Permissions.Where(grantable.Contains);
        var locked = current.DirectPermissions.Where(p => !grantable.Contains(p));
        var final = selected.Concat(locked).Distinct().ToList();

        await repo.UpdateUserAsync(userId, name, email, input.Role, final, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> DeleteUserAsync(AuthenticatedUser actor, ulong userId, CancellationToken cancellationToken = default)
    {
        if (userId == actor.Id)
        {
            return SaveResult.Invalid("user", "You cannot delete yourself.");
        }

        if (await repo.UserHasRoleAsync(userId, "super_admin", cancellationToken))
        {
            return SaveResult.Invalid("user", "Cannot delete the super admin.");
        }

        await repo.DeleteUserAsync(userId, cancellationToken);

        return SaveResult.Ok();
    }

    public Task<IReadOnlyList<StaffMember>> StaffRosterAsync(CancellationToken cancellationToken = default) =>
        repo.StaffRosterAsync(RoleNames.Staff.Where(r => r != RoleNames.SuperAdmin).ToList(), cancellationToken);

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    private static string? EmailError(string email)
    {
        if (email.Length == 0 || !EmailPattern().IsMatch(email))
        {
            return "The email field must be a valid email address.";
        }

        return email.Length > EmailMaxLength
            ? $"The email field must not be greater than {EmailMaxLength} characters."
            : null;
    }
}
