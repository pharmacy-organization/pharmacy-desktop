namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\Role</c>. These four are the canonical
/// seeded roles; admins can also create dynamic roles at runtime, which exist
/// only as rows in the <c>roles</c> table and have no member here.
/// </summary>
public enum RoleName
{
    SuperAdmin,
    Admin,
    Pharmacist,
    Helper,
}

public static class RoleNames
{
    public const string SuperAdmin = "super_admin";
    public const string Admin = "admin";
    public const string Pharmacist = "pharmacist";
    public const string Helper = "helper";

    /// <summary>Roles that get the back-office dashboard (<c>Role::staff()</c>).</summary>
    public static readonly IReadOnlySet<string> Staff = new HashSet<string>(StringComparer.Ordinal)
    {
        SuperAdmin,
        Admin,
        Pharmacist,
        Helper,
    };

    public static string Value(this RoleName role) => role switch
    {
        RoleName.SuperAdmin => SuperAdmin,
        RoleName.Admin => Admin,
        RoleName.Pharmacist => Pharmacist,
        RoleName.Helper => Helper,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
    };
}
