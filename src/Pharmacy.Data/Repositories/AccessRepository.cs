using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Access;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Port of the data access behind <c>UserController</c>, <c>RoleController</c>
/// and <c>RolePermissionController</c> — users, Spatie roles/permissions, and
/// the morph pivots (<c>model_has_roles</c>/<c>model_has_permissions</c>)
/// that tie them to a user.
/// </summary>
public sealed class AccessRepository(IDbContextFactory<PharmacyDbContext> contextFactory) : IAccessRepository
{
    /// <summary>Spatie stores the owning model's class name in <c>model_type</c>; must match the web app exactly.</summary>
    private const string UserModelType = @"App\Models\User";

    private const string ProtectedRole = "super_admin";

    public async Task<IReadOnlyList<string>> DynamicRoleNamesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Roles
            .AsNoTracking()
            .Where(r => r.Name != ProtectedRole)
            .OrderBy(r => r.Name)
            .Select(r => r.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RoleRow>> RolesListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Roles
            .AsNoTracking()
            .Select(r => new
            {
                r.Id,
                r.Name,
                PermissionCount = r.Permissions.Count,
                UserCount = r.ModelHasRoles.Count(m => m.ModelType == UserModelType),
            })
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new RoleRow(r.Id, r.Name, r.PermissionCount, r.UserCount)).ToList();
    }

    public async Task<RoleDetail?> RoleDetailAsync(ulong roleId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var role = await db.Roles
            .AsNoTracking()
            .Include(r => r.Permissions)
            .FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken);

        return role is null
            ? null
            : new RoleDetail(role.Id, role.Name, role.Permissions.Select(p => p.Name).ToList());
    }

    public async Task<IReadOnlyList<RoleDetail>> RoleDetailsByNamesAsync(
        IReadOnlyList<string> names,
        CancellationToken cancellationToken = default)
    {
        if (names.Count == 0)
        {
            return [];
        }

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var roles = await db.Roles
            .AsNoTracking()
            .Include(r => r.Permissions)
            .Where(r => names.Contains(r.Name))
            .ToListAsync(cancellationToken);

        return roles.Select(r => new RoleDetail(r.Id, r.Name, r.Permissions.Select(p => p.Name).ToList())).ToList();
    }

    public async Task<bool> RoleNameExistsAsync(
        string name,
        ulong? ignoreId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Roles.AnyAsync(r => r.Name == name && (ignoreId == null || r.Id != ignoreId), cancellationToken);
    }

    public Task<ulong> CreateRoleAsync(RoleInput input, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var now = DateTime.Now;
                var role = new Role { Name = input.Name, GuardName = "web", CreatedAt = now, UpdatedAt = now };
                db.Roles.Add(role);
                await db.SaveChangesAsync(token);

                if (input.Permissions.Count > 0)
                {
                    var perms = await db.Permissions.Where(p => input.Permissions.Contains(p.Name)).ToListAsync(token);

                    foreach (var perm in perms)
                    {
                        role.Permissions.Add(perm);
                    }

                    await db.SaveChangesAsync(token);
                }

                return role.Id;
            },
            cancellationToken);

    public Task UpdateRoleAsync(ulong roleId, RoleInput input, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var role = await db.Roles.Include(r => r.Permissions).FirstAsync(r => r.Id == roleId, token);

                role.Name = input.Name;
                role.UpdatedAt = DateTime.Now;
                role.Permissions.Clear();

                if (input.Permissions.Count > 0)
                {
                    var perms = await db.Permissions.Where(p => input.Permissions.Contains(p.Name)).ToListAsync(token);

                    foreach (var perm in perms)
                    {
                        role.Permissions.Add(perm);
                    }
                }

                await db.SaveChangesAsync(token);
            },
            cancellationToken);

    public async Task DeleteRoleAsync(ulong roleId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Roles.Where(r => r.Id == roleId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PermissionRow>> PermissionsListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new { p.Name, p.GuardName })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new PermissionRow(r.Name, r.GuardName)).ToList();
    }

    public async Task<bool> PermissionNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Permissions.AnyAsync(p => p.Name == name, cancellationToken);
    }

    public async Task CreatePermissionAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.Now;

        db.Permissions.Add(new Permission { Name = name, GuardName = "web", CreatedAt = now, UpdatedAt = now });

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserRow>> UsersListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var superAdminUserIds = await db.ModelHasRoles
            .AsNoTracking()
            .Where(m => m.ModelType == UserModelType && m.Role.Name == ProtectedRole)
            .Select(m => m.ModelId)
            .ToListAsync(cancellationToken);

        var users = await db.Users
            .AsNoTracking()
            .Where(u => u.DeletedAt == null && !superAdminUserIds.Contains(u.Id))
            .OrderBy(u => u.Name)
            .ToListAsync(cancellationToken);

        var userIds = users.Select(u => u.Id).ToList();

        var roleLinks = await db.ModelHasRoles
            .AsNoTracking()
            .Where(m => m.ModelType == UserModelType && userIds.Contains(m.ModelId))
            .Select(m => new { m.ModelId, RoleName = m.Role.Name })
            .ToListAsync(cancellationToken);

        var rolesByUser = roleLinks
            .GroupBy(x => x.ModelId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.RoleName).ToList());

        return users
            .Select(u => new UserRow(u.Id, u.Name, u.Email, u.Image, rolesByUser.GetValueOrDefault(u.Id, [])))
            .ToList();
    }

    public async Task<UserDetail?> UserDetailAsync(ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var role = await db.ModelHasRoles
            .AsNoTracking()
            .Where(m => m.ModelId == userId && m.ModelType == UserModelType)
            .Select(m => m.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        var direct = await db.ModelHasPermissions
            .AsNoTracking()
            .Where(m => m.ModelId == userId && m.ModelType == UserModelType)
            .Select(m => m.Permission.Name)
            .ToListAsync(cancellationToken);

        return new UserDetail(user.Id, user.Name, user.Email, role, direct);
    }

    public async Task<bool> UserHasRoleAsync(ulong userId, string role, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.ModelHasRoles.AnyAsync(
            m => m.ModelId == userId && m.ModelType == UserModelType && m.Role.Name == role,
            cancellationToken);
    }

    public async Task<bool> EmailExistsAsync(
        string email,
        ulong? ignoreId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Users.AnyAsync(u => u.Email == email && (ignoreId == null || u.Id != ignoreId), cancellationToken);
    }

    public Task<ulong> CreateUserAsync(CreateUserInput input, CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var now = DateTime.Now;

                var user = new User
                {
                    Name = input.Name,
                    Email = input.Email,
                    Password = BCrypt.Net.BCrypt.HashPassword(input.Password),
                    EmailVerifiedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                db.Users.Add(user);
                await db.SaveChangesAsync(token);

                var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == input.Role, token);

                if (role is not null)
                {
                    db.ModelHasRoles.Add(new ModelHasRole { RoleId = role.Id, ModelType = UserModelType, ModelId = user.Id });
                    await db.SaveChangesAsync(token);
                }

                return user.Id;
            },
            cancellationToken);

    public Task UpdateUserAsync(
        ulong userId,
        string name,
        string email,
        string role,
        IReadOnlyList<string> finalPermissions,
        CancellationToken cancellationToken = default) =>
        Transactional.RunAsync(
            contextFactory,
            async (db, token) =>
            {
                var user = await db.Users.FirstAsync(u => u.Id == userId, token);
                user.Name = name;
                user.Email = email;
                user.UpdatedAt = DateTime.Now;
                await db.SaveChangesAsync(token);

                var existingRoleLinks = await db.ModelHasRoles
                    .Where(m => m.ModelId == userId && m.ModelType == UserModelType)
                    .ToListAsync(token);
                db.ModelHasRoles.RemoveRange(existingRoleLinks);

                var roleEntity = await db.Roles.FirstOrDefaultAsync(r => r.Name == role, token);

                if (roleEntity is not null)
                {
                    db.ModelHasRoles.Add(new ModelHasRole { RoleId = roleEntity.Id, ModelType = UserModelType, ModelId = userId });
                }

                await db.SaveChangesAsync(token);

                var existingPermLinks = await db.ModelHasPermissions
                    .Where(m => m.ModelId == userId && m.ModelType == UserModelType)
                    .ToListAsync(token);
                db.ModelHasPermissions.RemoveRange(existingPermLinks);

                if (finalPermissions.Count > 0)
                {
                    var permEntities = await db.Permissions
                        .Where(p => finalPermissions.Contains(p.Name))
                        .ToListAsync(token);

                    foreach (var perm in permEntities)
                    {
                        db.ModelHasPermissions.Add(new ModelHasPermission
                        {
                            PermissionId = perm.Id,
                            ModelType = UserModelType,
                            ModelId = userId,
                        });
                    }
                }

                await db.SaveChangesAsync(token);
            },
            cancellationToken);

    public async Task DeleteUserAsync(ulong userId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.DeletedAt, DateTime.Now)
                    .SetProperty(u => u.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task<IReadOnlyList<StaffMember>> StaffRosterAsync(
        IReadOnlyList<string> staffRoleNames,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var roles = await db.Roles
            .AsNoTracking()
            .Include(r => r.Permissions)
            .Where(r => staffRoleNames.Contains(r.Name))
            .ToListAsync(cancellationToken);

        var roleIds = roles.Select(r => r.Id).ToList();
        var permsByRole = roles.ToDictionary(r => r.Id, r => r.Permissions.Select(p => p.Name).ToHashSet());

        var links = await db.ModelHasRoles
            .AsNoTracking()
            .Where(m => m.ModelType == UserModelType && roleIds.Contains(m.RoleId))
            .ToListAsync(cancellationToken);

        var firstLinkByUser = links.GroupBy(l => l.ModelId).ToDictionary(g => g.Key, g => g.First());
        var userIds = firstLinkByUser.Keys.ToList();

        var users = await db.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.DeletedAt == null)
            .OrderBy(u => u.Name)
            .ToListAsync(cancellationToken);

        var directLinks = await db.ModelHasPermissions
            .AsNoTracking()
            .Where(m => m.ModelType == UserModelType && userIds.Contains(m.ModelId))
            .Select(m => new { m.ModelId, PermName = m.Permission.Name })
            .ToListAsync(cancellationToken);

        var directByUser = directLinks
            .GroupBy(x => x.ModelId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.PermName).ToHashSet());

        var roleNameById = roles.ToDictionary(r => r.Id, r => r.Name);

        return users
            .Select(u =>
            {
                var link = firstLinkByUser[u.Id];
                var roleName = roleNameById[link.RoleId];
                var rolePerms = permsByRole.GetValueOrDefault(link.RoleId, []);
                var direct = directByUser.GetValueOrDefault(u.Id, []);
                var total = rolePerms.Union(direct).Count();

                return new StaffMember(u.Id, u.Name, u.Email, roleName, total);
            })
            .ToList();
    }
}
