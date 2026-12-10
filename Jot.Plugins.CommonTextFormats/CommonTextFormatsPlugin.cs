using System.Text.Encodings.Web;
using System.Text.Json;
using Jot.Plugins;

namespace Jot.Plugins.CommonTextFormats;

/// <summary>
/// Says the common text formats are text. Jot itself shows and edits only Markdown notes and <c>.txt</c> files, and
/// says it can't show any other. A file of one of these kinds opens in Jot's own text editor instead, is saved the way
/// any text file is, and is searched with the notes. JSON is laid out with indentation when it is read; the file and the
/// editor keep it as written. Take an extension out of the list, or add one, and rebuild.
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

    /// <summary>JSON laid out with indentation. Anything that isn't valid JSON is shown as it is.</summary>
    public string? FormatForReading(string extension, string text)
    {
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
