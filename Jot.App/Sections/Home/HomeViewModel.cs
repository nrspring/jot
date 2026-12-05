using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.ViewModels;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.App.Sections.Home;

public partial class HomeViewModel(
    ISendMessage mainWindow,
    ISettingsService settingsService,
    IProjectService projectService) : PageViewModel(mainWindow)
{
    /// <summary>The parent folder, shown under the page title.</summary>
    public string NotesRoot => settingsService.NotesRoot ?? string.Empty;

    /// <summary>One per subfolder of the notes folder.</summary>
    [ObservableProperty]
    private ObservableCollection<ProjectInfo> projects = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProjectCountText))]
    private bool hasNoProjects = true;

    /// <summary>"1 project", "4 projects".</summary>
    public string ProjectCountText => Projects.Count == 1 ? "1 project" : $"{Projects.Count} projects";

    public override Task Initialize()
    {
        Projects = new ObservableCollection<ProjectInfo>(projectService.GetProjects());
        HasNoProjects = Projects.Count == 0;
        return Task.CompletedTask;
    }
}
