using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Jot.App.Support.Services;

/// <summary>Wraps Avalonia's StorageProvider, which is only reachable through a TopLevel.</summary>
public class FileDialogService : IFileDialogService
{
    private static readonly FilePickerFileType JsonFiles = new("JSON files") { Patterns = ["*.json"] };

    public async Task<string?> PickJsonFileToSave(string title, string suggestedFileName)
    {
        var file = await GetStorageProvider().SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "json",
            FileTypeChoices = [JsonFiles]
        });

        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickJsonFileToOpen(string title)
    {
        var files = await GetStorageProvider().OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [JsonFiles]
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    private static IStorageProvider GetStorageProvider()
    {
        var topLevel = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? TopLevel.GetTopLevel(desktop.MainWindow)
            : null;

        return topLevel?.StorageProvider
            ?? throw new InvalidOperationException("Cannot access the file picker.");
    }
}
