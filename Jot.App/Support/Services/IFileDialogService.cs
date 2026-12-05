namespace Jot.App.Support.Services;

public interface IFileDialogService
{
    /// <summary>Prompts for where to save a JSON file. Returns its path, or null if the user cancelled.</summary>
    Task<string?> PickJsonFileToSave(string title, string suggestedFileName);

    /// <summary>Prompts for a JSON file to open. Returns its path, or null if the user cancelled.</summary>
    Task<string?> PickJsonFileToOpen(string title);
}
