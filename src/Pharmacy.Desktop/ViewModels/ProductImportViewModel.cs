using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Catalog;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// The bulk product importer. Port of
/// <c>dashboard/products/import.blade.php</c> / <c>ProductImportController</c>.
///
/// Only CSV/TXT is ported — the web's XLS/XLSX/SpreadsheetML paths go through
/// Maatwebsite Excel (PhpSpreadsheet underneath), a dependency this client
/// does not carry. The column contract and every business rule (code match →
/// batch, unknown code → new product, formula auto-create, per-row skip
/// rather than abort) are unchanged; see <see cref="ImportProductsService"/>.
/// </summary>
public sealed partial class ProductImportViewModel : ViewModelBase
{
    private readonly ImportProductsService _import;
    private readonly FilePickerService _filePicker;
    private IReadOnlyList<ImportRow>? _parsedRows;

    public ProductImportViewModel(
        ImportProductsService import, FilePickerService filePicker, UserSession session)
    {
        _import = import;
        _filePicker = filePicker;

        CanUse = session.Current.Can("products.import");
    }

    public bool CanUse { get; }

    /// <summary>Lets the screen ask the shell to move elsewhere — back to Products.</summary>
    public event Action<string>? NavigationRequested;

    [RelayCommand]
    private void BackToProducts() => NavigationRequested?.Invoke("products");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial string? FileName { get; set; }

    public bool HasFile => FileName is not null;

    partial void OnFileNameChanged(string? value) => OnPropertyChanged(nameof(HasFile));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => ErrorMessage is not null;

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    [ObservableProperty]
    public partial bool HasResult { get; set; }

    [ObservableProperty]
    public partial int CreatedCount { get; set; }

    [ObservableProperty]
    public partial int BatchedCount { get; set; }

    [ObservableProperty]
    public partial int SkippedCount { get; set; }

    public ObservableCollection<ImportStocked> Stocked { get; } = [];

    public ObservableCollection<ImportSkip> Skips { get; } = [];

    public bool HasSkips => Skips.Count > 0;

    [RelayCommand]
    private async Task ChooseFileAsync()
    {
        ErrorMessage = null;

        try
        {
            var picked = await _filePicker.PickCsvFileAsync();

            if (picked is null)
            {
                return;
            }

            _parsedRows = ProductImportCsv.Parse(picked.Text);
            FileName = picked.Name;

            if (_parsedRows.Count == 0)
            {
                ErrorMessage = "That file has no data rows.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not read the file. {ex.Message}";
            FileName = null;
            _parsedRows = null;
        }
    }

    private bool CanImport => HasFile && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportAsync()
    {
        if (_parsedRows is not { Count: > 0 } rows)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;

        try
        {
            var summary = await _import.ImportAsync(rows);

            CreatedCount = summary.Created;
            BatchedCount = summary.Batched;
            SkippedCount = summary.Skipped;

            Stocked.Clear();
            foreach (var item in summary.Stocked)
            {
                Stocked.Add(item);
            }

            Skips.Clear();
            foreach (var skip in summary.Skips)
            {
                Skips.Add(skip);
            }

            OnPropertyChanged(nameof(HasSkips));
            HasResult = true;

            FileName = null;
            _parsedRows = null;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Import failed. {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
