using Jot.Services.Projects.Models;

namespace Jot.Services.Projects.Interfaces;

public interface IProjectService
{
    /// <summary>The subfolders of the notes folder, alphabetically. Empty if no notes folder is available.</summary>
    IReadOnlyList<ProjectInfo> GetProjects();
}
