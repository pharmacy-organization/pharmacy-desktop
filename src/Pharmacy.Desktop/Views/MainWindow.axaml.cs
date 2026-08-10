using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // A Window is a TopLevel from construction, so the file picker can
        // attach immediately rather than waiting for Opened.
        AppHost.Services.GetRequiredService<FilePickerService>().Attach(this);
    }
}