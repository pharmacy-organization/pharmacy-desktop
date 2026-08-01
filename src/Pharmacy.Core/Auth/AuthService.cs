namespace Pharmacy.Core.Auth;

public sealed record AuthResult(AuthenticatedUser? User, string? Error)
{
    public bool Succeeded => User is not null;

    public static AuthResult Ok(AuthenticatedUser user) => new(user, null);

    public static AuthResult Fail(string error) => new(null, error);
}

/// <summary>
/// Credential check against the shared users table. Laravel writes bcrypt
/// hashes with the <c>$2y$</c> prefix, which BCrypt.Net verifies natively —
/// so one password works on both the web app and this client.
/// </summary>
public sealed class AuthService(IUserAuthRepository users)
{
    /// <summary>Shown for both "no such user" and "wrong password" so the form never reveals which.</summary>
    private const string InvalidCredentials = "These credentials do not match our records.";

    public async Task<AuthResult> AttemptAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return AuthResult.Fail("Enter your email address.");
        }

        if (string.IsNullOrEmpty(password))
        {
            return AuthResult.Fail("Enter your password.");
        }

        var credentials = await users.FindByEmailAsync(email.Trim(), cancellationToken);

        if (credentials is null)
        {
            // Hash a throwaway value so a missing user costs the same time as a
            // wrong password — otherwise response timing enumerates accounts.
            BCrypt.Net.BCrypt.Verify(password, DummyHash);
            return AuthResult.Fail(InvalidCredentials);
        }

        if (!VerifyPassword(password, credentials.PasswordHash))
        {
            return AuthResult.Fail(InvalidCredentials);
        }

        var user = new AuthenticatedUser
        {
            Id = credentials.Id,
            Name = credentials.Name,
            Email = credentials.Email,
            Image = credentials.Image,
            Roles = credentials.Roles,
            Permissions = credentials.Permissions,
        };

        if (!user.IsStaff)
        {
            // Website-only accounts have no back-office role. The web app sends
            // them to /profile; this client has nothing to show them.
            return AuthResult.Fail("This account does not have back-office access.");
        }

        return AuthResult.Ok(user);
    }

    /// <summary>A valid bcrypt hash of a value nothing will ever match.</summary>
    private const string DummyHash =
        "$2y$12$C6UzMDM.H6dfI/f/IKcEe.0000000000000000000000000000000000";

    private static bool VerifyPassword(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            // Hash written by something other than bcrypt — treat as a failure
            // rather than letting the exception reach the UI.
            return false;
        }
    }
}
