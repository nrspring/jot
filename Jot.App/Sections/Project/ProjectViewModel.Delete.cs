using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Jot.App.Support.Constants;
using Jot.Services.Plugins.Models;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>What the confirmation is about, relative to the project folder. Empty when nothing is being asked.</summary>
    private IReadOnlyList<string> _deletePaths = [];

    /// <summary>True while the user is being asked whether to delete something.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHtmlVisible))]
    private bool isDeleteVisible;

    /// <summary>"Delete this note?", "Delete this file?", "Delete this folder?" or "Delete these 3 items?".</summary>
    [ObservableProperty]
    private string deleteTitle = string.Empty;

    /// <summary>What the list calls what is to be deleted, one to a line.</summary>
    [ObservableProperty]
    private string deleteName = string.Empty;

    /// <summary>Where it is on disk, from the project folder. Empty for several, whose lines say where each is.</summary>
    [ObservableProperty]
    private string deleteLocation = string.Empty;

    /// <summary>What goes with it.</summary>
    [ObservableProperty]
    private string deleteContents = string.Empty;

    /// <summary>Whether it can be got back.</summary>
    [ObservableProperty]
    private string deleteFate = string.Empty;

    [ObservableProperty]
    private string deleteButtonText = string.Empty;

    private bool _deleteToRecycleBin;

    /// <summary>How many of several items the question names before it just counts the rest.</summary>
    private const int DeleteNamesShown = 8;

    /// <summary>
    /// Asks the user whether to delete files and folders of the list. Nothing is touched until they say so. If any one of
    /// them can't be deleted, its reason is given and nothing is asked.
    /// </summary>
    public void AskToDelete(IReadOnlyList<FolderNode> nodes)
    {
        var doomed = new List<(FolderNode Node, DeletePreview Preview)>();
        foreach (var node in nodes.Where(x => !x.IsPlaceholder))
        {
            // A running plugin's files are locked, so the folder would only be half deleted.
            if (node.IsFolder && PluginInUseWithin(node.RelativePath) is { } plugin)
            {
                ShowToast($"{(nodes.Count == 1 ? "This folder" : $"\"{node.Name}\"")} holds the plugin \"{plugin.Name}\", which Jot is using. Remove it in Administration first.");
                return;
            }

            var preview = content.PreviewDelete(Project.Path, node.RelativePath);
            if (preview.Problem is not null)
            {
                ShowToast(preview.Problem);
                return;
            }

            doomed.Add((node, preview));
        }

        if (doomed.Count == 0)
            return;

        _deletePaths = doomed.Select(x => x.Node.RelativePath).ToList();
        _deleteToRecycleBin = doomed.All(x => x.Preview.ToRecycleBin);
        if (doomed is [var (only, about)])
            DescribeDeletingOne(only, about);
        else
            DescribeDeletingSeveral(doomed);

        IsDeleteVisible = true;
    }

    private void DescribeDeletingOne(FolderNode node, DeletePreview preview)
    {
        var kind = KindOf(node, preview);
        DeleteTitle = $"Delete this {kind}?";
        DeleteName = node.Name;
        DeleteLocation = node.RelativePath.Replace('\\', '/');
        DeleteContents = DescribeContents(preview);
        DeleteFate = preview.ToRecycleBin
            ? "It goes to the Recycle Bin, so you can get it back from there."
            : "It is deleted for good. This can't be undone.";
        DeleteButtonText = $"Delete {kind}";
    }

    private void DescribeDeletingSeveral(IReadOnlyList<(FolderNode Node, DeletePreview Preview)> doomed)
    {
        // "3 notes" when they are all one kind, "3 items" when they aren't.
        var kinds = doomed.Select(x => KindOf(x.Node, x.Preview)).Distinct().ToList();
        var what = $"{doomed.Count} {(kinds.Count == 1 ? kinds[0] : "item")}s";

        var lines = doomed.Take(DeleteNamesShown)
            .Select(x => Path.GetDirectoryName(x.Node.RelativePath) is { Length: > 0 } folder ? $"{x.Node.Name}  (in {folder.Replace('\\', '/')})" : x.Node.Name)
            .ToList();
        if (doomed.Count > DeleteNamesShown)
            lines.Add($"and {doomed.Count - DeleteNamesShown} more");

        var previews = doomed.Select(x => x.Preview).ToList();
        var forGood = previews.Count(x => !x.ToRecycleBin);

        DeleteTitle = $"Delete these {what}?";
        DeleteName = string.Join(Environment.NewLine, lines);
        DeleteLocation = string.Empty;
        DeleteContents = DescribeContents(previews);
        DeleteFate = forGood == 0 ? "They go to the Recycle Bin, so you can get them back from there."
            : forGood == previews.Count ? "They are deleted for good. This can't be undone."
            : $"{forGood} of them can't go to the Recycle Bin and will be deleted for good.";
        DeleteButtonText = $"Delete {what}";
    }

    private static string KindOf(FolderNode node, DeletePreview preview) =>
        preview.IsFolder ? "folder"
        : node.RelativePath.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase) ? "note"
        : "file";

    /// <summary>What goes with several things: what is in the folders among them, and the pictures of the notes.</summary>
    private static string DescribeContents(IReadOnlyList<DeletePreview> previews)
    {
        var folders = previews.Where(x => x.IsFolder).ToList();
        var inFolders = new DeletePreview(null, true, folders.Sum(x => x.Files), folders.Sum(x => x.Folders), Pictures: folders.Sum(x => x.Pictures));
        var withPictures = previews.Where(x => !x.IsFolder && x.AssetsFolder is not null).ToList();
        var pictures = withPictures.Sum(x => x.Pictures);

        var sentences = new List<string>();
        if (inFolders.Files + inFolders.Folders + inFolders.Pictures > 0)
            sentences.Add(DescribeContents(inFolders, folders.Count == 1 ? "in the folder" : "in the folders"));
        if (withPictures is [var one])
            sentences.Add($"The pictures folder {one.AssetsFolder} is deleted with its note.");
        else if (withPictures.Count > 1)
            sentences.Add($"The notes' pictures folders ({pictures} {(pictures == 1 ? "file" : "files")} in all) are deleted with them.");

        return string.Join(" ", sentences);
    }

    private static string DescribeContents(DeletePreview preview, string inside = "in it")
    {
        static string Count(int number, string what) => $"{number} {what}{(number == 1 ? "" : "s")}";

        if (!preview.IsFolder)
        {
            return preview.AssetsFolder is null
                ? string.Empty
                : $"Its pictures folder, {preview.AssetsFolder} ({Count(preview.Pictures, "file")}), is deleted with it.";
        }

        var parts = new List<string>();
        if (preview.Files > 0)
            parts.Add(Count(preview.Files, "file"));
        if (preview.Folders > 0)
            parts.Add(Count(preview.Folders, "folder"));
        if (preview.Pictures > 0)
            parts.Add($"{Count(preview.Pictures, "picture")} belonging to notes");

        var list = parts.Count switch
        {
            0 => null,
            1 => parts[0],
            _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}",
        };

        return list is null ? "There are no files in it." : $"Everything {inside} is deleted too: {list}.";
    }

    [RelayCommand]
    public void CancelDelete()
    {
        IsDeleteVisible = false;
        _deletePaths = [];
    }

    /// <summary>The user said yes. The tabs do the deleting, since another tab on this project may have a file open.</summary>
    [RelayCommand]
    public Task ConfirmDelete()
    {
        var paths = _deletePaths;
        if (paths.Count == 0)
            return Task.CompletedTask;

        CancelDelete();
        return MainWindow.SendMessage(this, AppMessageConstants.DELETE_ITEMS, paths);
    }

    /// <summary>
    /// Gets ready for files and folders to be deleted or renamed. If the open document is among them, what was typed is
    /// saved and nothing more is saved until <see cref="ReleaseSaving"/>, so nothing is written to a path that is going.
    /// </summary>
    /// <returns>True if saving is now held, which <see cref="FinishDelete"/> or <see cref="FinishFolderRename"/> must be told.</returns>
    public async Task<bool> HoldSavingAsync(IReadOnlyList<string> relativePaths)
    {
        if (DocumentPath is not { } open || !relativePaths.Any(x => IsWithin(open, x)))
            return false;

        // If it can't be saved the change goes ahead: a delete wasn't wanted anyway, and a rename keeps what was typed.
        await TrySaveAsync(force: false);
        _autosave?.Stop();
        await _saveLock.WaitAsync();
        return true;
    }

    private void ReleaseSaving()
    {
        _saveLock.Release();
        if (IsDirty && IsEditing)
            RestartAutosave();
    }

    /// <summary>Deletes, and says how it went. Every page on the project must have been held first.</summary>
    public void Delete(IReadOnlyList<string> relativePaths)
    {
        var problems = new List<string>();
        var deleted = new List<string>();
        foreach (var path in relativePaths)
        {
            var result = content.Delete(Project.Path, path);
            if (result.Succeeded)
                deleted.Add(path);

            // A delete that worked can still have something to say.
            if (!result.Succeeded || result.Reason is not null)
                problems.Add(result.Reason ?? $"Jot couldn't delete \"{Path.GetFileName(path)}\".");
        }

        if (problems.Count > 0)
        {
            ShowToast(string.Join(" ", problems));
        }
        else
        {
            var what = deleted.Count == 1 ? $"\"{Path.GetFileName(deleted[0])}\"" : $"{deleted.Count} items";
            ShowToast(_deleteToRecycleBin ? $"Moved {what} to the Recycle Bin." : $"Deleted {what}.", good: true);
        }

        if (deleted.Count > 0)
            PageError = null;
    }

    /// <summary>
    /// After a delete, whether or not it worked: closes the open document if its file has gone, lets saving carry on
    /// otherwise, and reads the list again.
    /// </summary>
    public void FinishDelete(IReadOnlyList<string> relativePaths, bool held)
    {
        // Closed before saving is let go, so nothing still waiting to save writes the file back.
        if (DocumentPath is { } open && relativePaths.Any(x => IsWithin(open, x)) && !File.Exists(FullPathFor(open)))
            CloseDocument();

        if (held)
            ReleaseSaving();

        RebuildTree(keepEdits: true);
    }

    /// <summary>A plugin Jot is using whose files are in this folder of the project, or null when there is none.</summary>
    private PluginInfo? PluginInUseWithin(string relativePath) =>
        pluginCatalog.Plugins.FirstOrDefault(x => x.Status is PluginStatus.Loaded or PluginStatus.Failed
            && IsWithin(x.FolderPath, FullPathFor(relativePath)));

    /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or is inside it.</summary>
    private static bool IsWithin(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
