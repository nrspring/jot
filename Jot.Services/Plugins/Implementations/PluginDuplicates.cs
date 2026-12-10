using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// Finds the plugins that are installed again somewhere that one of their copies already reaches. A plugin hears about its
/// own place and everything below it, so a copy in a project is already heard everywhere a copy in a folder of that project
/// would be, and the copy that reaches furthest is the one that is kept. Two copies in places that don't contain each other
/// (two projects) are not duplicates: each is for its own project.
/// </summary>
internal static class PluginDuplicates
{
    /// <summary>Plugins are the same when their folders have the same name, which is also the name of the DLL.</summary>
    public static List<PluginDuplicate> Find(IReadOnlyList<PluginCandidate> candidates)
    {
        var found = new List<PluginDuplicate>();
        foreach (var group in candidates.GroupBy(x => x.FolderName, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
        {
            foreach (var lower in group)
            {
                // The widest place that holds this one: of those above it, the shortest path.
                var kept = group
                    .Where(other => IsAbove(other.Place.Path, lower.Place.Path))
                    .OrderBy(other => other.Place.Path.Length)
                    .FirstOrDefault();

                if (kept is not null)
                    found.Add(new PluginDuplicate(kept, lower));
            }
        }

        return found;
    }

    /// <summary>True if <paramref name="above"/> is a folder that holds <paramref name="below"/>, and isn't the same folder.</summary>
    private static bool IsAbove(string above, string below)
    {
        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(above));
        var child = Path.TrimEndingDirectorySeparator(Path.GetFullPath(below));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return child.Length > parent.Length
            && child.StartsWith(parent, comparison)
            && (child[parent.Length] == Path.DirectorySeparatorChar || child[parent.Length] == Path.AltDirectorySeparatorChar);
    }
}
