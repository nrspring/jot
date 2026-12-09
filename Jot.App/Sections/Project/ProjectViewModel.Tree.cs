using CommunityToolkit.Mvvm.Input;
using Jot.Services.Projects.Implementations;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>Stars a file or folder, or takes its star away. What is starred is listed first in the folder it is in.</summary>
    public void ToggleStar(FolderNode node)
    {
        if (node.IsPlaceholder)
            return;

        var result = content.SetStarred(Project.Path, node.RelativePath, !node.IsStarred);
        if (!result.Succeeded)
        {
            ShowToast(result.Reason ?? "Jot couldn't save the star.");
            return;
        }

        // The tree is read again so the item moves to its new place in the list; what is open and selected stays so.
        RebuildTree();
        OnPropertyChanged(nameof(IsDocumentStarred));
    }

    /// <summary>The star button beside the open file's title.</summary>
    [RelayCommand]
    public void ToggleDocumentStar()
    {
        if (DocumentPath is { } path && FindNode(path, expand: false) is { } node)
            ToggleStar(node);
    }

    /// <summary>Whether the open file is starred.</summary>
    public bool IsDocumentStarred => DocumentPath is { } path && FindNode(path, expand: false)?.IsStarred == true;

    /// <summary>A star can be put on any file that is open.</summary>
    public bool CanStar => DocumentPath is not null;

    partial void OnSelectedNodeChanged(FolderNode? value)
    {
        if (_selecting || IsPickingSeveral || value is not { IsPlaceholder: false })
            return;

        // A folder shows the first file in it. It stays selected itself, so that new things are still made in it.
        var file = value.IsFile ? (Path: value.RelativePath, value.Name) : FirstFileIn(value.RelativePath);
        var opensAnotherFile = file is { } chosen && !chosen.Path.Equals(DocumentPath, StringComparison.OrdinalIgnoreCase);

        // Moving to another document saves this one first. If that fails, stay on it: the edits and the reason are on screen.
        if (opensAnotherFile)
        {
            var save = TrySaveAsync(force: false);
            if (!save.IsCompleted)
            {
                // Plugins are being asked about the save, which can take a moment. Stay here until they answer, then go on.
                RestoreSelection();
                _ = GoOnWhenSavedAsync(save, value.RelativePath);
                return;
            }

            if (!save.Result)
            {
                RestoreSelection();
                return;
            }
        }

        CurrentPath = FolderOf(value);
        if (value.IsFolder)
            plugins.FolderOpened(FolderArgsFor(value.RelativePath));

        if (opensAnotherFile)
        {
            // A message about something done earlier doesn't belong over the next document.
            PageError = null;
            OpenDocument(file!.Value.Path, file.Value.Name);
            AnnounceNoteOpened(file.Value.Path);
            recentNotes.Opened(Project.Path, file.Value.Path, file.Value.Name);
        }
    }

    /// <summary>The file listed first in a folder, not counting what is in the folders inside it. Null when there is none.</summary>
    private (string Path, string Name)? FirstFileIn(string folder) =>
        content.List(Project.Path, folder).Entries.FirstOrDefault(x => !x.IsFolder) is { } first
            ? (first.RelativePath, first.DisplayName)
            : null;

    /// <summary>Opens the file listed first at the top of the project, if there is one.</summary>
    public void OpenFirstFile()
    {
        if (FirstFileIn(string.Empty) is { } first)
            OpenFoundFile(first.Path);
    }

    /// <summary>Set by the view while items are being picked out of the list, so that picking one doesn't open it.</summary>
    public bool IsPickingSeveral { get; set; }

    /// <summary>Selects an item that was clicked on and shows it, even if it was already the selected one.</summary>
    public void ShowChosen(FolderNode node)
    {
        if (SelectedNode != node)
            SelectedNode = node;
        else
            OnSelectedNodeChanged(node);
    }

    /// <summary>Puts the selection back on the open document.</summary>
    private void RestoreSelection()
    {
        _selecting = true;
        SelectedNode = DocumentPath is null ? null : FindNode(DocumentPath, expand: false);
        _selecting = false;
    }

    /// <summary>Opens the file that was chosen while a save was waiting for plugins, if the save went through.</summary>
    private async Task GoOnWhenSavedAsync(ValueTask<bool> save, string relativePath)
    {
        if (await save && FindNode(relativePath, expand: false) is { } node)
            SelectedNode = node;
    }

    /// <summary>The folder a node is, or the folder a file is in.</summary>
    private static string FolderOf(FolderNode node) =>
        node.IsFolder ? node.RelativePath : Path.GetDirectoryName(node.RelativePath) ?? string.Empty;

    private void BuildTree()
    {
        var hasChildren = content.List(Project.Path, string.Empty).Entries.Count > 0;
        _root = new FolderNode(content, Project.Path, Project.Name, Path.GetFileName(Project.Path), string.Empty, true, hasChildren, reportError: message => ShowToast(message)) { IsExpanded = true };
        _selecting = true;
        // The page is already the project, so the tree starts at what is inside it. The root node stays as the hidden parent that holds them.
        _root.LoadChildren();
        Tree = _root.Children;
        SelectedNode = null;
        CurrentPath = string.Empty;
        _selecting = false;
        RefreshStart();
    }

    /// <summary>What to call a file that isn't in the loaded part of the tree: its file name, without the ".md" for a note.</summary>
    private static string FileLabel(string path) =>
        path.EndsWith(ProjectContentService.NoteExtension, StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);

    /// <summary>Reads everything again, for changes made outside Jot, and stays where it was if that is still there.</summary>
    [RelayCommand]
    public async Task Refresh()
    {
        if (!await TrySaveAsync(force: false))
            return;

        // An explicit refresh asks again about folders the user said "Not now" to.
        _skipped.Clear();
        _reviewDone = 0;
        ScanForNewFolders();
        RebuildTree();
    }

    /// <summary>
    /// Reads the tree again because something outside the user's own actions, a plugin, made or changed files. Unlike
    /// <see cref="Refresh"/> it doesn't save first (that would be a save the user didn't ask for), and it never throws
    /// away unsaved edits: if the open note has any, it stays as it is and the usual clash check deals with its file
    /// when the user saves. It doesn't look for folders without a settings file, which can open a question to answer.
    /// Call on the UI thread.
    /// </summary>
    public void RefreshAfterOutsideChange() => RebuildTree(keepEdits: true);

    /// <summary>Reads the tree again, keeping the same folders open, the same item selected and the same document open where they still exist.</summary>
    /// <param name="remap">Gives the new path of something that has been moved, so what was open or selected under its old path is found again.</param>
    /// <param name="alsoExpand">A folder to open as well, such as the one something was just moved into.</param>
    /// <param name="keepEdits">Leave the open document alone while it has unsaved edits, even if its file has changed or gone.</param>
    private void RebuildTree(Func<string, string>? remap = null, string? alsoExpand = null, bool keepEdits = false)
    {
        remap ??= static path => path;
        ForgetLinks();
        var selectedPath = SelectedNode is { IsPlaceholder: false } selected ? remap(selected.RelativePath) : string.Empty;
        var expanded = new List<string>();
        CollectExpanded(_root, expanded);
        expanded = expanded.Select(remap).ToList();
        if (!string.IsNullOrEmpty(alsoExpand))
        {
            // Every folder on the way down must be open for the moved item to show.
            var path = string.Empty;
            foreach (var segment in alsoExpand.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                path = path.Length == 0 ? segment : Path.Combine(path, segment);
                expanded.Add(path);
            }
        }

        BuildTree();
        foreach (var folder in expanded)
        {
            if (FindNode(folder) is { } node)
                node.IsExpanded = true;
        }

        if (selectedPath.Length > 0 && FindNode(selectedPath) is { } found)
        {
            _selecting = true;
            SelectedNode = found;
            CurrentPath = FolderOf(found);
            _selecting = false;
        }

        if (DocumentPath is null)
            return;

        var full = Path.Combine(Project.Path, DocumentPath);
        if (!File.Exists(full))
        {
            if (!(keepEdits && IsDirty))
                CloseDocument();

            return;
        }

        // Read the document again only if it changed meanwhile, or is a page whose place on disk changed (the browser view
        // reads it from there). Otherwise what is on screen stays as it is: the same sheet, the same pages, the same place.
        var name = FindNode(DocumentPath, expand: false)?.Name ?? FileLabel(DocumentPath);
        if (!(keepEdits && IsDirty)
            && (HasChangedOnDisk(full) || (IsHtml && !string.Equals(HtmlFilePath, full, StringComparison.OrdinalIgnoreCase))))
        {
            OpenDocument(DocumentPath, name);
            return;
        }

        DocumentTitle = name;
        UpdateDocumentLocation();
        RaiseViewState();
    }

    /// <summary>Counted up when Jot changes the tree without reading it afresh.</summary>
    private int _treeVersion;

    private bool _checking;

    /// <summary>Set by the view: true while the list is being dragged on or has its menu open, when it mustn't move.</summary>
    public Func<bool> IsListInUse { get; set; } = static () => false;

    /// <summary>True while the user is in the middle of something that the list shouldn't change under.</summary>
    private bool IsBusy => IsRenaming || IsRenamingNote || IsNewItemVisible || IsReviewVisible || IsDeleteVisible || IsListInUse();

    /// <summary>
    /// Brings the list up to date with what other programs have added, removed or renamed. Only the list changes: what is
    /// open, selected and scrolled to stays, and so does the document on the right. Unlike <see cref="Refresh"/> it writes
    /// nothing and asks nothing: folders made outside Jot are listed by their own names until the project is next opened
    /// or refreshed. The disk is read in the background. Call on the UI thread.
    /// </summary>
    public async Task CheckForOutsideChangesAsync()
    {
        if (_checking || _root is null || IsBusy)
            return;

        _checking = true;
        try
        {
            var root = _root;
            var version = _treeVersion;
            var projectPath = Project.Path;

            // Only the folders that have been read: the others are read when they are opened.
            var folders = new List<(FolderNode Node, string? Stamp)>();
            CollectLoaded(root, folders);

            var changed = await Task.Run(() =>
            {
                var found = new List<(FolderNode Node, string Stamp, IReadOnlyList<ProjectEntry> Entries)>();
                foreach (var (node, known) in folders)
                {
                    // A folder that has gone, or can't be read, is left to the listing of the folder it is in.
                    if (content.Stamp(projectPath, node.RelativePath) is not { } stamp || stamp == known)
                        continue;

                    var listing = content.List(projectPath, node.RelativePath);
                    if (listing.Error is null)
                        found.Add((node, stamp, listing.Entries));
                }

                return found;
            });

            // If the tree has been read again or added to meanwhile, or the user has started something, look again later.
            if (changed.Count > 0 && root == _root && version == _treeVersion && !IsBusy)
                ApplyOutsideChanges(changed);
        }
        finally
        {
            _checking = false;
        }
    }

    private void ApplyOutsideChanges(List<(FolderNode Node, string Stamp, IReadOnlyList<ProjectEntry> Entries)> changed)
    {
        ForgetLinks();
        var selected = SelectedNode;

        // The selected item and the folders it is in stay put, and the rest are reordered round them.
        var still = new HashSet<FolderNode>();
        if (selected is not null)
        {
            var path = string.Empty;
            foreach (var segment in selected.RelativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                path = path.Length == 0 ? segment : Path.Combine(path, segment);
                if (FindNode(path, expand: false) is { } step)
                    still.Add(step);
            }
        }

        _selecting = true;
        try
        {
            foreach (var (node, stamp, entries) in changed)
            {
                node.Merge(entries, still.Contains);
                node.Stamp = stamp;
            }

            if (selected is not null)
                SelectedNode = FindNode(selected.RelativePath, expand: false) == selected ? selected : null;

            // New things are made in the selected folder, which may have gone.
            while (CurrentPath.Length > 0 && FindNode(CurrentPath, expand: false) is null)
                CurrentPath = Path.GetDirectoryName(CurrentPath) ?? string.Empty;
        }
        finally
        {
            _selecting = false;
        }

        UpdateDocumentLocation();
        OnPropertyChanged(nameof(IsDocumentStarred));
    }

    private static void CollectLoaded(FolderNode folder, List<(FolderNode, string?)> found)
    {
        found.Add((folder, folder.Stamp));
        foreach (var child in folder.Children.Where(x => x.IsFolder && x.IsLoaded))
            CollectLoaded(child, found);
    }

    private static void CollectExpanded(FolderNode node, List<string> found)
    {
        foreach (var child in node.Children.Where(x => x.IsFolder && x.IsExpanded && !x.IsPlaceholder))
        {
            found.Add(child.RelativePath);
            CollectExpanded(child, found);
        }
    }

    /// <summary>Finds a folder or file in the tree by opening each folder on the way down to it. Null if it isn't there.</summary>
    private FolderNode? FindNode(string relativePath, bool expand = true)
    {
        var node = _root;
        foreach (var segment in relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (expand)
                node.IsExpanded = true;

            node = node.Children.FirstOrDefault(x => !x.IsPlaceholder && x.FolderName.Equals(segment, StringComparison.OrdinalIgnoreCase));
            if (node is null)
                return null;
        }

        return node;
    }
}
