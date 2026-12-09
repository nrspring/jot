namespace Jot.Plugins;

/// <summary>
/// What a plugin did in answer to a notification or an "after" hook, told back to Jot so the user can see it. The
/// latest one is shown at the right of Jot's footer, and everything done in the session is listed when the user
/// points at it. A hook that did nothing returns null (or <see cref="Nothing"/>), and nothing is shown.
/// </summary>
/// <param name="What">
/// A short sentence for the user about what was done, such as "Added a line to the Activity note". It is shown
/// after the plugin's name, so leave the name out. Text over 200 characters is cut, and line breaks become spaces.
/// </param>
public sealed record Report(string What)
{
    /// <summary>For a hook that did nothing: <c>return Report.Nothing;</c></summary>
    public static ValueTask<Report?> Nothing => ValueTask.FromResult<Report?>(null);

    /// <summary>For a hook that did something: <c>return Report.Of("Added a line to Activity");</c></summary>
    public static ValueTask<Report?> Of(string what) => ValueTask.FromResult<Report?>(new Report(what));
}
