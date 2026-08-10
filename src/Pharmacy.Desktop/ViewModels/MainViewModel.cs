using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Core.Auth;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// Root view model. Owns exactly one decision: show the login screen or the
/// dashboard shell. MainWindow binds a ContentControl to
/// <see cref="CurrentPage"/> and the ViewLocator resolves the matching view.
/// </summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private readonly IServiceProvider _services;
    private readonly UserSession _session;

    public MainViewModel(IServiceProvider services, UserSession session)
    {
        _services = services;
        _session = session;
        ShowLogin();
    }

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    private void ShowLogin()
    {
        _session.SignOut();

        var login = _services.GetRequiredService<LoginViewModel>();
        login.Authenticated += OnAuthenticated;
        CurrentPage = login;
    }

    private void OnAuthenticated(AuthenticatedUser user)
    {
        if (CurrentPage is LoginViewModel login)
        {
            login.Authenticated -= OnAuthenticated;
        }

        _session.SignIn(user);

        var shell = new ShellViewModel(_services, user);
        shell.SignedOut += () =>
        {
            shell.Dispose();
            ShowLogin();
        };
        CurrentPage = shell;
    }
}
