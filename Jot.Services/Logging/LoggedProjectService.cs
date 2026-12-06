using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Logging;

/// <summary>Wraps the project service and writes what it does to the app log: projects made, adopted and renamed, and what wasn't.</summary>
internal sealed class LoggedProjectService(IProjectService inner, IAppLog log) : IProjectService
{
    public IReadOnlyList<ProjectInfo> GetProjects() => inner.GetProjects();

    public ProjectFolderSummary Inspect(string folder) => inner.Inspect(folder);

    public OperationResult CreateProject(string displayName) =>
        Run($"create project \"{displayName}\"", $"Created project \"{displayName}\"", () => inner.CreateProject(displayName));

    public OperationResult AdoptProject(ProjectInfo project, string? newFolderName) =>
        Run($"adopt project \"{project.FolderName}\"",
            newFolderName is null || newFolderName == project.FolderName
                ? $"Adopted project \"{project.FolderName}\""
                : $"Adopted project \"{project.FolderName}\" as \"{newFolderName}\"",
            () => inner.AdoptProject(project, newFolderName));

    public OperationResult RenameProject(ProjectInfo project, string newName) =>
        Run($"rename project \"{project.Name}\" to \"{newName}\"", $"Renamed project \"{project.Name}\" to \"{newName}\"", () => inner.RenameProject(project, newName));

    private OperationResult Run(string attempt, string done, Func<OperationResult> call)
    {
        try
        {
            var result = call();
            if (result.Succeeded)
                log.Info(done);
            else
                log.Warning($"Couldn't {attempt}: {result.Reason}");
            return result;
        }
        catch (Exception ex)
        {
            log.Error($"Couldn't {attempt}: it threw.", ex);
            throw;
        }
    }
}
