using System.Text.Json;
using System.Text.Json.Nodes;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
    public OperationResult RenameNote(string projectPath, string relativePath, string newTitle)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path)
            || string.Equals(path, root, StringComparison.OrdinalIgnoreCase)
            || !path.EndsWith(NoteExtension, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Refused("That is not a note of this project.");

        newTitle = (newTitle ?? string.Empty).Trim();
        if (newTitle.Length == 0)
            return OperationResult.Refused("Give the note a title.");

        if (newTitle.Contains('\n') || newTitle.Contains('\r'))
            return OperationResult.Refused("A title is one line.");

        if (newTitle.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the title to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        if (!File.Exists(path))
            return OperationResult.Refused("This note no longer exists. Refresh to see what is there now.");

        var oldTitle = ReadNoteHeading(new FileInfo(path));
        var read = ReadFile(projectPath, relativePath);
        if (read.Text is null)
            return OperationResult.Refused(read.Error ?? "Jot couldn't read this note.");

        var written = WriteFile(projectPath, relativePath, NoteTitles.WithTitle(read.Text, newTitle), read.LastWriteUtc);
        if (!written.Succeeded)
            return OperationResult.Refused(written.Reason ?? "Jot couldn't rename the note.");

        // A note with no heading was shown by its file name, which still works as a link, so only a heading's title is followed.
        if (oldTitle is null || oldTitle.Equals(newTitle, StringComparison.CurrentCultureIgnoreCase))
            return OperationResult.Success();

        return UpdateLinks(projectPath, root, path, oldTitle, newTitle);
    }

    /// <summary>Points links to a renamed note at its new title, in every note of the project, and says what was done.</summary>
    private OperationResult UpdateLinks(string projectPath, string root, string renamed, string oldTitle, string newTitle)
    {
        if (NotesOf(root) is not { } notes)
            return OperationResult.Success();

        // Another note with the old title means a link to it could have meant either: leave them for the user.
        if (notes.Any(x => !string.Equals(x, renamed, StringComparison.OrdinalIgnoreCase)
                           && ReadNoteTitle(new FileInfo(x)).Equals(oldTitle, StringComparison.CurrentCultureIgnoreCase)))
            return OperationResult.Success($"Another note is also called \"{oldTitle}\", so links to that title were left as they are.");

        var updated = 0;
        var failed = 0;
        foreach (var note in notes)
        {
            var relative = Path.GetRelativePath(root, note);
            var text = ReadFile(projectPath, relative);
            if (text.Text is null || !text.Text.Contains("[[", StringComparison.Ordinal))
                continue;

            var changed = NoteTitles.RenameLinks(text.Text.Replace("\r\n", "\n"), oldTitle, newTitle, out var count);
            if (count == 0)
                continue;

            if (WriteFile(projectPath, relative, changed, text.LastWriteUtc).Succeeded)
            {
                // A note linking to itself is changed too, but it is the one being renamed, so it isn't "another note".
                if (!string.Equals(note, renamed, StringComparison.OrdinalIgnoreCase))
                    updated++;
            }
            else
                failed++;
        }

        var said = updated switch { 0 => null, 1 => "Updated the links in 1 other note.", _ => $"Updated the links in {updated} notes." };
        if (failed > 0)
            said = (said is null ? string.Empty : said + " ") + $"Jot couldn't update links in {failed} note{(failed == 1 ? "" : "s")}.";

        return OperationResult.Success(said);
    }

    /// <summary>Every note of a project, or null when its folders can't be read.</summary>
    internal static List<string>? NotesOf(string root)
    {
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            return Directory.EnumerateFiles(root, "*" + NoteExtension, options)
                .Where(x => !Path.GetRelativePath(root, x).Split(Path.DirectorySeparatorChar).Any(s => s.StartsWith('.')))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public OperationResult RenameFolder(string projectPath, string relativePath, string newName)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var path) || string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Refused("That folder is not part of this project.");

        var folder = new DirectoryInfo(path);
        if (!folder.Exists)
            return OperationResult.Refused("That folder no longer exists. Refresh and try again.");

        if (IsLinkElsewhere(folder))
            return OperationResult.Refused($"\"{folder.Name}\" is a link to somewhere else, so it can't be renamed.");

        newName = (newName ?? string.Empty).Trim();
        if (newName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var folderName = ProjectNaming.Normalize(newName);
        if (ProjectNaming.GetFolderProblem(folderName) is { } problem)
            return OperationResult.Refused(problem);

        // The path as it is on disk, whatever case it was asked for in.
        var parent = folder.Parent!;
        var current = parent.EnumerateDirectories().FirstOrDefault(x => x.Name.Equals(folder.Name, StringComparison.OrdinalIgnoreCase))?.Name ?? folder.Name;
        var from = Path.Combine(parent.FullName, current);
        var to = Path.Combine(parent.FullName, folderName);
        var moves = !string.Equals(current, folderName, StringComparison.Ordinal);
        if (!string.Equals(current, folderName, StringComparison.OrdinalIgnoreCase) && (Directory.Exists(to) || File.Exists(to)))
            return OperationResult.Refused($"There is already something named \"{folderName}\" here.");

        // Where every link leads is worked out first, so those the rename would break can be put right after it.
        var links = MovedLinks.Before(this, projectPath, root);
        var moved = false;
        try
        {
            // Read before anything moves: a settings file that can't be read is not written over.
            var settingsPath = Path.Combine(from, FolderSettingsFileName);
            var settings = new JsonObject();
            if (File.Exists(settingsPath))
            {
                try
                {
                    settings = JsonNode.Parse(ReadShared(settingsPath)) as JsonObject
                        ?? throw new JsonException("The settings file isn't a JSON object.");
                }
                catch (JsonException)
                {
                    return OperationResult.Refused("The folder's settings file can't be read, so Jot hasn't renamed the folder.");
                }
            }

            if (moves)
            {
                var renamed = FolderRename.Move(from, to, "this folder");
                if (!renamed.Succeeded)
                    return renamed;

                moved = true;
            }

            // What was typed is the folder's title, whatever its name on disk had to become.
            settings[nameof(FolderSettings.Name)] = newName;
            settingsPath = Path.Combine(to, FolderSettingsFileName);
            var temp = settingsPath + ".jot-tmp";
            try
            {
                File.WriteAllText(temp, settings.ToJsonString(JsonOptions));
                Replace(temp, settingsPath);
            }
            finally
            {
                TryDelete(temp);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // All or nothing: a folder with its old title under a new name would be neither.
            if (moved)
            {
                try
                {
                    FolderRename.Move(to, from, "this folder");
                }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                {
                    MoveStars(root, Path.GetRelativePath(root, from), Path.GetRelativePath(root, to));
                    var relinked = links.After((from, to));
                    return OperationResult.Success($"The folder is now \"{folderName}\", but Jot couldn't save its title: {ex.Message} {relinked}".TrimEnd());
                }
            }

            return OperationResult.Refused(IsInUse(ex, isFolder: true)
                ? $"Jot couldn't rename \"{current}\": something in it is open in another program. Close it there and try again."
                : $"Jot couldn't rename \"{current}\": {ex.Message}");
        }

        // Stars are kept by path, so those of the folder and of everything in it are moved to the new one.
        if (moves)
            MoveStars(root, Path.GetRelativePath(root, from), Path.GetRelativePath(root, to));

        // A new title can break a link too, even with the folder where it was.
        return OperationResult.Success(links.After((from, to)));
    }

    public OperationResult Move(string projectPath, string relativePath, string targetFolderRelativePath)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var source)
            || string.Equals(source, root, StringComparison.OrdinalIgnoreCase)
            || !TryResolve(projectPath, targetFolderRelativePath, out _, out var targetFolder))
            return OperationResult.Refused("That is not part of this project.");

        var isFolder = Directory.Exists(source);
        if (!isFolder && !File.Exists(source))
            return OperationResult.Refused("That no longer exists. Refresh and try again.");

        if (!Directory.Exists(targetFolder))
            return OperationResult.Refused("The folder you are moving it to no longer exists. Refresh and try again.");

        FileSystemInfo item = isFolder ? new DirectoryInfo(source) : new FileInfo(source);
        var currentFolder = Path.GetDirectoryName(source)!;
        if (IsLink(item) || IsSettingsFile(item, string.Equals(currentFolder, root, StringComparison.OrdinalIgnoreCase)))
            return OperationResult.Refused($"\"{item.Name}\" can't be moved.");

        if (string.Equals(currentFolder, targetFolder, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Success();

        if (isFolder && (string.Equals(targetFolder, source, StringComparison.OrdinalIgnoreCase)
                         || targetFolder.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            return OperationResult.Refused("A folder can't be moved into itself.");

        var destination = Path.Combine(targetFolder, item.Name);
        if (Directory.Exists(destination) || File.Exists(destination))
            return OperationResult.Refused($"There is already something named \"{item.Name}\" in that folder.");

        // A note's pictures go with it, or its links would lead nowhere.
        string? assetsFrom = null, assetsTo = null;
        if (!isFolder && item.Extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase))
        {
            var assetsName = Path.GetFileNameWithoutExtension(item.Name) + AssetsFolderSuffix;
            var from = Path.Combine(currentFolder, assetsName);
            if (Directory.Exists(from))
            {
                var to = Path.Combine(targetFolder, assetsName);
                if (Directory.Exists(to) || File.Exists(to))
                    return OperationResult.Refused($"There is already something named \"{assetsName}\" in that folder, where this note's pictures would go.");

                assetsFrom = from;
                assetsTo = to;
            }
        }

        var links = MovedLinks.Before(this, projectPath, root);
        try
        {
            if (isFolder)
                Directory.Move(source, destination);
            else
                File.Move(source, destination);

            if (assetsFrom is not null && assetsTo is not null)
            {
                try
                {
                    Directory.Move(assetsFrom, assetsTo);
                }
                catch
                {
                    // Put the note back, so it and its pictures stay together.
                    File.Move(destination, source);
                    throw;
                }
            }

            // A star goes with what was starred. If it can't be moved the move still stands, and the star is lost, which is harmless.
            MoveStars(root, Path.GetRelativePath(root, source), Path.GetRelativePath(root, destination));
            return OperationResult.Success(assetsFrom is not null && assetsTo is not null
                ? links.After((source, destination), (assetsFrom, assetsTo))
                : links.After((source, destination)));
        }
        catch (Exception ex) when (IsInUse(ex, isFolder))
        {
            return OperationResult.Refused(isFolder
                ? $"Jot couldn't move \"{item.Name}\": something in it is open in another program. Close it there and try again."
                : $"\"{item.Name}\" is open in another program, so it can't be moved. Close it there and try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't move \"{item.Name}\": {ex.Message}");
        }
    }

    public OperationResult RenameFile(string projectPath, string relativePath, string newName)
    {
        if (!TryResolve(projectPath, relativePath, out var root, out var source) || string.Equals(source, root, StringComparison.OrdinalIgnoreCase))
            return OperationResult.Refused("That is not part of this project.");

        if (Directory.Exists(source))
            return OperationResult.Refused("That is a folder. Rename a folder with Rename on its menu.");

        var file = new FileInfo(source);
        if (!file.Exists)
            return OperationResult.Refused("That file no longer exists. Refresh and try again.");

        var folder = Path.GetDirectoryName(source)!;
        if (IsLink(file) || IsSettingsFile(file, string.Equals(folder, root, StringComparison.OrdinalIgnoreCase)))
            return OperationResult.Refused($"\"{file.Name}\" can't be renamed.");

        newName = (newName ?? string.Empty).Trim();
        if (newName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        // The file keeps its ending, which says what kind of file it is. One typed on the end is the same one.
        var extension = file.Extension;
        var typed = extension.Length > 0 && newName.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? newName[..^extension.Length] : newName;
        var baseName = ProjectNaming.Normalize(typed);
        if (ProjectNaming.GetProblem(baseName) is { } problem)
            return OperationResult.Refused(problem);

        var oldBase = Path.GetFileNameWithoutExtension(file.Name);
        var destination = Path.Combine(folder, baseName + extension);
        if (string.Equals(file.Name, baseName + extension, StringComparison.Ordinal))
            return OperationResult.Success();

        var caseOnly = string.Equals(file.Name, baseName + extension, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && (Directory.Exists(destination) || File.Exists(destination)))
            return OperationResult.Refused($"There is already something named \"{baseName + extension}\" here.");

        // A note's pictures go with it, or its links would lead nowhere.
        string? assetsFrom = null, assetsTo = null;
        if (extension.Equals(NoteExtension, StringComparison.OrdinalIgnoreCase))
        {
            var from = Path.Combine(folder, oldBase + AssetsFolderSuffix);
            if (Directory.Exists(from))
            {
                var to = Path.Combine(folder, baseName + AssetsFolderSuffix);
                if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && (Directory.Exists(to) || File.Exists(to)))
                    return OperationResult.Refused($"There is already something named \"{baseName + AssetsFolderSuffix}\" here, where this note's pictures would go.");

                assetsFrom = from;
                assetsTo = to;
            }
        }

        var links = MovedLinks.Before(this, projectPath, root);
        try
        {
            MoveFileTo(source, destination, caseOnly);
            if (assetsFrom is not null && assetsTo is not null)
            {
                try
                {
                    MoveFolderTo(assetsFrom, assetsTo);
                }
                catch
                {
                    // Put the note back, so it and its pictures stay together.
                    MoveFileTo(destination, source, caseOnly);
                    throw;
                }
            }

            MoveStars(root, Path.GetRelativePath(root, source), Path.GetRelativePath(root, destination));
            return OperationResult.Success(assetsFrom is not null && assetsTo is not null
                ? links.After((source, destination), (assetsFrom, assetsTo))
                : links.After((source, destination)));
        }
        catch (Exception ex) when (IsInUse(ex, isFolder: false))
        {
            return OperationResult.Refused($"\"{file.Name}\" is open in another program, so it can't be renamed. Close it there and try again.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't rename \"{file.Name}\": {ex.Message}");
        }
    }

    /// <summary>Moves a file. "Plan.md" to "plan.md" is the same path to Windows, so a change of case only goes by way of a temporary name.</summary>
    private static void MoveFileTo(string from, string to, bool caseOnly)
    {
        if (!caseOnly)
        {
            File.Move(from, to);
            return;
        }

        var temp = $"{from}.jot-rename-{Guid.NewGuid():N}";
        File.Move(from, temp);
        File.Move(temp, to);
    }

    private static void MoveFolderTo(string from, string to)
    {
        var moved = FolderRename.Move(from, to, "this folder");
        if (!moved.Succeeded)
            throw new IOException(moved.Reason);
    }

    /// <summary>
    /// True when a file couldn't be moved because a program has it open: Windows reports a sharing or lock violation. For a
    /// folder, a file open inside it shows up as access being denied.
    /// </summary>
    private static bool IsInUse(Exception ex, bool isFolder)
    {
        const int accessDenied = 5, sharingViolation = 32, lockViolation = 33;
        var code = ex.HResult & 0xFFFF;
        return ex is IOException && (code is sharingViolation or lockViolation || (isFolder && code == accessDenied))
               || ex is UnauthorizedAccessException && isFolder;
    }
}
