using System.Collections.Concurrent;

namespace Jot.Services.Search;

/// <summary>
/// What a search has read from files, kept so that the next search, which is usually the same words with one more letter,
/// needn't read them again. A file's entry is used only while its last-write time and size are what they were, so a
/// file that has changed is read afresh. Safe to use from several threads at once.
/// </summary>
/// <remarks>
/// Meant to live for as long as one run of searches lasts, and to be <see cref="Clear"/>ed when the search box is emptied,
/// which also frees the memory. Text is kept only up to <see cref="MaxChars"/>; past that, what was kept is dropped.
/// </remarks>
public sealed class SearchTextCache
{
    /// <summary>The most characters of text kept: about 32 MB.</summary>
    public const long MaxChars = 16_000_000;

    private readonly record struct Stamp(long Ticks, long Length);

    private readonly ConcurrentDictionary<string, (Stamp Stamp, string? Heading)> _headings = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (Stamp Stamp, string Text)> _texts = new(StringComparer.OrdinalIgnoreCase);
    private long _chars;

    public void Clear()
    {
        _headings.Clear();
        _texts.Clear();
        Interlocked.Exchange(ref _chars, 0);
    }

    private static Stamp StampOf(FileInfo file) => new(file.LastWriteTimeUtc.Ticks, file.Length);

    /// <summary>A note's heading, or null when it has none, read by <paramref name="read"/> unless it is already known.</summary>
    public string? Heading(FileInfo file, Func<FileInfo, string?> read)
    {
        var stamp = StampOf(file);
        if (_headings.TryGetValue(file.FullName, out var known) && known.Stamp == stamp)
            return known.Heading;

        var heading = read(file);
        _headings[file.FullName] = (stamp, heading);
        return heading;
    }

    /// <summary>
    /// A file's text, read by <paramref name="read"/> unless it is already known. Null, which means it has none to search,
    /// is not kept: a file that couldn't be read may be readable next time.
    /// </summary>
    public string? Text(FileInfo file, Func<string?> read)
    {
        var stamp = StampOf(file);
        if (_texts.TryGetValue(file.FullName, out var known) && known.Stamp == stamp)
            return known.Text;

        var text = read();
        if (text is null)
            return null;

        if (Interlocked.Add(ref _chars, text.Length) > MaxChars)
        {
            _texts.Clear();
            Interlocked.Exchange(ref _chars, text.Length);
        }

        _texts[file.FullName] = (stamp, text);
        return text;
    }
}
