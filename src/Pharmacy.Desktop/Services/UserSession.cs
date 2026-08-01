using System;
using Pharmacy.Core.Auth;

namespace Pharmacy.Desktop.Services;

/// <summary>
/// Holds the signed-in user for the life of the process. The web app keeps
/// this in the session cookie; a desktop client keeps it in memory and loses
/// it on exit, which is what a shared till wants.
/// </summary>
public sealed class UserSession
{
    public AuthenticatedUser? User { get; private set; }

    public bool IsAuthenticated => User is not null;

    /// <summary>Throws if nothing is signed in — use only past the login gate.</summary>
    public AuthenticatedUser Current =>
        User ?? throw new InvalidOperationException("No user is signed in.");

    public void SignIn(AuthenticatedUser user) => User = user;

    public void SignOut() => User = null;
}
