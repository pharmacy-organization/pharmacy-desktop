using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Pharmacy.Desktop.Services;

/// <summary>
/// Thin wrapper over Avalonia's <see cref="IStorageProvider"/> so a view model
/// can ask for a file without holding a <see cref="TopLevel"/> reference
/// itself. <see cref="Attach"/> is called once, from the main window, at
/// startup.
/// </summary>
public sealed class FilePickerService
{
    private TopLevel? _topLevel;

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    /// <summary>Opens a native file picker filtered to CSV/text files. Null if the user cancelled.</summary>
    public async Task<PickedFile?> PickCsvFileAsync()
    {
        if (_topLevel is null)
        {
            return null;
        }

        var files = await _topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a product spreadsheet",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("CSV files") { Patterns = ["*.csv", "*.txt"] },
            ],
        });

        if (files.Count == 0)
        {
            return null;
        }

        await using var stream = await files[0].OpenReadAsync();
        using var reader = new StreamReader(stream);
        var text = await reader.ReadToEndAsync();

        return new PickedFile(files[0].Name, text);
    }
}

/// <summary>A picked file's name (for display) and its text content, already read.</summary>
public sealed record PickedFile(string Name, string Text);
