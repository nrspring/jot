using System.Text;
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

            using var stream = new MemoryStream(bytes);
            using var reader = new StreamReader(stream);   // honours a byte-order mark, otherwise UTF-8
            return new FileContent(reader.ReadToEnd(), null, file.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileContent(null, $"Jot couldn't read this file: {ex.Message}");
        }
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

    public FileSaveResult WriteFile(string projectPath, string relativePath, string text, DateTime? expectedLastWriteUtc)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return new FileSaveResult(false, "That file is not part of this project.");

        text ??= string.Empty;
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

            // Keep the file the way it was: its line endings (a new file takes the system's) and whether it has a BOM.
            var existing = File.ReadAllBytes(path);
            var hasBom = existing.Length >= 3 && existing[0] == 0xEF && existing[1] == 0xBB && existing[2] == 0xBF;
            var head = Encoding.UTF8.GetString(existing, 0, Math.Min(existing.Length, 65536));
            var newline = head.Contains("\r\n") ? "\r\n" : head.Contains('\n') ? "\n" : Environment.NewLine;

            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            if (newline != "\n")
                normalized = normalized.Replace("\n", newline);

            var bytes = new UTF8Encoding(hasBom).GetPreamble().Concat(Encoding.UTF8.GetBytes(normalized)).ToArray();
            if (bytes.Length > MaxViewableBytes)
                return new FileSaveResult(false, $"This is too long to save: Jot works with files up to {MaxViewableBytes / 1024} KB.");

            File.WriteAllBytes(temp, bytes);
            Replace(temp, path);
            return new FileSaveResult(true, null, false, new FileInfo(path).LastWriteTimeUtc);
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
