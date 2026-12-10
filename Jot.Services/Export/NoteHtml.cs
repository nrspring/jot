using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Jot.Services.Export;

/// <summary>
/// A note's Markdown as a web page that stands on its own, for exporting. A note can hold anything, so HTML is never passed
/// through: the tags Jot knows (<see cref="Notes.HtmlInNotes"/>) have already been turned into Markdown by the time it gets
/// here, and any other HTML typed in a note is shown as typed (except "&lt;br&gt;", as in the preview). Only web and mail links
/// stay links, and the only files put into the page are pictures from the note's own project.
/// </summary>
public static partial class NoteHtml
{
    private const long LargestPicture = 25 * 1024 * 1024;

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras(EmphasisExtraOptions.Marked | EmphasisExtraOptions.Strikethrough)
        .DisableHtml()
        .Build();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex Break();

    /// <summary>The note as the inside of a page.</summary>
    /// <param name="markdown">The note's text, with its links between notes and embedded notes already written as plain Markdown.</param>
    /// <param name="documentFolder">Where the note is, which its pictures are relative to.</param>
    /// <param name="projectFolder">Pictures outside this folder are left out.</param>
    public static string Body(string markdown, string documentFolder, string projectFolder)
    {
        // Characters a page can't hold, such as a stray control character pasted in.
        var clean = new string(markdown.Where((c, i) => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)).ToArray());
        var document = Markdig.Markdown.Parse(clean, Pipeline);

        foreach (var literal in document.Descendants<LiteralInline>().ToList())
            SplitAtBreaks(literal);

        foreach (var link in document.Descendants<AutolinkInline>().ToList())
        {
            if (!link.IsEmail && !IsWebAddress(link.Url))
                link.ReplaceBy(new LiteralInline(link.Url));
        }

        foreach (var link in document.Descendants<LinkInline>().ToList())
        {
            if (link.IsImage)
                PutPictureIn(link, documentFolder, projectFolder);
            else if (!IsWebAddress(link.Url) && link.Url?.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) != true)
                Unlink(link);
        }

        var writer = new StringWriter { NewLine = "\n" };
        var renderer = new HtmlRenderer(writer);
        Pipeline.Setup(renderer);
        renderer.Render(document);
        writer.Flush();
        return writer.ToString();
    }

    /// <summary>The whole page around a body.</summary>
    /// <param name="fit">As wide as what is in it, for a table or part of a note. Otherwise the width of a page.</param>
    public static string Page(string body, string title, bool fit = false) =>
        $"""
        <!DOCTYPE html>
        <html{(fit ? " class=\"fit\"" : "")}>
        <head>
        <meta charset="utf-8">
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data: http: https:; style-src 'unsafe-inline'">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{WebUtility.HtmlEncode(title)}</title>
        <style>
        {Style}
        </style>
        </head>
        <body>
        <main>
        {body.TrimEnd()}
        </main>
        </body>
        </html>

        """;

    private const string Style = """
        html { background: #fff; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { margin: 0; color: #1f2328; font: 14px/1.5 "Segoe UI", -apple-system, Roboto, Helvetica, Arial, sans-serif; overflow-wrap: break-word; }
        main { box-sizing: border-box; max-width: 820px; margin: 0 auto; padding: 32px; }
        .fit main { display: inline-block; max-width: 1200px; margin: 0; padding: 16px 20px; }
        main > :first-child { margin-top: 0; }
        main > :last-child { margin-bottom: 0; }
        h1, h2, h3, h4, h5, h6 { line-height: 1.3; margin: 18px 0 8px; break-after: avoid; }
        h1 { font-size: 24px; }
        h2 { font-size: 19px; }
        h3 { font-size: 16px; }
        h4, h5, h6 { font-size: 14px; }
        p, ul, ol, pre, blockquote, table { margin: 0 0 10px; }
        ul, ol { padding-left: 24px; }
        li > ul, li > ol { margin-bottom: 0; }
        a { color: #0b62c4; }
        img { max-width: 100%; height: auto; break-inside: avoid; }
        code { font: 13px "Cascadia Mono", Consolas, monospace; background: #f1f2f4; border-radius: 4px; padding: 1px 4px; }
        pre { background: #f6f7f8; border: 1px solid #dfe2e6; border-radius: 6px; padding: 10px 12px; white-space: pre-wrap; }
        pre code { background: none; padding: 0; }
        blockquote { border-left: 3px solid #e0a030; padding-left: 12px; margin-left: 0; color: #555c66; }
        mark { background: #ffe58a; color: inherit; }
        hr { border: 0; border-top: 1px solid #d4d8dd; margin: 14px 0; }
        table { border-collapse: collapse; }
        th, td { border: 1px solid #c9ced4; padding: 5px 10px; vertical-align: top; text-align: left; overflow-wrap: normal; }
        th { background: #f0f2f4; font-weight: 600; }
        tr { break-inside: avoid; }
        tbody tr:nth-child(even) { background: #fafbfc; }
        @page { margin: 16mm; }
        @media print { main, .fit main { display: block; max-width: none; margin: 0; padding: 0; } }
        """;

    private static bool IsWebAddress(string? url) =>
        url is not null && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    private static void SplitAtBreaks(LiteralInline literal)
    {
        var text = literal.Content.ToString();
        if (!Break().IsMatch(text))
            return;

        var parts = Break().Split(text);
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
                literal.InsertBefore(new LineBreakInline { IsHard = true });

            if (parts[i].Length > 0)
                literal.InsertBefore(new LiteralInline(parts[i]));
        }

        literal.Remove();
    }

    private static void Unlink(ContainerInline link)
    {
        while (link.FirstChild is { } child)
        {
            child.Remove();
            link.InsertBefore(child);
        }

        link.Remove();
    }

    /// <summary>Puts a picture's file into the page, so the page can be sent to someone. One that can't be is left as its words.</summary>
    private static void PutPictureIn(LinkInline link, string documentFolder, string projectFolder)
    {
        var url = link.Url ?? string.Empty;
        if (IsWebAddress(url) || url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            return;

        if (DataUrl(url, documentFolder, projectFolder) is { } data)
            link.Url = data;
        else
            Unlink(link);
    }

    private static string? DataUrl(string url, string documentFolder, string projectFolder)
    {
        try
        {
            var end = url.IndexOfAny(['#', '?']);
            var path = Uri.UnescapeDataString(end < 0 ? url : url[..end]);
            if (path.Length == 0 || documentFolder.Length == 0)
                return null;

            var full = Path.GetFullPath(path, documentFolder);
            var project = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectFolder)) + Path.DirectorySeparatorChar;
            var type = Path.GetExtension(full).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                _ => null
            };

            if (type is null || !full.StartsWith(project, StringComparison.OrdinalIgnoreCase))
                return null;

            var file = new FileInfo(full);
            return file.Exists && file.Length <= LargestPicture ? $"data:{type};base64,{Convert.ToBase64String(File.ReadAllBytes(full))}" : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
