using Jot.App.Support.Constants;
using Jot.Plugins;
using Jot.Services.Support;
using Jot.Services.Projects.Implementations;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>
    /// Moves folders and files into the folder <paramref name="target"/> is (or, for a file, the folder it is in). A null
    /// target is the project itself. Whatever is there already is left alone. What can't be moved is named with the
    /// reason; the rest still go.
    /// </summary>
    /// <returns>What was moved, as it now is in the list.</returns>
    public async Task<IReadOnlyList<FolderNode>> MoveNodesAsync(IReadOnlyList<FolderNode> sources, FolderNode? target)
    {
        var targetFolder = target is null ? string.Empty : FolderOf(target);
        var separator = Path.DirectorySeparatorChar;
        bool Inside(string path, string folder) =>
            path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + separator, StringComparison.OrdinalIgnoreCase);

        var moving = sources
            .Where(x => !x.IsPlaceholder && !string.Equals(Path.GetDirectoryName(x.RelativePath) ?? string.Empty, targetFolder, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (moving.Count == 0)
            return [];

        // What is open is written first: to its old place if it is being moved, so the edits come along, and because the tree is read again afterwards.
        if (!await TrySaveAsync(force: false))
            return [];

        var moves = new List<MovedItem>();
        var problems = new List<string>();
        var said = new List<string>();
        foreach (var source in moving)
        {
            if (source.IsFolder && Inside(targetFolder, source.RelativePath))
            {
                problems.Add("A folder can't be moved into itself.");
                continue;
            }

            var veto = await plugins.NoteMovingAsync(new NoteMovingArgs(Project.Name, Project.Path, source.RelativePath, FullPathFor(source.RelativePath), targetFolder));
            var result = veto is null ? content.Move(Project.Path, source.RelativePath, targetFolder) : OperationResult.Refused(veto.Message);
            if (result.Succeeded)
            {
                moves.Add(new MovedItem(source.RelativePath, Path.Combine(targetFolder, source.FolderName)));
                if (result.Reason is not null)
                    said.Add(result.Reason);
            }
            else
                problems.Add(result.Reason ?? $"Jot couldn't move \"{source.Name}\".");
        }

        // One message: what couldn't be moved, and what was done to links.
        if (problems.Count > 0 || said.Count > 0)
            ShowToast(string.Join(" ", problems.Concat(said.Distinct())), good: problems.Count == 0);

        if (moves.Count == 0)
            return [];

        PageError = null;
        foreach (var (oldPath, newPath) in moves)
            plugins.NoteMoved(new NoteMovedArgs(Project.Name, Project.Path, newPath, FullPathFor(newPath), oldPath));

        // Show them where they are now, here and in any other tab on the project.
        FollowMoves(moves, targetFolder);
        await MainWindow.SendMessage(this, AppMessageConstants.ITEMS_MOVED, moves);

        var moved = moves.Select(x => FindNode(x.NewPath)).OfType<FolderNode>().ToList();

        // The open document stays the selected one if it was among them.
        if ((moved.FirstOrDefault(x => x.RelativePath.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase)) ?? moved.FirstOrDefault()) is { } first)
        {
            _selecting = true;
            SelectedNode = first;
            CurrentPath = FolderOf(first);
            _selecting = false;
        }

        return moved;
    }

    /// <summary>
    /// Shows files and folders where they have been moved to, by this page or another on the project. The same file stays
    /// open, under its new path, with anything typed and not yet saved. It is read again if its links were changed.
    /// </summary>
    /// <param name="moves">What has moved, from where to where.</param>
    /// <param name="alsoExpand">A folder to open in the list, such as the one they were moved into.</param>
    public void FollowMoves(IReadOnlyList<MovedItem> moves, string? alsoExpand = null)
    {
        string Remap(string path)
        {
            foreach (var (oldPath, newPath) in moves)
            {
                if (IsWithin(path, oldPath))
                    return newPath + path[oldPath.Length..];
            }

            return path;
        }

        if (DocumentPath is { } document)
        {
            IsFollowingRename = true;
            DocumentPath = Remap(document);
            IsFollowingRename = false;
        }

        if (_announcedNote is { } announced)
            _announcedNote = Remap(announced);

        RebuildTree(Remap, alsoExpand, keepEdits: true);
        if (IsRenderedView)
            RenderedText = ForDisplay(DocumentText);
    }

    /// <summary>
    /// Adds files dropped from outside Jot to the folder <paramref name="target"/> is (or, for a file, the folder it is in);
    /// a null target is the project itself. Files that can't be added are named with the reason; the rest still go in.
    /// </summary>
    public async Task ImportFilesAsync(IReadOnlyList<string> paths, FolderNode? target)
    {
        if (paths.Count == 0)
            return;

        // What is open is written first, because the tree is read again afterwards.
        if (!await TrySaveAsync(force: false))
            return;

        var targetFolder = target is null ? string.Empty : FolderOf(target);
        var added = new List<string>();
        var problems = new List<string>();

        // A note's pictures folder dragged in with the note comes along with it anyway, so it isn't refused as a folder.
        var notes = paths.Where(x => x.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase))
            .Select(x => Path.Combine(Path.GetDirectoryName(x) ?? string.Empty, Path.GetFileNameWithoutExtension(x) + ProjectContentService.AssetsFolderSuffix))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.Where(x => !notes.Contains(Path.TrimEndingDirectorySeparator(x))))
        {
            // Plugins are only asked about files Jot would take. The rest go on to be refused with the usual reason.
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            var veto = !Directory.Exists(path) && ProjectContentService.IsImportable(name)
                ? await plugins.NoteCreatingAsync(new NoteCreatingArgs(Project.Name, Project.Path, targetFolder, name, NoteSource.Imported))
                : null;
            if (veto is not null)
            {
                problems.Add(veto.Message);
                continue;
            }

            var result = content.Import(Project.Path, targetFolder, path);
            if (result.Succeeded && result.SavedPath is not null)
            {
                var relative = Path.GetRelativePath(Project.Path, result.SavedPath);
                added.Add(relative);
                plugins.NoteCreated(NoteArgsFor(relative));
            }
            else if (result.Reason is not null)
            {
                problems.Add(result.Reason);
            }
        }

        PageError = null;
        if (problems.Count > 0)
            ShowToast(string.Join(" ", problems));

        if (added.Count == 0)
            return;

        RebuildTree(alsoExpand: targetFolder);

        // A single file is opened so it can be seen at once; several are just shown in the list.
        if (added.Count == 1 && FindNode(added[0]) is { } node)
            SelectedNode = node;
    }
}
