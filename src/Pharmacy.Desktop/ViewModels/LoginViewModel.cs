using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Auth;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// Login screen — the app's entry point. Mirrors auth/login.blade.php plus the
/// LoginController behaviour: credentials are checked against the shared users
/// table, and only staff accounts get in.
/// </summary>
public sealed partial class LoginViewModel(AuthService auth) : ViewModelBase
{
    /// <summary>Raised once credentials check out; the root view model swaps in the shell.</summary>
    public event Action<AuthenticatedUser>? Authenticated;

    [ObservableProperty]
    public partial string Email { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RememberDevice { get; set; }

    /// <summary>Drives the eye toggle; PasswordChar is cleared when true.</summary>
    [ObservableProperty]
    public partial bool ShowPassword { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    public partial bool IsBusy { get; set; }

    public string SubmitLabel => IsBusy ? "Signing in…" : "Log In";

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(SubmitLabel));

    /// <summary>Set while the view model clears the password itself, so that does not count as typing.</summary>
    private bool _clearingFields;

    // Typing again dismisses the previous failure, the way a fresh page load does.
    partial void OnEmailChanged(string value) => ClearErrorOnInput();

    partial void OnPasswordChanged(string value) => ClearErrorOnInput();

    private void ClearErrorOnInput()
    {
        if (!_clearingFields)
        {
            ErrorMessage = null;
        }
    }

    [RelayCommand]
    private void TogglePasswordVisibility() => ShowPassword = !ShowPassword;

    private bool CanSubmit => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            var result = await auth.AttemptAsync(Email, Password);

            ClearPassword();

            if (!result.Succeeded)
            {
                ErrorMessage = result.Error;
                return;
            }

            Authenticated?.Invoke(result.User!);
        }
        catch (Exception ex)
        {
            // Almost always the DB being unreachable. Say so plainly rather
            // than showing a raw MySqlException to a cashier.
            ErrorMessage = $"Could not reach the pharmacy database. {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Never leave a plaintext password sitting in memory after an attempt.</summary>
    private void ClearPassword()
    {
        _clearingFields = true;
        Password = string.Empty;
        _clearingFields = false;
    }
}
