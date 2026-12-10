using Jot.Plugins;

namespace Jot.Plugins.CommonTextFormats;

/// <summary>
/// Says the common text formats are text. Jot itself shows and edits only Markdown notes and <c>.txt</c> files, and
/// says it can't show any other. A file of one of these kinds opens in Jot's own text editor instead, is saved the way
/// any text file is, and is searched with the notes. This plugin shows nothing of its own: take an extension out of the
/// list, or add one, and rebuild.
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
}
