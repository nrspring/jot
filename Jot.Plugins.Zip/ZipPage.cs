using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace Jot.Plugins.Zip;

/// <summary>
/// Turns a zip archive into a web page for looking at: the folders and files inside as a tree, each with its size, its
/// size packed and its date. Nothing inside is read, only the archive's list of names, so no file is ever unpacked, and
/// nothing on the page opens one. Folders fold with <c>&lt;details&gt;</c>, which works with scripts off.
/// </summary>
internal static class ZipPage
{
    /// <summary>The most entries listed. An archive with more is cut here and says so.</summary>
    public const int MaxEntries = 20_000;

    /// <summary>The deepest the tree goes. What is below that stays in one name, so a hostile path can't nest the page without end.</summary>
    public const int MaxDepth = 32;

    /// <summary>The longest name shown for one folder or file. A longer one is cut.</summary>
    public const int MaxNameLength = 255;

    /// <summary>The most characters of page written. Jot refuses a page over 16 MB, so this leaves room for what is round the tree.</summary>
    private const int Budget = 12_000_000;

    /// <summary>A folder of the tree: what is made from the archive's paths, not the archive's own entries.</summary>
    private sealed class Folder(string name)
    {
        public string Name { get; } = name;
        public SortedDictionary<string, Folder> Folders { get; } = new(StringComparer.Ordinal);
        public List<Item> Files { get; } = [];

        /// <summary>The folder's own date, when the archive has an entry for it.</summary>
        public DateTimeOffset? Modified { get; set; }

        // Worked out for everything below the folder, once the tree is built.
        public long Size { get; set; }
        public long Packed { get; set; }
        public int FileCount { get; set; }
        public int FolderCount { get; set; }
    }

    private readonly record struct Item(string Name, long Size, long Packed, DateTimeOffset Modified);

    /// <summary>The page for an archive, or a page saying why there is none (a damaged file, an empty one).</summary>
    public static string Render(byte[] content, string fileName)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            var total = zip.Entries.Count;
            if (total == 0)
                return Notice(fileName, "This archive is empty.");

            var root = new Folder(string.Empty);
            foreach (var entry in zip.Entries.Take(MaxEntries))
                Add(root, entry);

