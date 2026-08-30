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

    /// <summary>
    /// Whether the Financials report's access-code gate has been cleared this
    /// sign-in. Port of the web app's <c>financials_unlocked</c> session flag
    /// (<c>FinancialController</c>) — a desktop session has no per-tab cookie,
    /// so it lives here instead and clears on sign-out the same way a web
    /// session dies at logout.
    /// </summary>
    public bool FinancialsUnlocked { get; set; }

    public void SignIn(AuthenticatedUser user) => User = user;

    public void SignOut()
    {
        User = null;
        FinancialsUnlocked = false;
    }
}
