using System.Text.RegularExpressions;

namespace Jot.Services.Notes;

/// <summary>The Markdown for what can be inserted into a note: pictures and the three kinds of link.</summary>
public static partial class NoteInserts
{
    [GeneratedRegex(@"^[^\s@<>()\[\]:/]+@[^\s@<>()\[\]:/]+\.[^\s@<>()\[\]:/]+$")]
    private static partial Regex MailAddress();

    /// <summary>The file extension for a picture, told by how its bytes begin, or null when it isn't a kind Jot shows.</summary>
    public static string? PictureExtension(ReadOnlySpan<byte> picture)
    {
        if (picture.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return ".png";

        if (picture.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
            return ".jpg";

        if (picture.StartsWith("GIF87a"u8) || picture.StartsWith("GIF89a"u8))
            return ".gif";

        if (picture.Length >= 12 && picture.StartsWith("RIFF"u8) && picture[8..].StartsWith("WEBP"u8))
            return ".webp";

        // A bitmap starts with only "BM", so four bytes that are always zero are looked at too.
        if (picture.Length >= 26 && picture.StartsWith("BM"u8) && picture[6..10].SequenceEqual((ReadOnlySpan<byte>)[0, 0, 0, 0]))
            return ".bmp";

        return null;
    }

    /// <summary>"![words](link)". The link is one already fit for Markdown, as saving a picture gives it.</summary>
    public static string Picture(string words, string link) => $"![{Words(words)}]({link})";

    /// <summary>Whether what was typed for a link is somewhere outside the project: a web or mail address.</summary>
    public static bool IsWebAddress(string address)
    {
        address = address.Trim();
        if (address.Any(char.IsWhiteSpace))
            return false;

        return StartsAs(address, "http://") || StartsAs(address, "https://") || StartsAs(address, "mailto:")
            || StartsAs(address, "www.") || MailAddress().IsMatch(address);
    }

    /// <summary>A link to a web or mail address. A web address with no words of its own is written as it is, which makes it a link.</summary>
    public static string WebLink(string address, string? words)
    {
        address = address.Trim();
        words = Words(words);
        if (words.Length == 0 && (StartsAs(address, "http://") || StartsAs(address, "https://") || StartsAs(address, "www.")))
            return address;

        var target = StartsAs(address, "www.") ? "https://" + address
            : MailAddress().IsMatch(address) ? "mailto:" + address
            : address;

        return $"[{(words.Length > 0 ? words : address)}]({target.Replace("(", "%28").Replace(")", "%29")})";
    }

    /// <summary>"[[Note]]" or "[[Note|words]]", or null when the note's name has something in it that such a link can't hold.</summary>
    public static string? NoteLink(string name, string? words)
    {
        if (name.AsSpan().ContainsAny("[]|\r\n"))
            return null;

        words = Words(words).Replace("|", "-");
        return words.Length == 0 || words == name ? $"[[{name}]]" : $"[[{name}|{words}]]";
    }

    /// <summary>A link from one file of a project to another, both given from the project folder.</summary>
    public static string FileLink(string fromDocument, string toFile, string? words)
    {
        var from = Parts(fromDocument)[..^1];
        var to = Parts(toFile);

        var shared = 0;
        while (shared < from.Length && shared < to.Length - 1 && from[shared].Equals(to[shared], StringComparison.OrdinalIgnoreCase))
            shared++;

        var path = Enumerable.Repeat("..", from.Length - shared).Concat(to[shared..].Select(Uri.EscapeDataString));
        words = Words(words);
        return $"[{(words.Length > 0 ? words : Words(to[^1]))}]({string.Join('/', path)})";
    }

    [GeneratedRegex(@"^(?<indent>[ \t]*(?:>[ \t]?)*[ \t]*)(?:(?<mark>[-*+]|\d+\.)[ \t]+)?(?<box>\[[ xX]\][ \t]+)?")]
    private static partial Regex ListStart();

    /// <summary>
    /// The lines as items of a checklist: each gets a box, and a "- " if it isn't a list item already. When every line is
    /// one already, the boxes are taken off instead. Empty lines among others are left empty.
    /// </summary>
    public static List<string> ToggleChecklist(IReadOnlyList<string> lines)
    {
        bool Counts(string line) => lines.Count == 1 || line.Trim().Length > 0;
        var remove = lines.Where(Counts).All(x => ListStart().Match(x).Groups["box"].Success);
        return lines.Select(line =>
        {
            if (!Counts(line))
                return line;

            var start = ListStart().Match(line);
            var indent = start.Groups["indent"].Value;
            var mark = start.Groups["mark"].Success ? start.Groups["mark"].Value : "-";
            var rest = line[start.Length..];
            if (remove)
                return $"{indent}{mark} {rest}";

            return start.Groups["box"].Success ? line : $"{indent}{mark} [ ] {rest}";
        }).ToList();
    }

    /// <summary>
    /// The text between "==" marks, or without them if it has them. Several lines are highlighted one by one, because a
    /// highlight can't run over the end of a line; list marks and spaces stay outside it.
    /// </summary>
    public static string ToggleHighlight(string text)
    {
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Split(newline);
        bool Marked(string x) => x.Length >= 4 && x.StartsWith("==", StringComparison.Ordinal) && x.EndsWith("==", StringComparison.Ordinal);
        string Words(string line) => line[ListStart().Match(line).Length..].Trim();

        var remove = lines.Where(x => Words(x).Length > 0).All(x => Marked(Words(x)));
        return string.Join(newline, lines.Select(line =>
        {
            var words = Words(line);
            if (words.Length == 0)
                return line;

            var at = line.IndexOf(words, ListStart().Match(line).Length, StringComparison.Ordinal);
            var changed = remove ? words[2..^2] : Marked(words) ? words : $"=={words}==";
            return line[..at] + changed + line[(at + words.Length)..];
        }));
    }

    private static string[] Parts(string path) => path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    private static bool StartsAs(string text, string start) => text.StartsWith(start, StringComparison.OrdinalIgnoreCase);

    /// <summary>Text that can stand between square brackets: on one line, with any brackets in it made round.</summary>
    private static string Words(string? words) =>
        (words ?? string.Empty).ReplaceLineEndings(" ").Replace('[', '(').Replace(']', ')').Trim();
}
