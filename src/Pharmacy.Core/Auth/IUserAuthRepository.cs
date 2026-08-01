namespace Pharmacy.Core.Auth;

/// <summary>
/// A user row plus its resolved Spatie roles/permissions, as read from the DB.
/// Carries the bcrypt hash — never let this escape <see cref="AuthService"/>.
/// </summary>
public sealed record UserCredentials(
    ulong Id,
    string Name,
    string Email,
    string? Image,
    string PasswordHash,
    IReadOnlySet<string> Roles,
    IReadOnlySet<string> Permissions);

/// <summary>
/// Implemented in Pharmacy.Data. Declared here so Pharmacy.Core stays free of
/// EF Core — the layering rule in CLAUDE.md.
/// </summary>
public interface IUserAuthRepository
{
    /// <summary>
    /// Case-insensitive email lookup, excluding soft-deleted users
    /// (<c>deleted_at IS NULL</c>). Returns null when no such user exists.
    /// </summary>
    Task<UserCredentials?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);
}
