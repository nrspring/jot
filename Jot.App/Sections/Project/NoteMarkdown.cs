using System.Text.RegularExpressions;

namespace Jot.App.Sections.Project;

/// <summary>Gets a note's Markdown ready to be drawn. The file itself is never changed.</summary>
public static partial class NoteMarkdown
{
    // "- [ ] item" and "- [x] item": the renderer doesn't know task lists, so they are drawn with a box instead. They are plain geometric shapes: the ballot-box characters turn into coloured emoji.
    [GeneratedRegex(@"^(\s*(?:[-*+]|\d+\.)\s+)\[( |x|X)\](?=\s)")]
    private static partial Regex TaskItem();

    // "![alt](My%20Notes.assets/a.png)": the file keeps the escaped link (that is what other Markdown tools expect), but the renderer
    // looks the picture up by the text as written and doesn't undo the escapes, so a link to a local file is unescaped for drawing.
    [GeneratedRegex(@"(!\[[^\]]*\]\()([^)\s]*%[^)\s]*)(\))")]
    private static partial Regex EscapedImageLink();

    private static string UnescapeLocalImage(Match m)
    {
        var target = m.Groups[2].Value;
        if (target.Contains("://", StringComparison.Ordinal) || target.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return m.Value;

        return m.Groups[1].Value + Uri.UnescapeDataString(target) + m.Groups[3].Value;
    }

    public static string ForDisplay(string markdown)
    {
        if (string.IsNullOrEmpty(markdown) || !markdown.Contains('['))
            return markdown;

        var lines = markdown.Split('\n');
        var inFence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            // Code is shown as written, so leave anything inside a fence alone.
            if (inFence)
                continue;

            lines[i] = TaskItem().Replace(lines[i], m => m.Groups[1].Value + (m.Groups[2].Value == " " ? "\u25A1" : "\u25A3"));
            lines[i] = EscapedImageLink().Replace(lines[i], UnescapeLocalImage);
        }

        return string.Join('\n', lines);
    }
}
