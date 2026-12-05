namespace Jot.Services.Projects.Models;

/// <summary>What Jot keeps about one folder inside a project, in <c>folder.json</c> in that folder.</summary>
public class FolderSettings
{
    /// <summary>The name shown for the folder. The folder's own name is the normalized form of it.</summary>
    public string Name { get; set; } = string.Empty;
}
