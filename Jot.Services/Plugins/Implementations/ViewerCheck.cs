using System.Text.RegularExpressions;

namespace Jot.Services.Plugins.Implementations;

/// <summary>Checks the extensions a viewer or text format plugin lists, so it can't take over the files Jot shows itself.</summary>
internal static partial class ViewerCheck
{
    // A dot, then one to ten letters or digits: ".xlsx", not ".tar.gz", not ".", not "xlsx".
    [GeneratedRegex(@"^\.[A-Za-z0-9]{1,10}$")]
    private static partial Regex Extension();

    /// <summary>What Jot shows itself, so a viewer may not claim it.</summary>
    private static readonly string[] Builtin = [".md", ".txt", ".png", ".jpg", ".jpeg", ".pdf"];

    /// <summary>The extensions that can be used, in lower case and in order without repeats, and a reason for each one that can't.</summary>
    public static (List<string> Valid, List<string> Dropped) Check(IReadOnlyList<string?>? listed)
    {
        var valid = new List<string>();
        var dropped = new List<string>();

        foreach (var entry in listed ?? [])
        {
            var extension = entry?.Trim() ?? string.Empty;
            if (!Extension().IsMatch(extension))
            {
                dropped.Add($"\"{extension}\" was dropped: it isn't a dot and one to ten letters or digits");
                continue;
            }

            extension = extension.ToLowerInvariant();
            if (Array.IndexOf(Builtin, extension) >= 0)
                dropped.Add($"\"{extension}\" was dropped: Jot shows those files itself");
            else if (!valid.Contains(extension))
                valid.Add(extension);
        }

        return (valid, dropped);
    }
}
