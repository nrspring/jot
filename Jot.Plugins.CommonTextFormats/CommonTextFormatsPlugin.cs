using System.Text.Encodings.Web;
using System.Text.Json;
using Jot.Plugins;

namespace Jot.Plugins.CommonTextFormats;

/// <summary>
/// Says the common text formats are text. Jot itself shows and edits only Markdown notes and <c>.txt</c> files, and
/// says it can't show any other. A file of one of these kinds opens in Jot's own text editor instead, is saved the way
/// any text file is, and is searched with the notes. JSON, XML and YAML are laid out with indentation when they are read; the file and the
/// editor keep it as written. CSV and TSV files can be shown as a table and edited in the grid that notes' tables use. Take an extension out of the list, or add one, and rebuild.
/// </summary>
public sealed class CommonTextFormatsPlugin : ITextFormatPlugin
{
    public string Name => "Common text formats";

    public IReadOnlyList<string> Extensions { get; } =
    [
        // Data
        ".json", ".jsonl", ".csv", ".tsv", ".xml", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf", ".properties",
        // Logs and plain records
        ".log", ".srt", ".vtt", ".ics", ".vcf", ".bib",
        // The text of the web and of queries
        ".css", ".svg", ".sql"
    ];

    public IReadOnlyList<string> TableExtensions { get; } = [".csv", ".tsv"];

    /// <summary>Formats whose indentation shows how things are grouped, so Jot colours each level.</summary>
    public IReadOnlyList<string> LevelExtensions { get; } = [".json", ".xml", ".yaml", ".yml"];

    /// <summary>The cells of a comma, semicolon or tab separated file. The first row is the headings.</summary>
    public IReadOnlyList<IReadOnlyList<string>>? ReadTable(string extension, string text) =>
        extension is ".csv" or ".tsv" ? Delimited.Read(text, Delimited.SeparatorOf(extension, text)) : null;

    /// <summary>The file's text for these cells: its own separator and line endings, and quotes only where a cell needs them.</summary>
    public string? WriteTable(string extension, IReadOnlyList<IReadOnlyList<string>> rows, string original) =>
        extension is ".csv" or ".tsv" ? Delimited.Write(rows, Delimited.SeparatorOf(extension, original), original) : null;

    private static readonly JsonWriterOptions Indented = new()
    {
        Indented = true,
        // Letters stay letters (é, 日本) and "<" stays "<", rather than becoming \u00E9 and \u003C.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions Lenient = new()
    {
        // Comments aren't JSON, and laying a file out without them would show something other than what it holds.
        AllowTrailingCommas = true,
        MaxDepth = 256,
    };

    /// <summary>JSON, XML and YAML laid out with indentation. Anything that isn't valid in its format is shown as it is.</summary>
    public string? FormatForReading(string extension, string text)
    {
        if (extension == ".xml")
            return Layouts.Xml(text);

        if (extension is ".yaml" or ".yml")
            return Layouts.Yaml(text);

        if (extension != ".json")
            return null;

        try
        {
            using var document = JsonDocument.Parse(text, Lenient);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, Indented))
                document.WriteTo(writer);

            var formatted = System.Text.Encoding.UTF8.GetString(stream.ToArray());
            return formatted == text ? null : formatted;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
