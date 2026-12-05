using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Interfaces;

public interface IProjectService
{
    /// <summary>The subfolders of the notes folder, by display name. Empty if no notes folder is available.</summary>
    IReadOnlyList<ProjectInfo> GetProjects();

    /// <summary>
    /// Counts what is in <paramref name="folder"/> without changing anything, so the user can be told what
    /// Jot would do to it before it is chosen as the notes folder.
    /// </summary>
    ProjectFolderSummary Inspect(string folder);

    /// <summary>
    /// Makes a project: a folder named by <see cref="ProjectNaming.Normalize"/> from <paramref name="displayName"/>,
    /// with a settings file holding the name as typed. Refused if the name has no usable letters or numbers,
    /// or the folder already exists.
    /// </summary>
    OperationResult CreateProject(string displayName);

    /// <summary>
    /// Takes in a folder that was made outside Jot by giving it a settings file, whose name is the folder's
    /// current name. If <paramref name="newFolderName"/> is given and differs, the folder is renamed first
    /// (to its normalized form), so "Home Renovation" becomes "home-renovation" and keeps its original name
    /// as the display name.
    /// </summary>
    OperationResult AdoptProject(ProjectInfo project, string? newFolderName);

    /// <summary>
    /// Changes the name shown for a project, which is kept in its settings file. The folder keeps its name, so
    /// nothing is moved and the notes inside stay where they are. Anything else in the settings file is kept.
    /// </summary>
    OperationResult RenameProject(ProjectInfo project, string newName);
}
