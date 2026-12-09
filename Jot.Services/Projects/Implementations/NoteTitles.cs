using System.Text.RegularExpressions;

namespace Jot.Services.Projects.Implementations;

/// <summary>The text changes behind renaming a note: its first-line heading, and the <c>[[links]]</c> that name it.</summary>
internal static partial class NoteTitles
{
    [GeneratedRegex(@"^#\s+(.*?)\s*$")]
    private static partial Regex TitleLine();

    [GeneratedRegex(@"`[^`\r\n]*`")]
    private static partial Regex CodeSpan();

    /// <summary>
    /// The note's text with <paramref name="title"/> as its first heading: the existing one is replaced when the first
    /// line that isn't blank is a level-one heading, and otherwise one is put at the top.
    /// </summary>
    public static string WithTitle(string text, string title)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        var first = lines.FindIndex(x => x.Trim().Length > 0);
        if (first >= 0 && lines[first].TrimStart().StartsWith("# ", StringComparison.Ordinal) && TitleLine().IsMatch(lines[first].TrimStart()))
        {
            lines[first] = "# " + title;
            return string.Join('\n', lines);
        }

        return "# " + title + "\n\n" + string.Join('\n', lines).TrimStart('\n');
    }

    /// <summary>
    /// The text with every link to <paramref name="oldTitle"/> pointing to <paramref name="newTitle"/>: "[[Old]]", "[[Old#Heading]]",
    /// "[[Folder/Old|text]]" and "![[Old]]". Code, fenced or in backticks, is shown as written and left alone.
    /// </summary>
    public static string RenameLinks(string text, string oldTitle, string newTitle, out int changed)
    {
        var count = 0;
        var link = new Regex(@"(\[\[(?:[^\]|#\r\n]*/)?)" + Regex.Escape(oldTitle) + @"(?=\\?\||[#\]])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        var result = OutsideCode(text, part => link.Replace(part, m =>
        {
            count++;
            return m.Groups[1].Value + newTitle;
        }));

        changed = count;
        return result;
    }

    /// <summary>The text with <paramref name="change"/> made to what is outside code, fenced or in backticks. Lines end "\n".</summary>
    public static string OutsideCode(string text, Func<string, string> change)
    {
        var lines = text.Split('\n');
        var inFence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
                continue;

            var line = lines[i];
            var result = new System.Text.StringBuilder();
            var at = 0;
            foreach (Match code in CodeSpan().Matches(line))
            {
                result.Append(change(line[at..code.Index])).Append(code.Value);
                at = code.Index + code.Length;
            }

            lines[i] = result.Append(change(line[at..])).ToString();
        }

        return string.Join('\n', lines);
    }
}
