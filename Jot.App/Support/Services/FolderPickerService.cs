using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Jot.App.Support.Services;

public class FolderPickerService : IFolderPickerService
{
    public async Task<string?> PickFolderAsync(string title, string? startPath)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window })
            return null;

        // The picker can only open somewhere that exists, so walk up to the nearest folder that does.
        var start = startPath;
        while (!string.IsNullOrEmpty(start) && !Directory.Exists(start))
            start = Path.GetDirectoryName(start);

        var startFolder = string.IsNullOrEmpty(start)
            ? null
            : await window.StorageProvider.TryGetFolderFromPathAsync(start);

        var result = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = startFolder
        });

        return result.Count == 0 ? null : result[0].TryGetLocalPath();
    }
}
