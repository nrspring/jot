namespace Jot.Services.Projects.Models;

/// <summary>What a file in a project is, which decides how it is shown.</summary>
public enum FileKind
{
    /// <summary>A Markdown note: shown formatted, and edited.</summary>
    Note,

    /// <summary>Any other file, shown as text if it is text.</summary>
    Text,

    /// <summary>A PNG or JPEG picture.</summary>
    Image,

    /// <summary>A PDF document.</summary>
    Pdf,

    /// <summary>An Excel workbook (.xlsx or .xlsm): shown as a grid, edited in Excel.</summary>
    Spreadsheet,

    /// <summary>A web page (.html or .htm): shown in a browser view with scripts switched off, opened in the browser to use.</summary>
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
        _ => FileKind.Text
    };
}
