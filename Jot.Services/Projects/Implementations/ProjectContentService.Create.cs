using Jot.Services.Notes;
using System.Text.Json;
using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

public partial class ProjectContentService
{
    public OperationResult CreateFolder(string projectPath, string parentRelativePath, string displayName)
    {
        if (!TryResolve(projectPath, parentRelativePath, out _, out var parent))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(parent))
            return OperationResult.Refused("The folder you are in no longer exists. Refresh and try again.");

        displayName = (displayName ?? string.Empty).Trim();
        if (displayName.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var folderName = ProjectNaming.Normalize(displayName);
        if (ProjectNaming.GetFolderProblem(folderName) is { } problem)
            return OperationResult.Refused(problem);

        var path = Path.Combine(parent, folderName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"There is already something named \"{folderName}\" here.");

        var created = false;
        try
        {
            Directory.CreateDirectory(path);
            created = true;
            WriteFolderSettings(path, displayName);
            return OperationResult.Success();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Don't leave a folder with no settings file behind.
            if (created)
                TryRemoveFolder(path);

            return OperationResult.Refused($"Jot couldn't create the folder: {ex.Message}");
        }
    }

    private static void WriteFolderSettings(string folder, string name) =>
        File.WriteAllText(Path.Combine(folder, FolderSettingsFileName),
            JsonSerializer.Serialize(new FolderSettings { Name = name }, JsonOptions));

    /// <summary>
    /// What a note's assets folder is named after the note: "plan.md" keeps its assets in "plan.assets". Such folders
    /// are the note's own, so they are left out of listings and of the review of folders made outside Jot.
    /// </summary>
    public const string AssetsFolderSuffix = ".assets";

    private const int MaxImageBytes = 20 * 1024 * 1024;

    public ImageSaveResult SaveImage(string projectPath, string documentRelativePath, byte[] picture, string? name = null)
    {
        if (!TryResolve(projectPath, documentRelativePath, out var root, out var documentPath) || string.Equals(documentPath, root, StringComparison.OrdinalIgnoreCase))
            return new ImageSaveResult(false, "That note is not part of this project.");

        if (picture is null || NoteInserts.PictureExtension(picture) is not { } extension)
            return new ImageSaveResult(false, "That isn't a picture Jot can save. It takes PNG, JPG, GIF, WebP and BMP.");

        if (picture.Length > MaxImageBytes)
            return new ImageSaveResult(false, $"That picture is too large to save ({picture.Length / 1024 / 1024:N0} MB). Jot saves pictures up to {MaxImageBytes / 1024 / 1024} MB.");

        try
        {
            var (assets, problem) = PrepareNoteAssetsFolder(documentPath);
            if (assets is null)
                return new ImageSaveResult(false, problem);

            var assetsName = Path.GetFileName(assets);

            // CreateNew, so two pastes in the same second can't overwrite each other.
            var stem = PictureStem(name) ?? $"image-{DateTime.Now:yyyyMMdd-HHmmss}";
            for (var attempt = 1; attempt <= 100; attempt++)
            {
                var file = attempt == 1 ? stem + extension : $"{stem}-{attempt}{extension}";

                // A name a picture in the trash had isn't used again: text that comes back would show the wrong picture.
                if (File.Exists(Path.Combine(root, PictureCleanup.TrashFolderName, Path.GetRelativePath(root, assets), file)))
                    continue;

                try
                {
                    using var stream = new FileStream(Path.Combine(assets, file), FileMode.CreateNew, FileAccess.Write);
                    stream.Write(picture);
                    return new ImageSaveResult(true, null, $"{Uri.EscapeDataString(assetsName)}/{Uri.EscapeDataString(file)}");
                }
                catch (IOException) when (File.Exists(Path.Combine(assets, file)))
                {
                    // Taken: try the next name.
                }
            }

            return new ImageSaveResult(false, "Jot couldn't find a free name for the picture.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ImageSaveResult(false, $"Jot couldn't save the picture: {ex.Message}");
        }
    }

    public FileCopyResult SaveAttachment(string projectPath, string documentRelativePath, string sourcePath)
    {
        if (!TryResolve(projectPath, documentRelativePath, out var root, out var documentPath)
            || string.Equals(documentPath, root, StringComparison.OrdinalIgnoreCase))
            return new FileCopyResult(false, "That note is not part of this project.");

        var source = new FileInfo(sourcePath);
        try
        {
            if (!source.Exists)
                return new FileCopyResult(false, $"\"{source.Name}\" isn't an available file.");

            if (source.Length > MaxMediaBytes)
                return new FileCopyResult(false, $"\"{source.Name}\" is too large to attach. The limit is {MaxMediaBytes / 1024 / 1024} MB.");

            var (assets, problem) = PrepareNoteAssetsFolder(documentPath);
            if (assets is null)
                return new FileCopyResult(false, problem);

            var trash = Path.Combine(root, PictureCleanup.TrashFolderName, Path.GetRelativePath(root, assets));
            return CopyWithoutReplacing(sourcePath, assets, makeFolder: false, reservedFolder: trash);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileCopyResult(false, $"Jot couldn't attach \"{source.Name}\": {ex.Message}");
        }
    }

    private static (string? Folder, string? Problem) PrepareNoteAssetsFolder(string documentPath)
    {
        var folder = Path.GetDirectoryName(documentPath);
        if (folder is null || !Directory.Exists(folder))
            return (null, "The note's folder no longer exists. Refresh and try again.");

        var assetsName = Path.GetFileNameWithoutExtension(documentPath) + AssetsFolderSuffix;
        var assets = new DirectoryInfo(Path.Combine(folder, assetsName));
        if (File.Exists(assets.FullName))
            return (null, $"There is a file named \"{assetsName}\" where the note's assets should go.");

        if (assets.LinkTarget is not null || (assets.Exists && IsLink(assets)))
            return (null, $"The \"{assetsName}\" folder is a link to somewhere else, so Jot won't save into it.");

        assets.Create();
        return (assets.FullName, null);
    }

    /// <summary>The name to save a picture under, from the name of the file it came from: letters, digits, "-" and "_" only. Null when that leaves nothing.</summary>
    private static string? PictureStem(string? name)
    {
        var stem = new string((Path.GetFileNameWithoutExtension(name) ?? string.Empty).Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '-').ToArray());
        stem = string.Join('-', stem.Split('-', StringSplitOptions.RemoveEmptyEntries));
        if (stem.Length > 60)
            stem = stem[..60].TrimEnd('-');

        // "image-" keeps clear of the names Windows reserves for devices, such as "con" and "nul".
        return stem.Length == 0 ? null : stem.Length <= 4 ? "image-" + stem : stem;
    }

