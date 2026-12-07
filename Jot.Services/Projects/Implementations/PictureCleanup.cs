using System.Net;

namespace Jot.Services.Projects.Implementations;

/// <summary>What a run did. Paths are of the files as they were before being moved.</summary>
/// <param name="Moved">Pictures nothing referred to, now in their project's trash.</param>
/// <param name="Restored">Pictures referred to again, taken back out of it.</param>
/// <param name="Deleted">Files that had been in a trash too long, now gone for good. Paths are of where they were in it.</param>
/// <param name="Problem">Why nothing was done, or what couldn't be moved. Null when all went well.</param>
public sealed record PictureCleanupResult(IReadOnlyList<string> Moved, IReadOnlyList<string> Restored, IReadOnlyList<string> Deleted, string? Problem = null);

/// <summary>
/// Moves the pictures no longer used out of notes' ".assets" folders into a ".trash" folder at the top of their project,
/// and moves one back as soon as something refers to it again, so undoing or pasting the text brings the picture with it.
/// Only what has stayed in a trash for a long while is deleted. A picture counts as used if any note, web page or text file in the whole notes folder, or the
/// text of an open note, mentions it by its ".assets" folder and name; in any doubt it stays.
/// </summary>
public static class PictureCleanup
{
    /// <summary>The folder at the top of a project that unused pictures go to, in the same folders as they came from.</summary>
    public const string TrashFolderName = ".trash";

