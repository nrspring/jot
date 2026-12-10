using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Jot.Plugins;

namespace Jot.Plugins.Html;

/// <summary>
/// Makes the page that shows a web page file. The file's page is cleaned, not trusted: scripts, frames, plugins, forms'
/// targets, event attributes and the tags that send a page elsewhere are taken out, and a content security policy in the
/// page stops anything being loaded from the web. What the page needs from its own project (pictures, style sheets, fonts) is
/// put into it, because the page is shown from a file of its own with no folder beside it. A bar at the top says what was
/// left out and switches between the page and its source, with nothing but links and CSS, since scripts are off.
/// </summary>
internal static partial class HtmlPage
{
    /// <summary>The most one picture, style sheet or font may be, and the most of them put in one page. A page can be 16 MB.</summary>
    private const int LargestResource = 5 * 1024 * 1024;
    private const int ResourceBudget = 8 * 1024 * 1024;

    /// <summary>The most of the file's source that is shown. The page itself is cleaned whole.</summary>
    private const int LargestSource = 2 * 1024 * 1024;

    // Nothing loads from anywhere but the page: pictures and fonts are data, styles are in the page, and nothing is sent.
    private const string Policy = "default-src 'none'; img-src data:; style-src 'unsafe-inline'; font-src data:; form-action 'none'; base-uri 'none'";

