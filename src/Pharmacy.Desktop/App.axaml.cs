using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Desktop.ViewModels;
using Pharmacy.Desktop.Views;

namespace Pharmacy.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        AppHost.Build();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (Environment.GetEnvironmentVariable("PROBE_SHELL") == "1")
            {
                var probeUser = new Pharmacy.Core.Auth.AuthenticatedUser
                {
                    Id = 1,
                    Name = "Shoaib Ahmed",
                    Email = "shoai@pharmace.test",
                    Roles = new HashSet<string> { "super_admin" },
                    Permissions = new HashSet<string>(),
                };
                AppHost.Services.GetRequiredService<Pharmacy.Desktop.Services.UserSession>().SignIn(probeUser);
                desktop.MainWindow = new Avalonia.Controls.Window
                {
                    Width = 1280,
                    Height = 860,
                    Title = "KPPharmacy",
                    Content = new ShellView
                    {
                        DataContext = new ShellViewModel(AppHost.Services, probeUser),
                    },
                };
                base.OnFrameworkInitializationCompleted();
                return;
            }

            desktop.MainWindow = new MainWindow
            {
                DataContext = AppHost.Services.GetRequiredService<MainViewModel>(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
