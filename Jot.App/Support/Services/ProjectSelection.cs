using Jot.Services.Projects.Models;

namespace Jot.App.Support.Services;

/// <summary>Which project is open on the Project page. Set when a project is chosen on the Projects page.</summary>
public interface IProjectSelection
{
    ProjectInfo? Current { get; set; }
}

public class ProjectSelection : IProjectSelection
{
    public ProjectInfo? Current { get; set; }
}
