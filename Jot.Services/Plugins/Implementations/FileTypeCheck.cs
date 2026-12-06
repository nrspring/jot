using System.Text.RegularExpressions;
using Jot.Plugins;

namespace Jot.Services.Plugins.Implementations;

/// <summary>Checks the file types a plugin lists, so one badly written entry can't put a bad name on disk.</summary>
internal static partial class FileTypeCheck
{
    // A dot, then one to ten letters or digits: ".xlsx", not ".tar.gz", not ".", not "xlsx".
    [GeneratedRegex(@"^\.[A-Za-z0-9]{1,10}$")]
    private static partial Regex Extension();

    /// <summary>True for an extension a new file may have: a dot and one to ten letters or digits, and not a note's.</summary>
    public static bool IsUsableExtension(string? extension) =>
        extension is not null && Extension().IsMatch(extension) && !extension.Equals(".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>The types that can be used, in order, and a reason for each one that can't.</summary>
    public static (List<NewFileType> Valid, List<string> Dropped) Check(IReadOnlyList<NewFileType?>? listed)
    {
        var valid = new List<NewFileType>();
        var dropped = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var type in listed ?? [])
        {
            if (type is null)
            {
                dropped.Add("entry was dropped: it was null");
                continue;
            }

            var id = type.Id?.Trim() ?? string.Empty;
            var name = type.Name?.Trim() ?? string.Empty;
            var extension = type.Extension?.Trim() ?? string.Empty;
            var label = name.Length > 0 ? $"\"{name}\"" : id.Length > 0 ? $"\"{id}\"" : "a file type";

            string? problem =
                id.Length == 0 ? "it has no id"
                : name.Length == 0 ? "it has no name"
                : !Extension().IsMatch(extension) ? $"its extension \"{extension}\" isn't a dot and one to ten letters or digits"
                : extension.Equals(".md", StringComparison.OrdinalIgnoreCase) ? "\".md\" is for notes"
                : !ids.Add(id) ? $"its id \"{id}\" is already used by another of the plugin's types"
                : null;

            if (problem is not null)
                dropped.Add($"{label} was dropped: {problem}");
            else
                valid.Add(new NewFileType(id, name, extension));
        }

        return (valid, dropped);
    }
}
