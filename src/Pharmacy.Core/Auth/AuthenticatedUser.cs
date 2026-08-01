using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Auth;

/// <summary>
/// The signed-in user plus the flattened role and permission sets Spatie
/// resolves for them. Immutable — a permission change requires a fresh login,
/// exactly as the web app requires a fresh request.
/// </summary>
public sealed class AuthenticatedUser
{
    public required ulong Id { get; init; }

    public required string Name { get; init; }

    public required string Email { get; init; }

    /// <summary>Raw <c>users.image</c> value; may be a remote URL or a storage path.</summary>
    public string? Image { get; init; }

    public required IReadOnlySet<string> Roles { get; init; }

    /// <summary>Permissions granted via roles plus any granted directly.</summary>
    public required IReadOnlySet<string> Permissions { get; init; }

    /// <summary>
    /// Mirrors <c>Gate::before</c> in the web app's AppServiceProvider —
    /// super_admin passes every check. Keep this the only bypass.
    /// </summary>
    public bool IsSuperAdmin => Roles.Contains(RoleNames.SuperAdmin);

    public bool Can(string permission) => IsSuperAdmin || Permissions.Contains(permission);

    public bool CanAny(params string[] permissions) => permissions.Any(Can);

    public bool HasRole(string role) => Roles.Contains(role);

    /// <summary>Holds any back-office role (<c>User::isStaff()</c>).</summary>
    public bool IsStaff => Roles.Any(RoleNames.Staff.Contains);

    /// <summary>First role name, or "member" — matches the sidebar footer in the web app.</summary>
    public string PrimaryRole => Roles.FirstOrDefault() ?? "member";

    public string Initial =>
        string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();
}