    private static readonly HashSet<string> Removed = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "iframe", "frame", "frameset", "object", "embed", "applet", "base", "portal", "template", "bgsound"
    };

    /// <summary>Tags with an address in "src" that is a picture, or a picture's choice of them.</summary>
    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { "img", "source", "input", "image" };

    private static readonly HashSet<string> Media = new(StringComparer.OrdinalIgnoreCase) { "video", "audio", "track", "canvas" };

    [GeneratedRegex(@"url\(\s*(?<quote>['""]?)(?<address>[^'"")]*)\k<quote>\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex CssAddress();

    [GeneratedRegex(@"@import\b[^;{}]*;?", RegexOptions.IgnoreCase)]
    private static partial Regex CssImport();

    [GeneratedRegex(@"</(?=style)", RegexOptions.IgnoreCase)]
    private static partial Regex StyleEnd();

    [GeneratedRegex(@"^\s*<!doctype[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Doctype();

    /// <summary>What was found while cleaning, for the bar and for the tests.</summary>
    internal sealed class Findings
    {
        public int Scripts;
        public int FromTheWeb;
        public int LeftOut;
        public long Used;
    }

    public static string Render(ViewFileArgs e) => Render(e, out _);

    public static string Render(ViewFileArgs e, out Findings found)
    {
        found = new Findings();
        var document = new HtmlDocument { OptionFixNestedTags = true };
        using (var stream = new MemoryStream(e.Content))
            document.Load(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        var source = document.Text ?? string.Empty;
        var folder = Path.GetFullPath(Path.Combine(e.ProjectPath, e.FolderPath));
        var project = Path.TrimEndingDirectorySeparator(Path.GetFullPath(e.ProjectPath)) + Path.DirectorySeparatorChar;
        var context = new Context(project, folder, found);

        // The doctype decides how the page is laid out, so it is kept as it was. It is put back in front of the page below.
        var doctype = Doctype().Match(source) is { Success: true } start ? start.Value.Trim() : string.Empty;
        foreach (var node in document.DocumentNode.ChildNodes.Where(x => x.NodeType == HtmlNodeType.Comment && x.OuterHtml.StartsWith("<!doctype", StringComparison.OrdinalIgnoreCase)).ToList())
            node.Remove();

        foreach (var node in document.DocumentNode.Descendants().Where(x => x.NodeType == HtmlNodeType.Element).ToList())
            Clean(node, context);

        var (html, head, body) = Structure(document);
        AddToPage(head, body, e.FileName, source, found);
        return (doctype.Length > 0 ? doctype + "\n" : string.Empty) + html.OuterHtml;
    }

    private sealed record Context(string Project, string Folder, Findings Found);

    // ----- Cleaning. -----

    private static void Clean(HtmlNode node, Context context)
    {
        var name = node.Name.ToLowerInvariant();
        if (Removed.Contains(name))
        {
            if (name == "script")
                context.Found.Scripts++;

            node.Remove();
            return;
        }

        if (name == "meta" && node.Attributes.Contains("http-equiv"))
        {
            // A refresh sends the page elsewhere; the others change how it is handled.
            node.Remove();
            return;
        }

        if (name == "link")
        {
            CleanLink(node, context);
            return;
        }

        if (name == "style")
        {
            var css = CleanCss(node.InnerHtml, context.Folder, context);
            node.RemoveAllChildren();
            node.AppendChild(node.OwnerDocument.CreateTextNode(css));
            return;
        }

        foreach (var attribute in node.Attributes.ToList())
            CleanAttribute(node, name, attribute, context);
    }

        private static void CleanAttribute(HtmlNode node, string name, HtmlAttribute attribute, Context context)
    {
        var key = attribute.Name.ToLowerInvariant();
        var value = WebUtility.HtmlDecode(attribute.Value ?? string.Empty).Trim();

        // Events, and the attributes that put a page in the page or send something somewhere.
        if (key.StartsWith("on", StringComparison.Ordinal) || key is "srcdoc" or "ping" or "action" or "formaction" or "srcset" or "imagesrcset" or "background" or "poster" or "data" or "codebase")
        {
            node.Attributes.Remove(attribute);
            return;
        }

        if (key == "style")
        {
            Set(node, "style", CleanCss(value, context.Folder, context));
            return;
        }

        if (key is "href" or "xlink:href")
        {
            if (name is "a" or "area")
                FixLink(node, attribute, value, context);
            else if (!value.StartsWith('#'))
                node.Attributes.Remove(attribute);

            return;
        }

        if (key == "src")
        {
            if (Pictures.Contains(name))
            {
                var data = Inline(value, context, picture: true);
                if (data is null)
                    node.Attributes.Remove(attribute);
                else
                    Set(node, "src", data);
            }
            else
            {
                // Sound, video and the like have nowhere to be loaded from.
                if (Media.Contains(name))
                    context.Found.FromTheWeb++;

                node.Attributes.Remove(attribute);
            }
        }
    }

    private static void Set(HtmlNode node, string name, string value) => node.SetAttributeValue(name, WebUtility.HtmlEncode(value));

    /// <summary>A style sheet of the project goes into the page. Any other link tag (an icon, a script, a web style sheet) is dropped.</summary>
    private static void CleanLink(HtmlNode node, Context context)
    {
        var rel = node.GetAttributeValue("rel", string.Empty);
        var address = WebUtility.HtmlDecode(node.GetAttributeValue("href", string.Empty)).Trim();
        if (!rel.Contains("stylesheet", StringComparison.OrdinalIgnoreCase) || address.Length == 0)
        {
            node.Remove();
            return;
        }

        var file = LocalFile(address, context);
        if (file is null)
        {
            if (IsFromTheWeb(address))
                context.Found.FromTheWeb++;
            else
                context.Found.LeftOut++;

            node.Remove();
            return;
        }

        var text = ReadText(file, context);
        var style = node.OwnerDocument.CreateElement("style");
        style.AppendChild(node.OwnerDocument.CreateTextNode(text is null ? string.Empty : CleanCss(text, Path.GetDirectoryName(file)!, context)));
        node.ParentNode.ReplaceChild(style, node);
    }

    private static void FixLink(HtmlNode node, HtmlAttribute attribute, string value, Context context)
    {
        if (value.Length == 0 || value.StartsWith('#'))
            return;

        if (value.StartsWith("//", StringComparison.Ordinal))
            value = "https:" + value;

        // Web and mail addresses are for the browser, which Jot opens them in when the link is clicked. Any other kind
        // (javascript:, data:, tel:, ftp:) goes nowhere. "C:\x" is a file, not a scheme.
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile && value.Length > 2 && value[1] != ':')
        {
            if (uri.Scheme is not ("http" or "https" or "mailto"))
                node.Attributes.Remove(attribute);
            else
                Set(node, "href", value);

            return;
        }

        // A link to another file of the project opens it in Jot, which follows a link to a file of the page's own kind.
        var hash = value.IndexOf('#');
        var path = hash < 0 ? value : value[..hash];
        var fragment = hash < 0 ? string.Empty : value[hash..];
        var full = Resolve(path, context);
        if (full is null)
            node.Attributes.Remove(attribute);
        else
            Set(node, "href", new Uri(full).AbsoluteUri + fragment);
    }

    // ----- What the page names inside its project. -----

    private static bool IsFromTheWeb(string address) =>
        address.StartsWith("//", StringComparison.Ordinal) || (Uri.TryCreate(address, UriKind.Absolute, out var uri) && !uri.IsFile && address.Length > 2 && address[1] != ':');

    /// <summary>The full path a page's address means, when it is inside the project, or null.</summary>
    private static string? Resolve(string address, Context context)
    {
        try
        {
            var path = Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : Uri.UnescapeDataString(address.Replace('/', Path.DirectorySeparatorChar));
            if (path.Length == 0)
                return null;

            var full = Path.GetFullPath(path, context.Folder);
            return full.StartsWith(context.Project, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or UriFormatException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>The file a page's address names, when it is a file inside the project that is there.</summary>
    private static string? LocalFile(string address, Context context)
    {
        var end = address.IndexOfAny(['#', '?']);
        var full = Resolve(end < 0 ? address : address[..end], context);
        return full is not null && File.Exists(full) ? full : null;
    }

    private static string? ReadText(string file, Context context)
    {
        try
        {
            var info = new FileInfo(file);
            if (info.Length > LargestResource || context.Found.Used + info.Length > ResourceBudget)
            {
                context.Found.LeftOut++;
                return null;
            }

            context.Found.Used += info.Length;
            return File.ReadAllText(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Found.LeftOut++;
            return null;
        }
    }

    /// <summary>The address as data that goes into the page, or null when it can't be: from the web, outside the project, not a picture, or too much.</summary>
    private static string? Inline(string address, Context context, bool picture)
    {
        if (address.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return (picture ? address.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) : true) && address.Length <= LargestResource ? address : null;

        if (IsFromTheWeb(address))
        {
            context.Found.FromTheWeb++;
            return null;
        }

        if (LocalFile(address, context) is not { } file)
            return address.Length > 0 ? CountLeftOut(context) : null;

        var type = MimeType(Path.GetExtension(file));
        if (type is null || (picture && !type.StartsWith("image/", StringComparison.Ordinal)))
            return CountLeftOut(context);

        try
        {
            var info = new FileInfo(file);
            if (info.Length > LargestResource || context.Found.Used + info.Length > ResourceBudget)
                return CountLeftOut(context);

            context.Found.Used += info.Length;
            return $"data:{type};base64,{Convert.ToBase64String(File.ReadAllBytes(file))}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CountLeftOut(context);
        }
    }

    private static string? CountLeftOut(Context context)
    {
        context.Found.LeftOut++;
        return null;
    }

    private static string? MimeType(string extension) => extension.ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".ico" => "image/x-icon",
        ".svg" => "image/svg+xml",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        _ => null
    };

    /// <summary>Style rules with their imports taken out and the pictures and fonts they name put in, or taken out when they can't be.</summary>
    private static string CleanCss(string css, string folder, Context context)
    {
        if (css.Length == 0)
            return css;

        var inFolder = context with { Folder = folder };
        css = CssImport().Replace(css, _ =>
        {
            context.Found.FromTheWeb++;
            return string.Empty;
        });

        css = CssAddress().Replace(css, m =>
        {
            var data = Inline(m.Groups["address"].Value.Trim(), inFolder, picture: false);
            return data is null ? "url()" : $"url({data})";
        });

        return StyleEnd().Replace(css, "<\\/");
    }

    // ----- The page around it. -----

    /// <summary>The page's html, head and body, made if the file had none of them (a fragment of a page).</summary>
    private static (HtmlNode Html, HtmlNode Head, HtmlNode Body) Structure(HtmlDocument document)
    {
        var root = document.DocumentNode;
        var html = root.SelectSingleNode("//html");
        if (html is null)
        {
            html = document.CreateElement("html");
            foreach (var child in root.ChildNodes.ToList())
            {
                child.Remove();
                html.AppendChild(child);
            }

            root.AppendChild(html);
        }

        var head = html.SelectSingleNode("head");
        if (head is null)
        {
            head = document.CreateElement("head");
            html.PrependChild(head);
        }

        var body = html.SelectSingleNode("body");
        if (body is null)
        {
            body = document.CreateElement("body");
            foreach (var child in html.ChildNodes.Where(x => x != head).ToList())
            {
                child.Remove();
                body.AppendChild(child);
            }

            html.AppendChild(body);
        }

        return (html, head, body);
    }

    private const string Style = """
        #jot-bar { all: initial; position: sticky; top: 0; z-index: 2147483647; display: flex; flex-wrap: wrap; align-items: center; gap: 6px 16px; padding: 6px 12px; background: #f3f4f6; border-bottom: 1px solid #d4d8dd; font: 12px "Segoe UI", sans-serif; color: #3a3f47; }
        #jot-bar a { all: initial; font: inherit; color: #0b62c4; cursor: pointer; text-decoration: underline; }
        #jot-bar b { all: initial; font: inherit; font-weight: 600; }
        #jot-bar span { all: initial; font: inherit; color: #6a717b; }
        #jot-source { all: initial; display: none; background: #fff; }
        #jot-source:target { display: block; }
        #jot-source:target ~ * { display: none !important; }
        #jot-source pre { all: initial; display: block; margin: 0; padding: 12px 16px; font: 12.5px/1.5 "Cascadia Mono", Consolas, monospace; color: #1f2328; white-space: pre-wrap; overflow-wrap: anywhere; }
        """;

    private static void AddToPage(HtmlNode head, HtmlNode body, string fileName, string source, Findings found)
    {
        head.PrependChild(HtmlNode.CreateNode($"<style>{Style}</style>"));
        head.PrependChild(HtmlNode.CreateNode($"<meta http-equiv=\"Content-Security-Policy\" content=\"{Policy}\">"));
        head.PrependChild(HtmlNode.CreateNode("<meta charset=\"utf-8\">"));

        var shown = source.Length > LargestSource ? source[..LargestSource] : source;
        var more = source.Length > LargestSource ? "\n\n… the rest of the file is not shown here." : string.Empty;
        body.PrependChild(HtmlNode.CreateNode($"<div id=\"jot-source\"><pre>{WebUtility.HtmlEncode(shown + more)}</pre></div>"));

        var notes = new List<string>();
        if (found.Scripts > 0)
            notes.Add($"{found.Scripts} script{(found.Scripts == 1 ? "" : "s")} removed");

        if (found.FromTheWeb > 0)
            notes.Add($"{found.FromTheWeb} thing{(found.FromTheWeb == 1 ? "" : "s")} from the web not loaded");

        if (found.LeftOut > 0)
            notes.Add($"{found.LeftOut} file{(found.LeftOut == 1 ? "" : "s")} it uses left out");

        var said = notes.Count == 0 ? "Scripts and anything from the web are not loaded." : string.Join(", ", notes) + ".";
        body.PrependChild(HtmlNode.CreateNode(
            $"<div id=\"jot-bar\"><b>{WebUtility.HtmlEncode(fileName)}</b><a href=\"#jot-page\">Page</a><a href=\"#jot-source\">Source</a><span>{WebUtility.HtmlEncode(said)}</span></div>"));
    }
}
