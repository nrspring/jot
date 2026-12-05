using System.Globalization;
using System.Text;

namespace Jot.Services.Projects;

/// <summary>
/// The rules for a project's folder name: lowercase letters, digits and single hyphens, nothing else.
/// <para>
/// Spaces, underscores and hyphens count as separators and become one hyphen. Accents are dropped
/// ("café" becomes "cafe"). Every other character is removed, so "Bob's Q1 &amp; Q2 notes" becomes
/// "bobs-q1-q2-notes". Letters with no Latin form, such as Chinese or Arabic, are removed too, which is
/// why a name made only of them has no valid folder name.
/// </para>
/// </summary>
public static class ProjectNaming
{
    /// <summary>The longest folder name Jot will produce.</summary>
    public const int MaxFolderNameLength = 64;

    /// <summary>The longest display name a project can be given.</summary>
    public const int MaxDisplayNameLength = 100;

    // Windows will not create a folder with one of these names, whatever the case.
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"
    };

    /// <summary>Turns any text into a folder name that follows the rules. May return an empty string.</summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var result = new StringBuilder();
        var separatorPending = false;

        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            // The accent marks left over once "é" has been split into "e" and a mark.
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            var lower = char.ToLowerInvariant(c);
            if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (separatorPending && result.Length > 0)
                    result.Append('-');

                separatorPending = false;
                result.Append(lower);
            }
            else if (char.IsWhiteSpace(c) || c is '-' or '_')
            {
                separatorPending = true;
            }
            // Anything else is dropped without breaking the word: "it's" stays one word.
        }

        if (result.Length > MaxFolderNameLength)
            result.Length = MaxFolderNameLength;

        return result.ToString().TrimEnd('-');
    }

    /// <summary>True when <paramref name="folderName"/> already follows the rules, so it needs no rename.</summary>
    public static bool IsStandard(string folderName) =>
        folderName.Length > 0 && string.Equals(Normalize(folderName), folderName, StringComparison.Ordinal);

    /// <summary>Why a normalized name can't be used as a folder, or null if it can.</summary>
    public static string? GetProblem(string normalizedName)
    {
        if (normalizedName.Length == 0)
            return "Use at least one letter or number.";

        if (ReservedNames.Contains(normalizedName))
            return $"\"{normalizedName}\" is reserved by Windows. Try another name.";

        return null;
    }
}
