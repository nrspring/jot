namespace Jot.Services.Projects.Models;

/// <summary>What a file in a project is, which decides how it is shown.</summary>
public enum FileKind
{
    /// <summary>A Markdown note: shown formatted, and edited.</summary>
    Note,

    /// <summary>A plain text file (.txt): shown and edited as text, like a note without the formatting.</summary>
    Text,

    /// <summary>
    /// Any other file. Jot can't show it itself: a viewer plugin may show it, a text format plugin may say it is text, and
    /// otherwise Jot says so and offers to open it in the program the computer uses for it.
    /// </summary>
    Other,

    /// <summary>A PNG or JPEG picture.</summary>
    Image,

    /// <summary>A PDF document.</summary>
    Pdf,

    /// <summary>An Excel workbook (.xlsx or .xlsm): shown as a grid, edited in Excel.</summary>
    Spreadsheet,

    /// <summary>A web page (.html or .htm): shown by a viewer plugin, opened in the browser to use.</summary>
    Html
}

public static class FileKinds
{
    /// <summary>The kind of file a name or path is, from its extension.</summary>
    public static FileKind Of(string? fileName) => Path.GetExtension(fileName)?.ToLowerInvariant() switch
    {
        ".md" => FileKind.Note,
        ".png" or ".jpg" or ".jpeg" => FileKind.Image,
        ".pdf" => FileKind.Pdf,
        ".xlsx" or ".xlsm" => FileKind.Spreadsheet,
        ".html" or ".htm" => FileKind.Html,
        ".txt" => FileKind.Text,
        _ => FileKind.Other
    };
}
