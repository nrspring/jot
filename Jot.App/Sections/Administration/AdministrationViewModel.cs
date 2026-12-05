using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Services.Interfaces;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Sections.Administration;

public partial class AdministrationViewModel(
    ISendMessage mainWindow,
    ISettingsService settingsService,
    IProjectService projectService,
    IFileDialogService fileDialogService,
    IFolderPickerService folderPickerService,
    IAppConfig appConfig) : PageViewModel(mainWindow)
{
    private const string DefaultExportFileName = "jot-settings.json";

    /// <summary>The parent folder of all projects.</summary>
    public string NotesRoot => settingsService.NotesRoot ?? "Not set";

    /// <summary>Where the live settings are kept.</summary>
    public string SettingsFilePath => appConfig.SettingsFilePath;

    [ObservableProperty]
    private string? successMessage;

    [ObservableProperty]
    private string? errorMessage;

    #region Notes folder

    /// <summary>A folder the user picked that is waiting on their say-so, because Jot would change what is in it.</summary>
    [ObservableProperty]
    private string? pendingNotesRoot;

    [ObservableProperty]
    private bool isConfirmingNotesRoot;

    [ObservableProperty]
    private string pendingNotesRootMessage = string.Empty;

    /// <summary>
    /// Asks for a folder and repoints Jot at it. Nothing is moved: the projects in the old folder stay where they are.
    /// </summary>
    [RelayCommand]
    public async Task ChangeNotesRoot()
    {
        var picked = await folderPickerService.PickFolderAsync("Choose the folder your projects are in", settingsService.NotesRoot);
        if (picked is null)
            return;

        CancelNotesRootChange();

        if (SameFolder(picked, settingsService.NotesRoot))
        {
            Report(true, "Jot is already using that folder.");
            return;
        }

        // Every subfolder of the new folder becomes a project and is given a settings file, so if there are
        // folders in it Jot didn't make, say so before touching them.
        var summary = projectService.Inspect(picked);
        if (summary.Unregistered > 0)
        {
            PendingNotesRoot = picked;
            PendingNotesRootMessage = summary.Unregistered == 1
                ? "This folder has 1 subfolder that isn't a Jot project yet. Jot will treat it as one and add a settings file to it, and offer to rename it if its name doesn't follow Jot's rules."
                : $"This folder has {summary.Unregistered} subfolders that aren't Jot projects yet. Jot will treat each as a project and add a settings file to it, and offer to rename any whose names don't follow Jot's rules.";
            IsConfirmingNotesRoot = true;
            return;
        }

        await ApplyNotesRoot(picked);
    }

    [RelayCommand]
    public async Task ConfirmNotesRoot()
    {
        if (PendingNotesRoot is { } folder)
            await ApplyNotesRoot(folder);

        CancelNotesRootChange();
    }

    [RelayCommand]
    public void CancelNotesRootChange()
    {
        IsConfirmingNotesRoot = false;
        PendingNotesRoot = null;
    }

    private async Task ApplyNotesRoot(string folder)
    {
        var result = settingsService.SetNotesRoot(folder);
        if (!result.Succeeded)
        {
            Report(false, result.Reason);
            return;
        }

        OnPropertyChanged(nameof(NotesRoot));
        await MainWindow.SendMessage(this, AppMessageConstants.SETTINGS_CHANGED);
        Report(true, $"Notes folder changed to {settingsService.NotesRoot}. Your existing notes were not moved.");
    }

    private static bool SameFolder(string a, string? b) =>
        b is not null && string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);

    #endregion

    #region Export and import

    [RelayCommand]
    public async Task ExportSettings()
    {
        var path = await fileDialogService.PickJsonFileToSave("Export settings", DefaultExportFileName);
        if (path is null)
            return;

        var result = settingsService.Export(path);
        Report(result.Succeeded, result.Succeeded ? $"Settings exported to {path}" : result.Reason);
    }

    [RelayCommand]
    public async Task ImportSettings()
    {
        var path = await fileDialogService.PickJsonFileToOpen("Import settings");
        if (path is null)
            return;

        var result = settingsService.Import(path);
        if (!result.Succeeded)
        {
            Report(false, result.Reason);
            return;
        }

        await MainWindow.SendMessage(this, AppMessageConstants.SETTINGS_CHANGED);
        OnPropertyChanged(nameof(NotesRoot));
        Report(true, string.IsNullOrEmpty(result.Reason)
            ? $"Settings imported from {path}"
            : $"Settings imported from {path}. {result.Reason}");
    }

    #endregion

    private void Report(bool succeeded, string? message)
    {
        SuccessMessage = succeeded ? message : null;
        ErrorMessage = succeeded ? null : message;
    }
}
