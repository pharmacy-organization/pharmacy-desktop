using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Auth;
using Pharmacy.Data.Context;

namespace Pharmacy.Data.Repositories;

public sealed class UserAuthRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : IUserAuthRepository
{
    /// <summary>
    /// Spatie stores the owning model's class name in <c>model_type</c>. It is
    /// the Laravel class, so this literal must match the web app exactly.
    /// </summary>
    private const string UserModelType = @"App\Models\User";

    public async Task<UserCredentials?> FindByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // MySQL's default collation is case-insensitive, so this matches
        // Laravel's own lookup without a lower() that would skip the index.
        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Email == email && u.DeletedAt == null)
            .Select(u => new { u.Id, u.Name, u.Email, u.Image, u.Password })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        var roleIds = await db.ModelHasRoles
            .AsNoTracking()
            .Where(r => r.ModelId == user.Id && r.ModelType == UserModelType)
            .Select(r => r.RoleId)
            .ToListAsync(cancellationToken);

        var roles = await db.Roles
            .AsNoTracking()
            .Where(r => roleIds.Contains(r.Id))
            .Select(r => r.Name)
            .ToListAsync(cancellationToken);

        // Permissions inherited from the user's roles (role_has_permissions).
        var rolePermissions = await db.Permissions
            .AsNoTracking()
            .Where(p => p.Roles.Any(r => roleIds.Contains(r.Id)))
            .Select(p => p.Name)
            .ToListAsync(cancellationToken);

        // Permissions granted straight to the user (model_has_permissions).
        var directPermissions = await db.ModelHasPermissions
            .AsNoTracking()
            .Where(p => p.ModelId == user.Id && p.ModelType == UserModelType)
            .Select(p => p.Permission.Name)
            .ToListAsync(cancellationToken);

        return new UserCredentials(
            user.Id,
            user.Name,
            user.Email,
            user.Image,
            user.Password,
            new HashSet<string>(roles, StringComparer.Ordinal),
            new HashSet<string>(rolePermissions.Concat(directPermissions), StringComparer.Ordinal));
    }
}