    public OperationResult CreateNote(string projectPath, string parentRelativePath, string title)
    {
        if (!TryResolve(projectPath, parentRelativePath, out _, out var parent))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(parent))
            return OperationResult.Refused("The folder you are in no longer exists. Refresh and try again.");

        // "Plan.md" means the note called "Plan", not a note whose file would be "planmd.md".
        title = (title ?? string.Empty).Trim();
        if (title.EndsWith(NoteExtension, StringComparison.OrdinalIgnoreCase))
            title = title[..^NoteExtension.Length].TrimEnd();

        if (title.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the title to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var baseName = ProjectNaming.Normalize(title);
        if (ProjectNaming.GetProblem(baseName) is { } problem)
            return OperationResult.Refused(problem);

        var fileName = baseName + NoteExtension;
        var path = Path.Combine(parent, fileName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");

        try
        {
            // CreateNew fails rather than replacing a file that appeared since the check above.
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream);
            writer.Write($"# {title}{Environment.NewLine}{Environment.NewLine}");
            return OperationResult.Success();
        }
        catch (IOException) when (File.Exists(path))
        {
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't create the note: {ex.Message}");
        }
    }

    public OperationResult CreateFile(string projectPath, string parentRelativePath, string title, string extension, byte[] content)
    {
        if (!Plugins.Implementations.FileTypeCheck.IsUsableExtension(extension))
            return OperationResult.Refused($"\"{extension}\" can't be used as a file's ending.");

        if (!TryResolve(projectPath, parentRelativePath, out _, out var parent))
            return OperationResult.Refused("That folder is not part of this project.");

        if (!Directory.Exists(parent))
            return OperationResult.Refused("The folder you are in no longer exists. Refresh and try again.");

        // "Budget.xlsx" means the file called "Budget", not one whose name would be "budgetxlsx.xlsx".
        title = (title ?? string.Empty).Trim();
        if (title.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            title = title[..^extension.Length].TrimEnd();

        if (title.Length > ProjectNaming.MaxDisplayNameLength)
            return OperationResult.Refused($"Keep the name to {ProjectNaming.MaxDisplayNameLength} characters or fewer.");

        var baseName = ProjectNaming.Normalize(title);
        if (ProjectNaming.GetProblem(baseName) is { } problem)
            return OperationResult.Refused(problem);

        var fileName = baseName + extension.ToLowerInvariant();
        var path = Path.Combine(parent, fileName);
        if (Directory.Exists(path) || File.Exists(path))
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");

        // Written beside the file and moved, so a failure part-way never leaves a damaged file under the real name.
        var temp = Path.Combine(parent, "." + fileName + ".jot-tmp");
        try
        {
            File.WriteAllBytes(temp, content ?? []);
            File.Move(temp, path);
            return OperationResult.Success();
        }
        catch (IOException) when (File.Exists(path))
        {
            return OperationResult.Refused($"There is already something named \"{fileName}\" here.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return OperationResult.Refused($"Jot couldn't create the file: {ex.Message}");
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
