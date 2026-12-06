using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// Who an event is for: every plugin, or the plugins whose place is at or above one or two paths. A plugin hears an
/// event when the event's path is at or below the folder its <c>plugins</c> folder is in, so a plugin in the notes
/// folder hears everything under it, and a plugin in a folder hears only that folder and the ones below it.
/// </summary>
internal readonly struct EventReach
{
    private static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string? _first;
    private readonly string? _second;
    private readonly bool _everyone;

    private EventReach(string? first, string? second, bool everyone)
    {
        _first = first;
        _second = second;
        _everyone = everyone;
    }

    /// <summary>Every plugin, wherever it is. Starting and closing are like this.</summary>
    public static EventReach Everyone => new(null, null, true);

    /// <summary>The plugins at or above <paramref name="path"/>.</summary>
    public static EventReach At(string? path) => new(Normalize(path), null, false);

    /// <summary>The plugins at or above either path. A move is for both the place it leaves and the place it goes to.</summary>
    public static EventReach At(string path, string other) => new(Normalize(path), Normalize(other), false);

    /// <summary>True if a plugin in <paramref name="place"/> is to hear about this event.</summary>
    public bool Includes(PluginPlace place) =>
        _everyone || IsInside(place.Path, _first) || IsInside(place.Path, _second);

    /// <summary>A path in one form, so two spellings of the same folder compare equal. Null if it isn't a usable path.</summary>
    private static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// True if <paramref name="path"/> is <paramref name="folder"/> or somewhere below it. Whole folders only, so
    /// <c>D:\Notes2</c> is not inside <c>D:\Notes</c>.
    /// </summary>
    private static bool IsInside(string folder, string? path)
    {
        if (path is null)
            return false;

        folder = Path.TrimEndingDirectorySeparator(folder);
        return path.Equals(folder, Comparison)
            || (path.Length > folder.Length
                && path.StartsWith(folder, Comparison)
                && (path[folder.Length] == Path.DirectorySeparatorChar || path[folder.Length] == Path.AltDirectorySeparatorChar));
    }
}
