using Jot.Services.Projects.Models;

namespace Jot.Services.Search;

/// <summary>A piece of a line shown among the results, and whether it is something that was searched for.</summary>
public sealed record MatchRun(string Text, bool IsMatch);

/// <summary>A project or a file that a search found.</summary>
/// <param name="RelativePath">The file, relative to its project's folder. Null when it is the project itself that matched.</param>
/// <param name="Title">What it is called, marked where it matches.</param>
/// <param name="Folder">The titles of the folders the file is in, outermost first. Empty at the top of the project.</param>
/// <param name="Snippet">A line of the file that matches, or empty when only its name does.</param>
public sealed record SearchHit(
    ProjectInfo Project,
    string? RelativePath,
    IReadOnlyList<MatchRun> Title,
    IReadOnlyList<string> Folder,
    IReadOnlyList<MatchRun> Snippet);

/// <summary>How a search went.</summary>
/// <param name="Found">How many results were given.</param>
/// <param name="Stopped">True when there were more matches than are given.</param>
/// <param name="OnlineOnly">Files kept only online, whose text wasn't looked at.</param>
public sealed record SearchSummary(int Found, bool Stopped, int OnlineOnly);
