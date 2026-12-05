using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Services.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Sections.Administration;

public partial class AdministrationViewModel(
    ISendMessage mainWindow,
    ISettingsService settingsService,
    IFileDialogService fileDialogService,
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

        await MainWindow.SendMessage(this, AppMessageConstants.SETTINGS_IMPORTED);
        OnPropertyChanged(nameof(NotesRoot));
        Report(true, string.IsNullOrEmpty(result.Reason)
            ? $"Settings imported from {path}"
            : $"Settings imported from {path}. {result.Reason}");
    }

    private void Report(bool succeeded, string? message)
    {
        SuccessMessage = succeeded ? message : null;
        ErrorMessage = succeeded ? null : message;
    }
}
