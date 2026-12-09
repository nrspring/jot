using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.ViewModels;
using Jot.App.Support.Constants;
using Jot.App.Support.Services;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Sections.Administration;

public partial class AdministrationViewModel(
    ISendMessage mainWindow,
    ISettingsService settingsService,
    IProjectService projectService,
    IFileDialogService fileDialogService,
    IFolderPickerService folderPickerService,
    IAppConfig appConfig,
    IPluginCatalog pluginCatalog,
    IPluginLog pluginLog,
    IAppLog log,
    IPluginRemovals pluginRemovals,
    IAppRestarter restarter) : PageViewModel(mainWindow), IPluginRowHost
{
    private const string DefaultExportFileName = "jot-settings.json";

    #region Plugins

    /// <summary>The folder plugins are dropped into, one subfolder each.</summary>
    public string PluginsFolder => pluginCatalog.PluginsFolder is { Length: > 0 } folder ? folder : "Not set";

    /// <summary>Where plugin problems are written.</summary>
    public string PluginLogPath => pluginLog.FilePath;

    private ObservableCollection<PluginRow>? _plugins;

    /// <summary>One row for each plugin folder found when Jot started. A row goes when its plugin is removed.</summary>
    public ObservableCollection<PluginRow> Plugins
    {
        get
        {
            if (_plugins is null)
            {
                _plugins = new ObservableCollection<PluginRow>(BuildRows(pluginCatalog, pluginLog, pluginRemovals.UsesRecycleBin, this));
                _plugins.CollectionChanged += (_, _) =>
                {
                    OnPropertyChanged(nameof(HasPlugins));
                    OnPropertyChanged(nameof(HasNoPlugins));
                };
            }

            return _plugins;
        }
    }

    public bool HasPlugins => Plugins.Count > 0;

    public bool HasNoPlugins => Plugins.Count == 0;

    #region Removing a plugin

    void IPluginRowHost.BeginRemove(PluginRow row)
    {
        // One question at a time.
        foreach (var other in Plugins)
            other.IsConfirmingRemove = false;

        row.RemoveProblem = null;
        row.IsConfirmingRemove = true;
    }

    void IPluginRowHost.CancelRemove(PluginRow row) => row.IsConfirmingRemove = false;

    async Task IPluginRowHost.ConfirmRemoveAsync(PluginRow row)
    {
        row.IsConfirmingRemove = false;
        row.RemoveProblem = null;
        row.IsBusy = true;
        var restarting = false;
        try
        {
            if (row.NeedsRestartToRemove)
            {
                // A running plugin's files are locked until Jot closes: the folder is written to a list, and the copy of
                // Jot that starts after this one closes removes it before it loads anything.
                if (!pluginRemovals.AddPending(row.FolderPath))
                {
                    row.RemoveProblem = "Jot couldn't save the list of plugins to remove, so it can't remove this one by restarting. Nothing was changed.";
                    return;
                }

                if (!restarter.Request())
                {
                    pluginRemovals.DropPending();
                    row.RemoveProblem = "Jot couldn't restart itself. Nothing was changed.";
                    return;
                }

                // The window is closing; the row says so until Jot is gone.
                restarting = true;
                return;
            }

            var problem = await pluginRemovals.RemoveNowAsync(row.FolderPath);
            if (problem is null)
            {
                Plugins.Remove(row);
                Report(true, $"Removed {row.Title}. Jot no longer counts it as allowed.");
            }
            else
            {
                row.RemoveProblem = $"Couldn't remove it: {problem}";
            }
        }
        finally
        {
            if (!restarting)
                row.IsBusy = false;
        }
    }

    #endregion

    /// <summary>
    /// True once the notes folder has been changed since Jot started. Plugins are only found at startup, so the new
    /// folder's aren't loaded until Jot is restarted, and the ones loaded hear nothing about the new folder.
    /// </summary>
    public bool NeedsPluginRestart => pluginCatalog.NotesFolderChanged;

    private static List<PluginRow> BuildRows(IPluginCatalog catalog, IPluginLog log, bool usesRecycleBin, IPluginRowHost host)
    {
        var problems = log.LastProblems;
        var repeated = catalog.Plugins
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return catalog.Plugins
            .Select(info => new PluginRow(
                info,
                // A DLL can hold several plugins, which share its folder, so the name tells them apart.
                problems.FirstOrDefault(p => string.Equals(p.FolderPath, info.FolderPath, StringComparison.OrdinalIgnoreCase) && p.PluginName == info.Name),
                catalog.NotesFolderAtLoad,
                repeated.Contains(info.Name),
                usesRecycleBin,
                host))
            .ToList();
    }

    #endregion

    /// <summary>The parent folder of all projects.</summary>
    public string NotesRoot => settingsService.NotesRoot ?? "Not set";

    /// <summary>The folder Jot's logs are written to.</summary>
    public string LogsFolder => Path.GetDirectoryName(log.FilePath) ?? log.FilePath;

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
            log.Warning($"Couldn't change the notes folder to {folder}: {result.Reason}");
            Report(false, result.Reason);
            return;
        }

        log.Info($"Notes folder changed to {settingsService.NotesRoot}. From here, logs go to its logs folder.");

        NotesFolderChanged();
        await MainWindow.SendMessage(this, AppMessageConstants.SETTINGS_CHANGED);
        Report(true, $"Notes folder changed to {settingsService.NotesRoot}. Your existing notes were not moved.");
    }

    /// <summary>Everything that shows the notes folder, or what depends on it, looks again.</summary>
    private void NotesFolderChanged()
    {
        OnPropertyChanged(nameof(NotesRoot));
        OnPropertyChanged(nameof(PluginsFolder));
        OnPropertyChanged(nameof(LogsFolder));
        OnPropertyChanged(nameof(PluginLogPath));
        OnPropertyChanged(nameof(NeedsPluginRestart));
    }

    private static bool SameFolder(string a, string? b) =>
        b is not null && string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);

    #endregion

    #region Outside changes

    /// <summary>The fewest seconds the box allows.</summary>
    public decimal MinOutsideChangeCheckSeconds => (decimal)ISettingsService.MinOutsideChangeCheck.TotalSeconds;

    /// <summary>The most seconds the box allows.</summary>
    public decimal MaxOutsideChangeCheckSeconds => (decimal)ISettingsService.MaxOutsideChangeCheck.TotalSeconds;

    /// <summary>
    /// Seconds between looks for changes other programs have made to open projects. Null while the box is empty or
    /// being typed into, which is ignored; the last good value stays.
    /// </summary>
    public decimal? OutsideChangeCheckSeconds
    {
        get => settingsService.OutsideChangeCheckSeconds;
        set
        {
            if (value is not { } seconds)
                return;

            var wanted = (int)Math.Clamp(Math.Round(seconds), MinOutsideChangeCheckSeconds, MaxOutsideChangeCheckSeconds);
            if (wanted == settingsService.OutsideChangeCheckSeconds)
            {
                // A value out of range was brought back, so the box needs telling what it now holds.
                if (wanted != seconds)
                    OnPropertyChanged();
                return;
            }

            var result = settingsService.SetOutsideChangeCheckSeconds(wanted);
            if (result.Succeeded)
            {
                log.Info($"Looking for changes made by other programs every {wanted} seconds.");
                Report(true, $"Jot will look for changes made by other programs every {wanted} seconds.");
            }
            else
            {
                log.Warning($"Couldn't save the outside change check time: {result.Reason}");
                Report(false, result.Reason);
            }

            OnPropertyChanged();
        }
    }

    #endregion

    #region Export and import

    [RelayCommand]
    public async Task ExportSettings()
    {
        var path = await fileDialogService.PickJsonFileToSave("Export settings", DefaultExportFileName);
        if (path is null)
            return;

        var result = settingsService.Export(path);
        if (result.Succeeded)
            log.Info($"Settings exported to {path}.");
        else
            log.Warning($"Couldn't export settings to {path}: {result.Reason}");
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
            log.Warning($"Couldn't import settings from {path}: {result.Reason}");
            Report(false, result.Reason);
            return;
        }

        log.Info($"Settings imported from {path}. The notes folder is now {settingsService.NotesRoot}.");

        await MainWindow.SendMessage(this, AppMessageConstants.SETTINGS_CHANGED);
        NotesFolderChanged();
        OnPropertyChanged(nameof(OutsideChangeCheckSeconds));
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