    private static readonly string[] PictureExtensions = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".svg"];

    private static readonly string[] TextExtensions = [".md", ".markdown", ".html", ".htm", ".txt"];

    /// <param name="notesRoot">The folder all the projects are in. Everything under it is looked through for references.</param>
    /// <param name="projects">The folders of the projects to clean up.</param>
    /// <param name="openTexts">The text of the notes that are open, which may not have been saved yet.</param>
    /// <param name="minimumAge">A picture added more recently than this is left alone: its note may not have been written yet.</param>
    /// <param name="keepFor">What went into a trash longer ago than this is deleted.</param>
    public static PictureCleanupResult Run(string notesRoot, IEnumerable<string> projects, IEnumerable<string> openTexts, TimeSpan minimumAge, TimeSpan keepFor)
    {
        var moved = new List<string>();
        var restored = new List<string>();
        var deleted = new List<string>();

        References references;
        try
        {
            // Every one has to be read before anything is judged unused: one left out could be the one that uses it.
            var texts = Files(notesRoot)
                .Where(x => HasExtension(x, TextExtensions))
                .Select(Read)
                .Concat(openTexts);
            references = new References(texts);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new PictureCleanupResult(moved, restored, deleted, $"Nothing was moved or deleted, because not every note could be read: {ex.Message}");
        }

        string? problem = null;
        var newest = DateTime.UtcNow - minimumAge;
        foreach (var project in projects)
        {
            try
            {
                restored.AddRange(Restore(project, references));

                var trash = Path.Combine(project, TrashFolderName);
                if (IsLink(trash))
                    continue;

                // After restoring, so nothing that is wanted back is deleted.
                DeleteOld(project, references, DateTime.UtcNow - keepFor, deleted, ref problem);

                foreach (var file in Files(project).ToList())
                {
                    var relative = Path.GetRelativePath(project, file);
                    if (!HasExtension(file, PictureExtensions) || KeyOf(relative) is not { } key || references.Mention(key))
                        continue;

                    if (File.GetCreationTimeUtc(file) > newest || File.GetLastWriteTimeUtc(file) > newest)
                        continue;

                    try
                    {
                        var target = Path.Combine(trash, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        MakeRoom(target);

                        // In the trash, a file's date is when it went in. Set before the move, so it is never there with an old one.
                        File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
                        File.Move(file, target);
                        moved.Add(file);
                        RemoveEmptyFolders(Path.GetDirectoryName(file)!, project);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Open in something else, perhaps. It will be tried again next time.
                        problem = $"Couldn't move {file}: {ex.Message}";
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problem = $"Couldn't clean up {project}: {ex.Message}";
            }
        }

        return new PictureCleanupResult(moved, restored, deleted, problem);
    }

    /// <summary>Takes back out of a project's trash the pictures that <paramref name="text"/> refers to, and says which.</summary>
    public static IReadOnlyList<string> Restore(string projectPath, string text)
    {
        try
        {
            return Directory.Exists(Path.Combine(projectPath, TrashFolderName)) ? Restore(projectPath, new References([text])) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<string> Restore(string project, References references)
    {
        var restored = new List<string>();
        var trash = Path.Combine(project, TrashFolderName);
        if (!Directory.Exists(trash) || IsLink(trash))
            return restored;

        foreach (var file in Files(trash).ToList())
        {
            var relative = Path.GetRelativePath(trash, file);
            if (KeyOf(relative) is not { } key || !references.Mention(key))
                continue;

            // Never over a picture that is there now.
            var original = Path.Combine(project, relative);
            if (File.Exists(original))
                continue;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                File.Move(file, original);
                restored.Add(original);
                RemoveEmptyFolders(Path.GetDirectoryName(file)!, project);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // It stays in the trash, and is tried again next time.
            }
        }

        return restored;
    }

    /// <summary>Deletes for good everything that went into a project's trash before <paramref name="oldest"/>.</summary>
    private static void DeleteOld(string project, References references, DateTime oldest, List<string> deleted, ref string? problem)
    {
        var trash = Path.Combine(project, TrashFolderName);
        if (!Directory.Exists(trash))
            return;

        foreach (var file in Files(trash).ToList())
        {
            if (File.GetLastWriteTimeUtc(file) > oldest)
                continue;

            // Used, yet couldn't be put back just now: it stays until it can be.
            var relative = Path.GetRelativePath(trash, file);
            if (KeyOf(relative) is { } key && references.Mention(key) && !File.Exists(Path.Combine(project, relative)))
                continue;

            try
            {
                File.Delete(file);
                deleted.Add(file);
                RemoveEmptyFolders(Path.GetDirectoryName(file)!, project);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problem = $"Couldn't delete {file}: {ex.Message}";
            }
        }
    }

    /// <summary>How a file is referred to: from its ".assets" folder down, "plan.assets/photo.png". Null when it isn't in one.</summary>
    private static string? KeyOf(string relativePath)
    {
        var parts = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var assets = Array.FindLastIndex(parts, Math.Max(parts.Length - 2, 0), x => x.EndsWith(ProjectContentService.AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase));
        return parts.Length < 2 || assets < 0 ? null : string.Join('/', parts[assets..]).ToLowerInvariant();
    }

    /// <summary>The texts that can refer to a picture, each as written and as it reads once "%20" and the like are undone.</summary>
    private sealed class References
    {
        private readonly List<string> _texts = [];

        public References(IEnumerable<string> texts)
        {
            foreach (var text in texts)
            {
                Add(text);

                var plain = WebUtility.HtmlDecode(Uri.UnescapeDataString(text));
                if (plain != text)
                    Add(plain);
            }
        }

        private void Add(string text)
        {
            var lower = text.ToLowerInvariant();
            if (!lower.Contains('\\'))
            {
                _texts.Add(lower);
                return;
            }

            // A backslash may stand between folders, or only escape the character after it. Both are looked at.
            _texts.Add(lower.Replace('\\', '/'));
            _texts.Add(lower.Replace("\\", string.Empty));
        }

        public bool Mention(string key)
        {
            // "![[photo.png]]" names the file alone, which other Markdown tools understand.
            var byName = "[[" + key[(key.LastIndexOf('/') + 1)..];
            return _texts.Any(x => x.Contains(key, StringComparison.Ordinal) || x.Contains(byName, StringComparison.Ordinal));
        }
    }

    /// <summary>Every file under a folder, leaving out trash folders and not following links to elsewhere.</summary>
    private static IEnumerable<string> Files(string folder)
    {
        var directory = new DirectoryInfo(folder);
        foreach (var file in directory.GetFiles())
            yield return file.FullName;

        foreach (var child in directory.GetDirectories())
        {
            if (child.Name.Equals(TrashFolderName, StringComparison.OrdinalIgnoreCase) || child.Name == ".git" || child.LinkTarget is not null)
                continue;

            foreach (var file in Files(child.FullName))
                yield return file;
        }
    }

    private static bool HasExtension(string path, string[] extensions) =>
        extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static bool IsLink(string folder) => new DirectoryInfo(folder) is { Exists: true, LinkTarget: not null };

    // Shared with whatever else has it open, so reading never gets in the way of a save.
    private static string Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>If the trash already has a file of this name, from an earlier time, it is renamed so both are kept.</summary>
    private static void MakeRoom(string target)
    {
        if (!File.Exists(target))
            return;

        var folder = Path.GetDirectoryName(target)!;
        var stem = Path.GetFileNameWithoutExtension(target);
        var extension = Path.GetExtension(target);
        var aside = Path.Combine(folder, $"{stem} (earlier){extension}");
        for (var i = 2; File.Exists(aside); i++)
            aside = Path.Combine(folder, $"{stem} (earlier {i}){extension}");

        File.Move(target, aside);
    }

    /// <summary>Removes a folder left empty, and those above it, up to the project's own.</summary>
    private static void RemoveEmptyFolders(string folder, string project)
    {
        var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(project));
        var current = Path.GetFullPath(folder);
        while (current.Length > top.Length && current.StartsWith(top, StringComparison.OrdinalIgnoreCase)
               && (current.Contains(ProjectContentService.AssetsFolderSuffix, StringComparison.OrdinalIgnoreCase)
                   || current.Contains(TrashFolderName, StringComparison.OrdinalIgnoreCase))
               && Directory.Exists(current) && !Directory.EnumerateFileSystemEntries(current).Any())
        {
            Directory.Delete(current);
            current = Path.GetDirectoryName(current)!;
        }
    }
}