            Totals(root);
            return Archive(fileName, root, total);
        }
        catch (Exception)
        {
            // A damaged file, a part of a bigger archive, one in a form the reader doesn't know: they fail in many ways.
            return Notice(fileName, "This doesn't look like a zip archive that can be read. It may be damaged, or only part of one.");
        }
    }

    private static void Add(Folder root, ZipArchiveEntry entry)
    {
        // Some tools write backslashes. "." parts and empty ones (from "a//b" and a leading "/") say nothing, so they go.
        var path = entry.FullName.Replace('\\', '/');
        var isFolder = path.EndsWith('/');
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(x => x != ".").ToArray();
        if (parts.Length == 0)
            return;

        if (parts.Length > MaxDepth)
            parts = [.. parts.Take(MaxDepth - 1), string.Join('/', parts.Skip(MaxDepth - 1))];

        var folder = root;
        var folders = isFolder ? parts.Length : parts.Length - 1;
        for (var i = 0; i < folders; i++)
        {
            var name = Cut(parts[i]);
            if (!folder.Folders.TryGetValue(name, out var next))
                folder.Folders[name] = next = new Folder(name);

            folder = next;
        }

        if (isFolder)
            folder.Modified = entry.LastWriteTime;
        else
            folder.Files.Add(new Item(Cut(parts[^1]), entry.Length, entry.CompressedLength, entry.LastWriteTime));
    }

    private static string Cut(string name) =>
        name.Length <= MaxNameLength ? name : name[..(MaxNameLength - 1)] + "…";

    /// <summary>Adds up the sizes and counts of everything below each folder.</summary>
    private static void Totals(Folder folder)
    {
        folder.Size = folder.Files.Sum(x => x.Size);
        folder.Packed = folder.Files.Sum(x => x.Packed);
        folder.FileCount = folder.Files.Count;
        folder.FolderCount = folder.Folders.Count;
        foreach (var child in folder.Folders.Values)
        {
            Totals(child);
            folder.Size += child.Size;
            folder.Packed += child.Packed;
            folder.FileCount += child.FileCount;
            folder.FolderCount += child.FolderCount;
        }
    }

    private static string Archive(string fileName, Folder root, int total)
    {
        var body = new StringBuilder();
        // A small archive is shown unfolded. A big one starts with the top level only, so it is a short list to find a way in.
        var openAll = root.FileCount + root.FolderCount <= 300;
        var tooBig = Emit(body, root, 0, openAll);

        var summary = new StringBuilder();
        summary.Append(root.FileCount == 1 ? "1 file" : $"{root.FileCount:N0} files");
        if (root.FolderCount > 0)
            summary.Append(root.FolderCount == 1 ? " in 1 folder" : $" in {root.FolderCount:N0} folders");
        summary.Append(" · ").Append(Size(root.Size));
        if (root.Size > 0 && root.Packed < root.Size)
            summary.Append(", ").Append(Size(root.Packed)).Append(" packed");

        var note = "The contents are listed here, not opened.";
        if (total > MaxEntries)
            note = $"The first {MaxEntries:N0} of {total:N0} entries only: the archive has too many to list. " + note;
        else if (tooBig)
            note = "The list is cut short: the archive is too big to show in full. " + note;

        return $"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><title>{Encode(fileName)}</title>
            <style>{Style}</style></head><body>
            <h1>{Encode(fileName)}</h1>
            <p class="note">{summary}. {note}</p>
            <div class="head"><span class="n">Name</span><span>Size</span><span>Packed</span><span>Modified</span></div>
            {body}</body></html>

            """;
    }

    /// <summary>
    /// Writes a folder's folders and then its files, each in order of name. Returns true if it stopped early because the
    /// page was getting too big.
    /// </summary>
    private static bool Emit(StringBuilder html, Folder folder, int depth, bool openAll)
    {
        foreach (var child in folder.Folders.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Name, StringComparer.Ordinal))
        {
            if (html.Length > Budget)
                return true;

            var open = openAll || depth == 0 ? " open" : string.Empty;
            var count = child.FileCount == 1 ? "1 file" : $"{child.FileCount:N0} files";
            html.Append("<details").Append(open).Append("><summary style=\"--d:").Append(depth).Append("\"><span class=\"n\" title=\"")
                .Append(Encode(child.Name)).Append("\"><i class=\"chev\"></i><i class=\"folder\"></i>").Append(Encode(child.Name))
                .Append("<em>").Append(count).Append("</em></span><span>").Append(Size(child.Size)).Append("</span><span>")
                .Append(Size(child.Packed)).Append("</span><span>").Append(Date(child.Modified)).Append("</span></summary>\n");
            var cut = Emit(html, child, depth + 1, openAll);
            html.Append("</details>\n");
            if (cut)
                return true;
        }

        foreach (var file in folder.Files.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Name, StringComparer.Ordinal))
        {
            if (html.Length > Budget)
                return true;

            html.Append("<div class=\"row\" style=\"--d:").Append(depth).Append("\"><span class=\"n\" title=\"").Append(Encode(file.Name))
                .Append("\"><i class=\"sp\"></i><i class=\"file\"></i>").Append(Encode(file.Name)).Append("</span><span>")
                .Append(Size(file.Size)).Append("</span><span>").Append(Size(file.Packed)).Append("</span><span>")
                .Append(Date(file.Modified)).Append("</span></div>\n");
        }

        return false;
    }

    /// <summary>"512 B", "1.5 KB", "3 MB": in the units a person reads, whatever the computer's language.</summary>
    internal static string Size(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";

        string[] units = ["KB", "MB", "GB", "TB"];
        var value = bytes / 1024.0;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString("0.#", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    private static string Date(DateTimeOffset? date) =>
        date is { } d ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty;

    private static string Notice(string fileName, string message) =>
        $"<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>{Encode(fileName)}</title>\n<style>{Style}</style></head><body><p class=\"notice\">{Encode(message)}</p></body></html>\n";

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    /// <summary>
    /// The page's look: Jot's own dark one, with the same near-black surface, text greys and amber as the app, since Jot
    /// shows a page on white and leaves the page to cover it. Every row is a grid of the same four columns, so the figures
    /// line up down the tree.
    /// </summary>
    private const string Style = """
        :root{color-scheme:dark}
        html{background:#16171a}
        body{margin:0;padding-bottom:16px;font:13px "Segoe UI",system-ui,sans-serif;color:#ededef;background:#16171a}
        h1{margin:0;padding:16px 12px 2px;font-size:16px;font-weight:600;overflow-wrap:anywhere}
        .note,.notice{margin:0;padding:2px 12px 12px;color:#a1a1aa;font-size:12px}
        .notice{padding:24px;font-size:14px;color:#ededef}
        .head,summary,.row{display:grid;grid-template-columns:minmax(0,1fr) 84px 84px 132px;align-items:center;height:27px;box-sizing:border-box;border-bottom:1px solid #222327}
        .head{position:sticky;top:0;z-index:1;background:#1c1d21;color:#a1a1aa;border-bottom:1px solid #2a2b30}
        .head span:not(.n),summary span:not(.n),.row span:not(.n){padding:0 12px 0 0;text-align:right;white-space:nowrap;color:#a1a1aa}
        .head span:last-child,summary span:last-child,.row span:last-child{text-align:left}
        .n{padding-left:calc(var(--d,0) * 20px + 12px);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
        .head .n{padding-left:12px}
        summary{list-style:none;cursor:default}
        summary::-webkit-details-marker{display:none}
        summary:hover,.row:hover{background:#222328}
        summary .n{font-weight:600}
        em{margin-left:10px;font-style:normal;font-weight:400;font-size:12px;color:#71717a}
        i{display:inline-block;vertical-align:middle}
        .chev{width:0;height:0;margin-right:7px;border-left:5px solid #a1a1aa;border-top:4px solid transparent;border-bottom:4px solid transparent}
        details[open]>summary .chev{transform:rotate(90deg)}
        .sp{width:5px;margin-right:7px}
        .folder{width:14px;height:10px;margin-right:8px;border-radius:2px;background:#f2b544}
        .file{width:9px;height:12px;margin-right:9px;box-sizing:border-box;border:1px solid #71717a;border-radius:1px;background:#26272c}
        """;
}
