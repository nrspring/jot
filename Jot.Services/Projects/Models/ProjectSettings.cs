namespace Jot.Services.Projects.Models;

/// <summary>What Jot keeps about one project, in <c>project.json</c> at the root of the project's folder.</summary>
public class ProjectSettings
{
    /// <summary>The name shown for the project. The folder's own name is the normalized form of it.</summary>
    public string Name { get; set; } = string.Empty;
}
