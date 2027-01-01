using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Jot.App.Support.Styles;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Jot.Services.Notes;
using Jot.Services.Projects.Implementations;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using ColorTextBlock.Avalonia;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.TextMate;
using TextMateSharp.Grammars;

namespace Jot.App.Sections.Project;

public partial class ProjectView : UserControl
{
    private INotifyPropertyChanged? _subscribed;
    private ProjectViewModel? _viewModel;

    // Colouring the Markdown costs a moment to set up, so it is done the first time the editor is shown.
    private RegistryOptions? _registry;
    private TextMate.Installation? _textMate;

    /// <summary>True while the editor and the view model are being brought into line, so it isn't taken as a keystroke.</summary>
    private bool _syncing;

    /// <summary>True while what was typed in the editor is being handed to the view model, which has no need to hand it back.</summary>
    private bool _typing;

    // The viewer redraws a note for more than a change of its text, so each piece is also styled as it appears.
    static ProjectView() => Control.LoadedEvent.AddClassHandler<CTextBlock>((block, _) =>
    {
        NoteInlines.ShowHidden(block);
        StyleTaskBox(block);
    });

    public ProjectView()
    {
        InitializeComponent();
        RenameBox.LostFocus += (_, _) =>
        {
            if (DataContext is ProjectViewModel vm)
                _ = vm.EndRename();
        };
        NoteRenameBox.LostFocus += (_, _) =>
        {
            if (DataContext is ProjectViewModel vm)
                _ = vm.EndNoteRename();
        };
        // Clicking blank space doesn't take focus from the box, so a click anywhere else also ends the rename.
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (DataContext is ProjectViewModel { IsRenaming: true } vm && !RenameBox.IsPointerOver)
                _ = vm.EndRename();

            if (DataContext is ProjectViewModel { IsRenamingNote: true } note && !NoteRenameBox.IsPointerOver)
                _ = note.EndNoteRename();
        }, RoutingStrategies.Tunnel);

        SetUpTreeDragging();
        SetUpShortcuts();
        NoteViewer.ContextRequested += OnNoteContextRequested;
        NoteViewer.Plugins.Plugins.Add(new NoteInlines());
        NoteViewer.PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == nameof(NoteViewer.Markdown))
                StyleTaskBoxesWhenDrawn(NoteViewer, _noteOpenedAtTop);
        };
        SetUpPageSelection();
        SetUpNoteSelection();
        DownloadButton.Click += OnDownloadClick;
        SetUpHtmlView();
        SetUpTablePicker();
        SetUpInserts();
        SetUpExport();
        SetUpZoom();

        EditorBox.Options.ConvertTabsToSpaces = true;
        EditorBox.Options.IndentationSize = 2;
        EditorBox.Options.EnableHyperlinks = false;
        EditorBox.Options.EnableEmailHyperlinks = false;
        // Pasting is looked at before the editor handles it, because a picture on the clipboard needs saving first.
        EditorBox.TextArea.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        EditorBox.TextArea.TextEntered += OnEditorTextEntered;
        EditorBox.TextChanged += (_, _) =>
        {
            if (_syncing || DataContext is not ProjectViewModel vm)
                return;

            // Reading the editor's text copies all of it, so it is read once: the view model is told, and isn't asked to tell back.
            _typing = true;
            try
            {
                vm.DocumentText = EditorBox.Text ?? string.Empty;
            }
            finally
            {
                _typing = false;
            }
        };
    }

    /// <summary>Copies the open picture or PDF into the Downloads folder.</summary>
    private async void OnDownloadClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null)
            return;

        // The system's own idea of Downloads, which can be moved from the default; the profile's folder if it can't say.
        string? folder = null;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is { } storage)
        {
            var known = await storage.TryGetWellKnownFolderAsync(Avalonia.Platform.Storage.WellKnownFolder.Downloads);
            folder = known?.TryGetLocalPath();
        }

        folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        _viewModel.SaveCopyTo(folder, "Downloads");
    }

    #region Dragging files and folders in the tree

    // A drag starts once the pointer has moved a little with the button down, so an ordinary click still selects.
    private const double DragThreshold = 6;
    private const double TreeDragScrollEdge = 36;
    private const double TreeDragScrollStep = 18;

    private PointerPressedEventArgs? _dragPress;
    private Point _dragOrigin;
    private FolderNode? _pressed;

    /// <summary>The items of this tree being dragged, only while they are. Otherwise what is dragged over comes from outside.</summary>
    private IReadOnlyList<FolderNode>? _dragged;

    /// <summary>True if what was pressed was already selected, so letting go without dragging chooses it alone.</summary>
    private bool _pressedWasSelected;
    private Control? _dropHighlight;
    private Point? _treeDragPoint;
    private readonly DispatcherTimer _treeDragScroll = new() { Interval = TimeSpan.FromMilliseconds(30) };

    private ContextMenu? _treeMenu;
    private long _lastDragOverTree = long.MinValue / 2;

    /// <summary>True while something is being done with the list, so it shouldn't be changed from underneath.</summary>
    private bool IsListInUse() =>
        _dragged is not null || _treeMenu?.IsOpen == true
        // Files dragged from outside report where they are over and over, and not always that they have gone.
        || Environment.TickCount64 - _lastDragOverTree < 1000;

    private void SetUpTreeDragging()
    {
        FileTree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
        FileTree.AddHandler(PointerMovedEvent, OnTreePointerMoved, RoutingStrategies.Tunnel);
        // Heard after the tree has done its selecting.
        FileTree.AddHandler(PointerPressedEvent, (_, _) => EndPicking(), RoutingStrategies.Bubble, handledEventsToo: true);
        FileTree.AddHandler(PointerReleasedEvent, OnTreePointerReleased, RoutingStrategies.Tunnel);
        FileListDropArea.AddHandler(DragDrop.DragEnterEvent, OnTreeDragOver);
        FileListDropArea.AddHandler(DragDrop.DragOverEvent, OnTreeDragOver);
        FileListDropArea.AddHandler(DragDrop.DragLeaveEvent, (_, _) => EndTreeDragOver());
        FileListDropArea.AddHandler(DragDrop.DropEvent, OnTreeDrop);
        FileTree.AddHandler(ScrollViewer.ScrollChangedEvent, OnTreeScrollChanged);
        _treeDragScroll.Tick += ScrollTreeWhileDragging;
        FileTree.ContextRequested += OnTreeContextRequested;
    }

    /// <summary>Right-clicking the formatted note offers to copy the text selected in it.</summary>
    private void OnNoteContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var copy = new MenuItem { Header = "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control) }.WithIcon(JotIcons.Copy);
        copy.Click += async (_, _) => await CopyNoteSelectionAsync();

        var all = new MenuItem { Header = "Select all", InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) }.WithIcon(JotIcons.SelectAll);
        all.Click += (_, _) => SelectAllInNote();

        var menu = new ContextMenu();
        TableInNote? clicked = null;

        // On a table, editing it comes first.
        if (TableAt(e.Source) is var (table, row, column))
        {
            clicked = MarkdownTable.FindAll((_viewModel?.DocumentText ?? string.Empty).ReplaceLineEndings("\n").Split('\n')).ElementAtOrDefault(table);

            var edit = new MenuItem { Header = "Edit table" }.WithIcon(JotIcons.Table);
            edit.Click += (_, _) => _ = EditTableFromPreviewAsync(table, row, column);
            menu.Items.Add(edit);
            menu.Items.Add(new Separator());
        }

        // On a picture in the note, copying the picture comes first.
        var pictures = PicturesAt(e.Source);
        for (var i = 0; i < pictures.Count; i++)
            menu.Items.Add(CopyImageItem(pictures[i], pictures.Count == 1 ? "Copy image" : $"Copy image {i + 1}"));

        menu.Items.Add(copy);
        menu.Items.Add(all);
        if (SearchItem(SelectedNoteText()) is { } search)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(search);
        }

        menu.Items.Add(new Separator());
        // Exporting is for notes: a table of a file has no note to export.
        if (_viewModel is not { ShowsTable: true })
        {
            foreach (var item in ExportItems(clicked))
                menu.Items.Add(item);
        }

        menu.Open(NoteViewer);
        e.Handled = true;
    }

    /// <summary>
    /// The new-file button. With plugins offering kinds of file in the open folder it opens a menu: a note, then each
    /// kind. With none it makes a note straight away.
    /// </summary>
    private void OnNewFileClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } vm)
            return;

        var choices = vm.NewFileChoices();
        if (choices.Count == 0 || sender is not Control button)
        {
            vm.ShowNewNote();
            return;
        }

        var flyout = new MenuFlyout();
        foreach (var choice in choices)
        {
            var item = new MenuItem { Header = choice.Label }.WithIcon(JotIcons.File);
            item.Click += (_, _) => vm.ShowNewFile(choice);
            flyout.Items.Add(item);
        }

        flyout.ShowAt(button);
    }

    /// <summary>
    /// The pictures at <paramref name="source"/>: the one on show in the picture view, or those in the paragraph of a note that
    /// was clicked (a note draws a picture as part of its line of text, so a paragraph is the nearest it can be told).
    /// </summary>
    private static List<Avalonia.Media.Imaging.Bitmap> PicturesAt(object? source)
    {
        var found = new List<Avalonia.Media.Imaging.Bitmap>();
        if ((source as Visual)?.FindAncestorOfType<Image>(includeSelf: true)?.Source is Avalonia.Media.Imaging.Bitmap shown)
            found.Add(shown);
        else if ((source as Visual)?.FindAncestorOfType<CTextBlock>(includeSelf: true) is { } block)
            CollectPictures(block.Content, found);

        return found;
    }

    private static void CollectPictures(IEnumerable<CInline>? inlines, List<Avalonia.Media.Imaging.Bitmap> found)
    {
        foreach (var inline in inlines ?? [])
        {
            if (inline is CImage { Image: Avalonia.Media.Imaging.Bitmap bitmap })
                found.Add(bitmap);
            else if (inline is CSpan span)
                CollectPictures(span.Content, found);
        }
    }

    /// <summary>True from when another document is opened until its text has been drawn: it is read from the top.</summary>
    private bool _noteOpenedAtTop;

    /// <summary>A newly opened note starts at the top, whatever the one before it was scrolled to.</summary>
    private void ShowNoteFromTop()
    {
        _noteOpenedAtTop = true;
        // For a note whose text is the same as the last one's, which isn't drawn again.
        Dispatcher.UIThread.Post(() =>
        {
            _noteOpenedAtTop = false;
            NoteViewer.UpdateLayout();
            NoteViewer.ScrollValue = default;
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Styles the boxes once the new text's controls are in place. The text is shorter until then, which pulls a view
    /// scrolled near the end back up, so where it was is put back: unless it is a new note, which starts at the top.
    /// </summary>
    private static void StyleTaskBoxesWhenDrawn(Markdown.Avalonia.MarkdownScrollViewer viewer, bool fromTop)
    {
        var at = fromTop ? default : viewer.ScrollValue;
        Dispatcher.UIThread.Post(() =>
        {
            viewer.UpdateLayout();
            StyleTaskBoxes(viewer);
            AddCodeCopyButtons(viewer);
            viewer.UpdateLayout();
            viewer.ScrollValue = at;
        }, DispatcherPriority.Loaded);
    }

    private static void StyleTaskBoxes(Visual viewer)
    {
        foreach (var block in viewer.GetVisualDescendants().OfType<CTextBlock>())
            StyleTaskBox(block);
    }

    /// <summary>A task's box is a link only so that it can be clicked: it is drawn bigger than the text and not underlined.</summary>
    private static void StyleTaskBox(CTextBlock block)
    {
        if (block.Content.FirstOrDefault() is CHyperlink { CommandParameter: { } target } box
            && target.StartsWith(NoteMarkdown.TaskLinkPrefix, StringComparison.Ordinal))
        {
            box.IsUnderline = false;
            box.FontSize = 18;
        }
    }

    /// <summary>A menu item that puts a picture on the clipboard.</summary>
    private MenuItem CopyImageItem(Avalonia.Media.Imaging.Bitmap bitmap, string header)
    {
        var item = new MenuItem { Header = header }.WithIcon(JotIcons.Picture);
        item.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetBitmapAsync(bitmap);
        };

        return item;
    }

    /// <summary>Right-clicking a file or folder in the list offers what can be done with it.</summary>
    private void OnTreeContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (ItemAt(e.Source) is not { DataContext: FolderNode { IsPlaceholder: false } node } item || _viewModel is null)
            return;

        var copy = new MenuItem { Header = "Copy full path" }.WithIcon(JotIcons.Copy);
        copy.Click += async (_, _) =>
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null || _viewModel is null)
                return;

            await clipboard.SetTextAsync(_viewModel.FullPathOf(node));
            _viewModel.ShowToast("Copied the full path.", good: true);
        };

        var menu = new ContextMenu();
        if (node.IsFile)
        {
            var newTab = new MenuItem { Header = "Open in new tab" }.WithIcon(JotIcons.OpenInNew);
            newTab.Click += (_, _) => _ = _viewModel?.OpenInNewTab(node);
            menu.Items.Add(newTab);

            var renameFile = new MenuItem { Header = "Rename file…" }.WithIcon(JotIcons.Pencil);
            renameFile.Click += (_, _) => _viewModel?.ShowRenameFile(node);
            menu.Items.Add(renameFile);

            var copyIntoFolder = new MenuItem { Header = "Copy into new folder" }.WithIcon(JotIcons.FolderPlus);
            copyIntoFolder.Click += (_, _) => _ = _viewModel?.CopyIntoNewFolderAsync(node);
            menu.Items.Add(copyIntoFolder);
        }
        else
        {
            var rename = new MenuItem { Header = "Rename…" }.WithIcon(JotIcons.Pencil);
            rename.Click += (_, _) => _viewModel?.ShowRenameFolder(node);
            menu.Items.Add(rename);

            var explore = new MenuItem
            {
                Header = OperatingSystem.IsWindows() ? "Open in File Explorer"
                    : OperatingSystem.IsMacOS() ? "Open in Finder"
                    : "Open in file manager"
            }.WithIcon(JotIcons.FolderOpen);
            explore.Click += (_, _) => _viewModel?.OpenFolder(node);
            menu.Items.Add(explore);
        }

        var star = new MenuItem { Header = node.IsStarred ? "Remove star" : "Star" }
            .WithIcon(node.IsStarred ? JotIcons.Star : JotIcons.StarOutline);
        star.Click += (_, _) => _viewModel?.ToggleStar(node);
        menu.Items.Add(star);
        menu.Items.Add(copy);
        menu.Items.Add(new Separator());
        // On one of several selected items, delete means all of them. The rest of the menu is about the one clicked.
        var doomed = IsOneOfSeveral(node) ? SelectedItemsToActOn() : [];
        if (doomed.Count < 2)
            doomed = [node];

        var delete = new MenuItem { Header = doomed.Count > 1 ? $"Delete {doomed.Count} items…" : "Delete…" }.WithIcon(JotIcons.Trash).AsDanger();
        delete.Click += (_, _) => _viewModel?.AskToDelete(doomed);
        menu.Items.Add(delete);
        _treeMenu = menu;
        menu.Open(item);
        e.Handled = true;
    }

    private static TreeViewItem? ItemAt(object? source) => (source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true);

    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragPress = null;
        var button = e.GetCurrentPoint(FileTree).Properties;
        var node = ItemAt(e.Source)?.DataContext as FolderNode is { IsPlaceholder: false } found ? found : null;

        // A right click only brings up the menu. Selecting a file or folder as well would open something here, which is not
        // what someone choosing "Open in new tab" wants. Nor does it undo the rest of several selected items.
        if (button.IsRightButtonPressed && node is not null)
        {
            e.Handled = true;
            return;
        }

        if (!button.IsLeftButtonPressed || node is null || (e.Source as Visual)?.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null)
            return;

        // Ctrl and Shift pick items out to be dragged together, without opening any of them.
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Shift)) != 0)
        {
            _pressedWasSelected = false;
            if (_viewModel is not null)
                _viewModel.IsPickingSeveral = true;
        }
        else
        {
            _pressedWasSelected = FileTree.SelectedItems.Contains(node);

            // Pressing one of several selected items must not drop the rest, or they couldn't be dragged.
            if (IsOneOfSeveral(node))
                e.Handled = true;
        }

        _dragPress = e;
        _pressed = node;
        _dragOrigin = e.GetPosition(FileTree);
    }

    private bool IsOneOfSeveral(FolderNode node) => FileTree.SelectedItems.Count > 1 && FileTree.SelectedItems.Contains(node);

    private void EndPicking()
    {
        if (_viewModel is not null)
            _viewModel.IsPickingSeveral = false;
    }

    /// <summary>A plain click on something already selected, with no drag, chooses it alone and shows it.</summary>
    private void OnTreePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragPress is null || !_pressedWasSelected || _pressed is not { } node || _viewModel is null)
        {
            _dragPress = null;
            return;
        }

        _dragPress = null;
        var several = IsOneOfSeveral(node);
        if (several)
        {
            _viewModel.IsPickingSeveral = true;
            FileTree.SelectedItems.Clear();
            FileTree.SelectedItems.Add(node);
            EndPicking();
        }

        // It may be selected without being open, having been picked with Ctrl or Shift.
        if (several || (node.IsFile && !node.RelativePath.Equals(_viewModel.DocumentPath, StringComparison.OrdinalIgnoreCase)))
            _viewModel.ShowChosen(node);
    }

    private async void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragPress is not { } press || _pressed is not { } node)
            return;

        if (!e.GetCurrentPoint(FileTree).Properties.IsLeftButtonPressed)
        {
            _dragPress = null;
            return;
        }

        var moved = e.GetPosition(FileTree) - _dragOrigin;
        if (Math.Abs(moved.X) < DragThreshold && Math.Abs(moved.Y) < DragThreshold)
            return;

        _dragPress = null;
        var items = ItemsToDrag(node);
        if (items.Count == 0)
            return;

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(string.Join(Environment.NewLine, items.Select(x => x.Name))));
        _dragged = items;
        try
        {
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move);
        }
        finally
        {
            _dragged = null;
            EndTreeDragOver();
        }
    }

    /// <summary>
    /// What a drag starting on <paramref name="node"/> takes: everything selected. Ctrl-clicking a selected item and
    /// dragging takes it out of the selection, which leaves nothing to drag.
    /// </summary>
    private List<FolderNode> ItemsToDrag(FolderNode node) => FileTree.SelectedItems.Contains(node) ? SelectedItemsToActOn() : [];

    /// <summary>The selected items. Something inside a selected folder goes with that folder, so it isn't listed again.</summary>
    private List<FolderNode> SelectedItemsToActOn()
    {
        var selected = FileTree.SelectedItems.OfType<FolderNode>().Where(x => !x.IsPlaceholder).ToList();
        return selected.Where(x => !selected.Any(folder => folder != x && folder.IsFolder && IsInside(x.RelativePath, folder.RelativePath))).ToList();
    }

    private static bool IsInside(string path, string folder) =>
        path.Equals(folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The folder a drop would land in: the folder under the pointer, the folder a file is in, or the project itself in
    /// the left margin or over blank space. Hit-test the position because scrolling can change the row under the pointer.
    /// </summary>
    private bool TryGetDropFolder(Point point, out FolderNode? folder, out TreeViewItem? container)
    {
        folder = null;
        container = null;

        if (FileListDropArea.InputHitTest(point) is not { } source)
            return false;

        var item = ItemAt(source);
        if (item?.DataContext is FolderNode { IsPlaceholder: false, IsFolder: false })
            item = item.FindAncestorOfType<TreeViewItem>();

        if (item is not null)
        {
            if (item.DataContext is not FolderNode { IsFolder: true, IsPlaceholder: false } found)
                return false;

            folder = found;
            container = item;
        }

        if (_dragged is not { } dragged)
            return true;

        var folderPath = folder?.RelativePath ?? string.Empty;
        if (dragged.Any(x => x.IsFolder && IsInside(folderPath, x.RelativePath)))
            return false;

        return dragged.Any(x => !string.Equals(Path.GetDirectoryName(x.RelativePath) ?? string.Empty, folderPath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The files being dragged in from outside Jot (from Explorer, say), as paths on this computer.</summary>
    internal static List<string> DraggedFilePaths(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? [])
            .Select(x => x.TryGetLocalPath())
            .OfType<string>()
            .ToList();

    private void OnTreeDragOver(object? sender, DragEventArgs e)
    {
        _lastDragOverTree = Environment.TickCount64;
        e.Handled = true;

        // One importable file is enough. Any others are dealt with when they are dropped.
        if (_dragged is null && !DraggedFilePaths(e).Any(ProjectContentService.IsImportable))
        {
            e.DragEffects = DragDropEffects.None;
            EndTreeDragOver();
            return;
        }

        var point = e.GetPosition(FileListDropArea);
        _treeDragPoint = point;
        // The edge can scroll even over a row that cannot take these items.
        _treeDragScroll.IsEnabled = TreeDragScrollDelta(point) != 0;
        var allowed = HighlightTreeDrop(point);
        e.DragEffects = allowed ? (_dragged is null ? DragDropEffects.Copy : DragDropEffects.Move) : DragDropEffects.None;
    }

    private double TreeDragScrollDelta(Point point)
    {
        var height = FileListDropArea.Bounds.Height;
        var edge = Math.Min(TreeDragScrollEdge, height / 2);
        if (point.Y < edge)
            return -TreeDragScrollStep;
        if (point.Y > height - edge)
            return TreeDragScrollStep;
        return 0;
    }

    private void ScrollTreeWhileDragging(object? sender, EventArgs e)
    {
        if (_treeDragPoint is not { } point || FileTree.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is not { } scroller)
            return;

        var offset = Math.Clamp(scroller.Offset.Y + TreeDragScrollDelta(point), 0, scroller.ScrollBarMaximum.Y);
        if (offset != scroller.Offset.Y)
        {
            _lastDragOverTree = Environment.TickCount64;
            scroller.Offset = new Vector(scroller.Offset.X, offset);
        }
    }

    private void OnTreeScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.Y != 0 && _treeDragPoint is { } point)
            HighlightTreeDrop(point);
    }

    private bool HighlightTreeDrop(Point point)
    {
        var allowed = TryGetDropFolder(point, out _, out var container);
        Control? highlight = allowed ? (Control?)container ?? RootDropMargin : null;
        if (!ReferenceEquals(highlight, _dropHighlight))
        {
            _dropHighlight?.Classes.Set("drop-target", false);
            _dropHighlight = highlight;
            _dropHighlight?.Classes.Set("drop-target", true);
        }

        return allowed;
    }

    private void OnTreeDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        var allowed = TryGetDropFolder(e.GetPosition(FileListDropArea), out var folder, out _);
        EndTreeDragOver();
        if (!allowed || _viewModel is not { } viewModel)
            return;

        if (_dragged is { } dragged)
        {
            // The move rebuilds the tree, so let the drag finish first.
            Dispatcher.UIThread.Post(() => _ = MoveAndSelectAsync(viewModel, dragged, folder), DispatcherPriority.Input);
            return;
        }

        var paths = DraggedFilePaths(e);
        if (paths.Count > 0)
            Dispatcher.UIThread.Post(() => _ = viewModel.ImportFilesAsync(paths, folder), DispatcherPriority.Input);
    }

    /// <summary>Moves what was dropped, and leaves all of it selected where it now is.</summary>
    private async Task MoveAndSelectAsync(ProjectViewModel viewModel, IReadOnlyList<FolderNode> items, FolderNode? folder)
    {
        var moved = await viewModel.MoveNodesAsync(items, folder);
        if (_viewModel != viewModel)
            return;

        foreach (var node in moved.Where(x => !FileTree.SelectedItems.Contains(x)))
            FileTree.SelectedItems.Add(node);
    }

    private void EndTreeDragOver()
    {
        _treeDragScroll.Stop();
        _treeDragPoint = null;
        _dropHighlight?.Classes.Set("drop-target", false);
        _dropHighlight = null;
    }

    #endregion

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribed is not null)
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;

        _subscribed = DataContext as INotifyPropertyChanged;
        if (_subscribed is not null)
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;

        if (_viewModel is not null)
        {
            _viewModel.EditorFocusRequested -= OnEditorFocusRequested;
            _viewModel.ShowWordsRequested -= OnShowWordsRequested;
            _viewModel.TableEditRequested -= OnTableEditRequested;
        }

        _viewModel = DataContext as ProjectViewModel;
        if (_viewModel is not null)
        {
            _viewModel.EditorFocusRequested += OnEditorFocusRequested;
            _viewModel.ShowWordsRequested += OnShowWordsRequested;
            _viewModel.TableEditRequested += OnTableEditRequested;
            _viewModel.IsListInUse = IsListInUse;

            // The viewer would open any link, including one to a program on this PC. Jot opens only web and mail links.
            if (NoteViewer.Engine is Markdown.Avalonia.Markdown engine)
                engine.HyperlinkCommand = _viewModel.OpenLinkCommand;
        }

        CloseOverlays();
        PushDocumentText();
        FocusOpenDialog();
    }

    /// <summary>Brings the editor's text in line with the document. A difference means the view model changed it (another document was opened), not the user.</summary>
    private void PushDocumentText()
    {
        // The change came from the editor itself, so there is nothing to bring in line.
        if (_typing)
            return;

        var text = _viewModel?.DocumentText ?? string.Empty;
        if (EditorBox.Text == text)
            return;

        // The note was changed from outside the editor, so a table open in the grid is no longer there to change. The grid on
        // a file's table is the one that changes the text, so it stays.
        if (!_fileTableOpen)
            CloseOverlays();

        _syncing = true;
        EditorBox.Text = text;
        EditorBox.CaretOffset = 0;

        // What was typed in the last document must not be undoable in this one.
        EditorBox.Document.UndoStack.ClearAll();
        _syncing = false;
    }

    /// <summary>The list of notes offered after "[[", while it is open.</summary>
    private CompletionWindow? _linkList;

    /// <summary>Typing "[[" in a note offers the project's notes, and choosing one finishes the link.</summary>
    private void OnEditorTextEntered(object? sender, TextInputEventArgs e)
    {
        if (e.Text != "[" || _linkList is not null || _viewModel is not { IsMarkdownDocument: true } vm)
            return;

        var area = EditorBox.TextArea;
        var offset = area.Caret.Offset;
        if (offset < 2 || EditorBox.Document.GetCharAt(offset - 2) != '[')
            return;

        var notes = vm.NotesToLink();
        if (notes.Count == 0)
            return;

        var window = new CompletionWindow(area) { CloseWhenCaretAtBeginning = true, MinWidth = 260 };
        foreach (var note in notes)
            window.CompletionList.CompletionData.Add(new NoteLinkCompletion(note));

        _linkList = window;
        window.Closed += (_, _) => _linkList = null;
        window.Show();
    }

    /// <summary>One note in the list: shown by its title and where it is, and typed in as the title followed by the closing brackets.</summary>
    private sealed class NoteLinkCompletion(NoteLinks.Target note) : ICompletionData
    {
        public string Text => note.Title;

        public object Content => note.Title;

        public object Description => note.RelativePath;

        public IImage? Image => null;

        public double Priority => 0;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            // Brackets that are already there, from an earlier link being edited, are not typed twice.
            var end = completionSegment.EndOffset;
            var document = textArea.Document;
            var closed = end + 1 < document.TextLength && document.GetCharAt(end) == ']' && document.GetCharAt(end + 1) == ']';
            document.Replace(completionSegment, closed ? note.Title : note.Title + "]]");
        }
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (OnTableKey(e))
            return;

        // Only a note has pictures and links. Anything else pastes as it always did.
        if (_viewModel is not { IsMarkdownDocument: true })
            return;

        if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            _ = InsertLinkAsync();
            return;
        }

        if (e.Key == Key.V && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            e.Handled = true;
            EditorBox.Paste();
            return;
        }

        var isPaste = (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control)
                      || (e.Key == Key.Insert && e.KeyModifiers == KeyModifiers.Shift);
        if (!isPaste)
            return;

        // The clipboard can only be read asynchronously, so take the key now and finish the paste once it is known.
        e.Handled = true;
        _ = PasteAsync();
    }

    /// <summary>
    /// Pastes into a note: formatted text from a web page, mail or a word processor as Markdown, cells copied from a
    /// spreadsheet as a table, and anything else as it is. A picture with no text goes into the project as a file, and a
    /// link to it goes into the note. Text wins when there is both: copying from a web page or spreadsheet brings text and
    /// a picture of it together.
    /// </summary>
    private async Task PasteAsync()
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null || _viewModel is null)
            return;

        if (_viewModel.IsMarkdownDocument)
        {
            var text = await clipboard.TryGetTextAsync();
            if (string.IsNullOrEmpty(text))
            {
                var pictures = await ClipboardPictures();
                if (pictures.Count > 0)
                {
                    InsertPictureText(pictures);
                    return;
                }
            }
            else
            {
                var formats = await clipboard.GetDataFormatsAsync();
                var fromSpreadsheet = formats.Any(x => CopiedCells.IsSpreadsheetFormat(x.Identifier));

                // A spreadsheet's HTML says no more than its cells do, and in a table copied cells fill its cells.
                if ((fromSpreadsheet || TableAtCaret() is not null) && PasteCells(text, fromSpreadsheet))
                    return;

                if (await ClipboardMarkdown(clipboard, formats) is { } markdown && PasteMarkdown(markdown))
                    return;

                if (PasteCells(text, fromSpreadsheet))
                    return;
            }
        }

        EditorBox.Paste();
    }

    private void EnsureEditorReady()
    {
        if (_textMate is null)
        {
            _registry = new RegistryOptions(ThemeName.DarkPlus);
            _textMate = EditorBox.InstallTextMate(_registry);
        }

        UpdateGrammar();
    }

    /// <summary>Markdown notes are coloured as Markdown; other files are left plain.</summary>
    private void UpdateGrammar()
    {
        if (_textMate is null || _registry is null)
            return;

        _textMate.SetGrammar(_viewModel?.IsMarkdownDocument == true
            ? _registry.GetScopeByExtension(".md")
            : null);
    }

    private (GridLength Files, GridLength Document) _fullWidthColumns;

    internal void SetSplitLayout(bool split)
    {
        if (Classes.Contains("split") == split)
            return;

        var files = ProjectLayout.ColumnDefinitions[0];
        var document = ProjectLayout.ColumnDefinitions[2];
        files.MinWidth = split ? 110 : 0;
        if (split)
        {
            _fullWidthColumns = (files.Width, document.Width);
            files.Width = new GridLength(1, GridUnitType.Star);
            document.Width = new GridLength(3, GridUnitType.Star);
        }
        else
        {
            (files.Width, document.Width) = _fullWidthColumns;
        }

        Classes.Set("split", split);
    }

    // The page is initialized before it is shown, so the rename dialog can already be open by the time the view
    // is attached and bound. Look again then, as well as whenever a dialog opens later.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FocusOpenDialog();
        QueueShowWords();

        StartZooming();

        // Coming back from editing a workbook in Excel: show what it saved.
        if (TopLevel.GetTopLevel(this) is Window window)
            window.Activated += OnWindowActivated;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window)
            window.Activated -= OnWindowActivated;

        EndTreeDragOver();
        StopZooming();

        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowActivated(object? sender, EventArgs e) => _viewModel?.ReloadIfChangedOnDisk();

    /// <summary>Takes away the table grid and the link box, because what they were for has gone.</summary>
    private void CloseOverlays()
    {
        LinkPicker.Dismiss();
        QuickOpen.Dismiss();
        TableEditor.Dismiss();
        EndFileTable();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The grid goes with the note it was opened on, and with editing it. A file's table has no editor behind it, so
        // the editor not showing says nothing about that grid.
        if ((e.PropertyName == nameof(ProjectViewModel.DocumentPath) && _viewModel?.IsFollowingRename != true)
            || (e.PropertyName == nameof(ProjectViewModel.IsEditorVisible) && _viewModel?.IsEditorVisible != true && !_fileTableOpen))
            CloseOverlays();

        // Nothing selected in one text file stays selected in the next. A file a search found may only now be open.
        if (e.PropertyName == nameof(ProjectViewModel.DocumentPath))
        {
            PlainText.ClearSelection();
            QueueShowWords();
            if (_viewModel?.IsFollowingRename != true)
                ShowNoteFromTop();
        }

        if (e.PropertyName is nameof(ProjectViewModel.IsNewItemVisible) or nameof(ProjectViewModel.IsReviewVisible)
            or nameof(ProjectViewModel.ReviewFolderName) or nameof(ProjectViewModel.IsDeleteVisible))
            FocusOpenDialog();

        else if (e.PropertyName == nameof(ProjectViewModel.IsRenaming) && DataContext is ProjectViewModel { IsRenaming: true })
            FocusAndSelect(RenameBox);

        else if (e.PropertyName == nameof(ProjectViewModel.IsRenamingNote) && DataContext is ProjectViewModel { IsRenamingNote: true })
            FocusAndSelect(NoteRenameBox);

        else if (e.PropertyName == nameof(ProjectViewModel.DocumentText))
            PushDocumentText();

        else if (e.PropertyName == nameof(ProjectViewModel.IsEditorVisible) && _viewModel?.IsEditorVisible == true)
            EnsureEditorReady();

        else if (e.PropertyName == nameof(ProjectViewModel.IsMarkdownDocument))
            UpdateGrammar();

        else if (e.PropertyName is nameof(ProjectViewModel.HtmlFilePath) or nameof(ProjectViewModel.HtmlVersion))
            ShowHtml();
    }

    // Posted, because the box only becomes focusable once it has been shown.
    private void OnEditorFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!ProjectTabsView.IsActivePane(this))
                return;

            EditorBox.TextArea.Focus();
            EditorBox.CaretOffset = EditorBox.Document.TextLength;
        }, DispatcherPriority.Input);

    /// <summary>Puts the cursor in the name box of whichever dialog is open, so the user can type straight away.</summary>
    private void FocusOpenDialog()
    {
        if (DataContext is not ProjectViewModel vm)
            return;

        if (vm.IsReviewVisible)
            FocusAndSelect(ReviewDialog.NameBox);
        else if (vm.IsNewItemVisible)
            FocusAndSelect(NewItemBox);
        else if (vm.IsDeleteVisible)
            Dispatcher.UIThread.Post(() =>
            {
                if (ProjectTabsView.IsActivePane(this))
                    CancelDeleteButton.Focus();
            }, DispatcherPriority.Input);
    }

    // Posted, because the box only becomes focusable once the dialog has been laid out as visible.
    private void FocusAndSelect(TextBox box) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!ProjectTabsView.IsActivePane(this))
                return;

            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
}
