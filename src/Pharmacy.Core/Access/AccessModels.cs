namespace Pharmacy.Core.Access;

/// <summary>One role on the Roles & Permissions listing.</summary>
public sealed record RoleRow(ulong Id, string Name, int PermissionCount, int UserCount)
{
    public bool IsProtected => Name == "super_admin";

    public string PermissionsDisplay => IsProtected ? "all (bypass)" : PermissionCount.ToString();

    public bool IsAdminRole => Name == "admin";

    public bool IsPharmacistRole => Name == "pharmacist";

    public bool IsHelperRole => Name == "helper";
}

/// <summary>A role plus the permissions it currently holds, for the editor.</summary>
public sealed record RoleDetail(ulong Id, string Name, IReadOnlyList<string> PermissionNames);

public sealed record PermissionRow(string Name, string Guard);

/// <summary>One user on the Users listing.</summary>
public sealed record UserRow(ulong Id, string Name, string Email, string? Image, IReadOnlyList<string> Roles)
{
    public bool IsSuperAdmin => Roles.Contains("super_admin");

    public bool IsWebsiteUser => Roles.Count == 0;

    /// <summary>The single uppercase initial the placeholder avatar shows in place of an uploaded image.</summary>
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
}

/// <summary>A user plus their role and direct permissions, for the editor.</summary>
public sealed record UserDetail(ulong Id, string Name, string Email, string? Role, IReadOnlyList<string> DirectPermissions);

/// <summary>One row of the Staff roster.</summary>
public sealed record StaffMember(ulong Id, string Name, string Email, string Role, int GrantedPermissionCount)
{
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";

    public bool IsAdminRole => Role == "admin";

    public bool IsPharmacistRole => Role == "pharmacist";

    public bool IsHelperRole => Role == "helper";
}

public sealed record CreateUserInput(string Name, string Email, string Password, string Role);

public sealed record UpdateUserInput(string Name, string Email, string Role, IReadOnlyList<string> Permissions);

public sealed record RoleInput(string Name, IReadOnlyList<string> Permissions);
