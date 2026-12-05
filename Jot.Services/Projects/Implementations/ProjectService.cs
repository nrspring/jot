using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.Services.Projects.Implementations;

public class ProjectService(ISettingsService settings) : IProjectService
{
    public IReadOnlyList<ProjectInfo> GetProjects()
    {
        if (!settings.HasUsableNotesRoot)
            return [];

        try
        {
            return new DirectoryInfo(settings.NotesRoot!)
                .EnumerateDirectories()
                .Where(x => !x.Name.StartsWith('.') && !x.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(x => new ProjectInfo(x.Name, x.FullName, x.LastWriteTime))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
