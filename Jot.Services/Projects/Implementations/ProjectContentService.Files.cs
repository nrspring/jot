using System.Collections.Concurrent;
using System.Text;
using System.Text.Unicode;
using Jot.Services.Projects.Models;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
    /// <summary>The largest file that is shown. Bigger ones are refused rather than slowing the screen down.</summary>
    public const int MaxViewableBytes = 512 * 1024;

    public FileContent ReadFile(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileContent(null, "That file is not part of this project.");

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return new FileContent(null, "This file no longer exists. Refresh to see what is there now.");

            if (file.Length > MaxViewableBytes)
                return new FileContent(null, $"This file is too large to show ({file.Length / 1024:N0} KB). Jot shows files up to {MaxViewableBytes / 1024} KB.");

            var bytes = File.ReadAllBytes(path);

            // A zero byte almost never occurs in text, and does in images, archives and documents.
            if (Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8192)) >= 0)
                return new FileContent(null, "This file isn't text, so Jot can't show it.");

            // A file that isn't UTF-8, such as one saved by an older program as Windows-1252, is read as that, and
            // written back as that (see WriteFile), so opening and saving it never turns its letters into "?".
            if (!IsUtf8(bytes))
                return new FileContent(LegacyEncodingFor(bytes).GetString(bytes), null, file.LastWriteTimeUtc);

            // Valid UTF-8, so decoded once, without the byte-order mark if it has one.
            var skip = HasUtf8Bom(bytes) ? 3 : 0;
            return new FileContent(Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip), null, file.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileContent(null, $"Jot couldn't read this file: {ex.Message}");
        }
    }

    /// <summary>True when every byte of the file is valid UTF-8 (plain ASCII included).</summary>
    private static bool IsUtf8(byte[] bytes) => Utf8.IsValid(bytes);

    private static bool HasUtf8Bom(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    /// <summary>How a file is written: what a save has to keep the same. Worked out from the file's bytes.</summary>
    /// <param name="Ticks">The file's last-write time when it had these bytes, with <paramref name="Length"/>: it is only this file while both are as they were.</param>
    /// <param name="Legacy">The encoding of a file that isn't UTF-8, or null for UTF-8.</param>
    private sealed record FileStyle(long Ticks, long Length, bool HasBom, string Newline, Encoding? Legacy)
    {
        public static FileStyle Of(byte[] bytes, long ticks)
        {
            // The line endings it uses (a file with none takes the system's), and whether it starts with a byte-order mark.
            var head = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 65536));
            var newline = head.Contains("\r\n") ? "\r\n" : head.Contains('\n') ? "\n" : Environment.NewLine;
            return new FileStyle(ticks, bytes.Length, HasUtf8Bom(bytes), newline, IsUtf8(bytes) ? null : LegacyEncodingFor(bytes));
        }
    }

    /// <summary>
    /// The style of files Jot has written, by path, so that saving again, as autosave does every time typing pauses, doesn't
    /// read the file back to find out what it already knows. Used only while the file is as Jot left it.
    /// </summary>
    private readonly ConcurrentDictionary<string, FileStyle> _written = new(StringComparer.OrdinalIgnoreCase);

    private const int MaxWrittenStyles = 256;

    /// <summary>
    /// How to read and write a file that isn't UTF-8: Windows-1252, which most such text files are, or failing that
    /// Latin-1, which has a letter for every byte. Neither changes a byte on the way through. Both refuse a letter they
    /// can't hold when writing, rather than changing it.
    /// </summary>
    private static Encoding LegacyEncodingFor(byte[] bytes)
    {
        try
        {
            var windows = CodePagesEncodingProvider.Instance.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            if (windows is not null)
            {
                windows.GetCharCount(bytes);
                return windows;
            }
        }
        catch (DecoderFallbackException)
        {
            // A byte Windows-1252 has no letter for.
        }

        return Encoding.GetEncoding("iso-8859-1", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }

    /// <summary>The largest picture or PDF that is shown or copied.</summary>
    public const long MaxMediaBytes = 50 * 1024 * 1024;

    public FileBytes ReadBytes(string projectPath, string relativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileBytes(null, "That file is not part of this project.");

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return new FileBytes(null, "This file no longer exists. Refresh to see what is there now.");

            if (file.Length > MaxMediaBytes)
                return new FileBytes(null, $"This file is too large to show ({file.Length / 1024 / 1024:N0} MB). Jot shows pictures and PDFs up to {MaxMediaBytes / 1024 / 1024} MB.");

            // Share with writers: Excel keeps a workbook open while it is being edited, and a plain read would be refused.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return new FileBytes(memory.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileBytes(null, $"Jot couldn't read this file: {ex.Message}");
        }
    }

    public FileCopyResult CopyOut(string projectPath, string relativePath, string destinationFolder)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileCopyResult(false, "That file is not part of this project.");

        if (string.IsNullOrWhiteSpace(destinationFolder))
            return new FileCopyResult(false, "There is no folder to copy it to.");

        return CopyWithoutReplacing(path, destinationFolder, makeFolder: true);
    }

    private readonly Lock _writeLock = new();

    public FileSaveResult WriteFile(string projectPath, string relativePath, string text, DateTime? expectedLastWriteUtc)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileSaveResult(false, "That file is not part of this project.");

        // Two tabs can save the same file. Keep the timestamp check and replacement together.
        lock (_writeLock)
            return WriteResolvedFile(path, text ?? string.Empty, expectedLastWriteUtc);
    }

    private FileSaveResult WriteResolvedFile(string path, string text, DateTime? expectedLastWriteUtc)
    {
        var temp = path + ".jot-tmp";
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return new FileSaveResult(false, "This file no longer exists, so it can't be saved. Refresh to see what is there now.");

            if (file.IsReadOnly)
                return new FileSaveResult(false, "This file is read-only, so Jot can't save changes to it.");

            if (expectedLastWriteUtc is { } expected && file.LastWriteTimeUtc != expected)
                return new FileSaveResult(false, "This file was changed outside Jot after you opened it.", Conflict: true);

            // Keep the file the way it was: its line endings (a new file takes the system's), whether it has a BOM, and its
            // encoding. A file Jot wrote and nothing has touched since is known already, and isn't read again.
            if (!_written.TryGetValue(path, out var style) || style.Ticks != file.LastWriteTimeUtc.Ticks || style.Length != file.Length)
                style = FileStyle.Of(File.ReadAllBytes(path), file.LastWriteTimeUtc.Ticks);

            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            if (style.Newline != "\n")
                normalized = normalized.Replace("\n", style.Newline);

            byte[] bytes;
            if (style.Legacy is null)
            {
                var preamble = style.HasBom ? Encoding.UTF8.Preamble : default;
                bytes = new byte[preamble.Length + Encoding.UTF8.GetByteCount(normalized)];
                preamble.CopyTo(bytes);
                Encoding.UTF8.GetBytes(normalized, bytes.AsSpan(preamble.Length));
            }
            else
            {
                // The file was not UTF-8 when it was read, so it is saved the way it was read. A letter it can't hold is
                // refused rather than changed.
                try
                {
                    bytes = style.Legacy.GetBytes(normalized);
                }
                catch (EncoderFallbackException)
                {
                    return new FileSaveResult(false, "This file isn't saved as UTF-8 text, and what is typed now has a character it can't hold. Take that character out to save, or change the file in another program.");
                }
            }

            if (bytes.Length > MaxViewableBytes)
                return new FileSaveResult(false, $"This is too long to save: Jot works with files up to {MaxViewableBytes / 1024} KB.");

            File.WriteAllBytes(temp, bytes);
            Replace(temp, path);

            // What was written is what the next save will find, as a file's style is worked out from its bytes.
            var saved = new FileInfo(path);
            if (_written.Count >= MaxWrittenStyles)
                _written.Clear();

            _written[path] = FileStyle.Of(bytes, saved.LastWriteTimeUtc.Ticks);
            return new FileSaveResult(true, null, false, saved.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return new FileSaveResult(false, $"Jot couldn't save this file: {ex.Message}");
        }
    }

    /// <summary>
    /// Puts <paramref name="temp"/> in the place of <paramref name="path"/>. Windows refuses while the old file is open,
    /// as it is for a moment when the list reads a note's title or another program looks at it, so it is tried again.
    /// </summary>
    private static void Replace(string temp, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(20);
            }
        }
    }
}
