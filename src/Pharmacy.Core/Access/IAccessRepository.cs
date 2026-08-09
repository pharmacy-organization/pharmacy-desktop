namespace Pharmacy.Core.Access;

public interface IAccessRepository
{
    /// <summary>Every role name except the protected super_admin. Port of <c>Access::dynamicRoles()</c>.</summary>
    Task<IReadOnlyList<string>> DynamicRoleNamesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoleRow>> RolesListAsync(CancellationToken cancellationToken = default);

    Task<RoleDetail?> RoleDetailAsync(ulong roleId, CancellationToken cancellationToken = default);

    /// <summary>Roles matching the given names, permissions attached. Port of <c>Role::whereIn('name', ...)->with('permissions')</c>.</summary>
    Task<IReadOnlyList<RoleDetail>> RoleDetailsByNamesAsync(IReadOnlyList<string> names, CancellationToken cancellationToken = default);

    Task<bool> RoleNameExistsAsync(string name, ulong? ignoreId = null, CancellationToken cancellationToken = default);

    Task<ulong> CreateRoleAsync(RoleInput input, CancellationToken cancellationToken = default);

    Task UpdateRoleAsync(ulong roleId, RoleInput input, CancellationToken cancellationToken = default);

    Task DeleteRoleAsync(ulong roleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PermissionRow>> PermissionsListAsync(CancellationToken cancellationToken = default);

    Task<bool> PermissionNameExistsAsync(string name, CancellationToken cancellationToken = default);

    Task CreatePermissionAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Every user not holding a protected role, roles attached. Port of <c>UserController::index()</c>.</summary>
    Task<IReadOnlyList<UserRow>> UsersListAsync(CancellationToken cancellationToken = default);

    Task<UserDetail?> UserDetailAsync(ulong userId, CancellationToken cancellationToken = default);

    Task<bool> UserHasRoleAsync(ulong userId, string role, CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(string email, ulong? ignoreId = null, CancellationToken cancellationToken = default);

    Task<ulong> CreateUserAsync(CreateUserInput input, CancellationToken cancellationToken = default);

    /// <summary>Updates name/email/role and replaces direct permissions with the final resolved set.</summary>
    Task UpdateUserAsync(ulong userId, string name, string email, string role, IReadOnlyList<string> finalPermissions, CancellationToken cancellationToken = default);

    Task DeleteUserAsync(ulong userId, CancellationToken cancellationToken = default);

    /// <summary>Staff roster: users holding any of the given roles, one row each (first role only, as the web does).</summary>
    Task<IReadOnlyList<StaffMember>> StaffRosterAsync(IReadOnlyList<string> staffRoleNames, CancellationToken cancellationToken = default);
}
