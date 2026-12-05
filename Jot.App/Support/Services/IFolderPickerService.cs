namespace Jot.App.Support.Services;

public interface IFolderPickerService
{
    /// <summary>Shows the system folder picker. Returns the chosen folder, or null if the user cancelled.</summary>
    Task<string?> PickFolderAsync(string title, string? startPath);
}
