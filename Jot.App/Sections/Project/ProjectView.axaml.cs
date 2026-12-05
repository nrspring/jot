using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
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

    public ProjectView()
    {
        InitializeComponent();
        RenameBox.LostFocus += (_, _) =>
        {
            if (DataContext is ProjectViewModel vm)
                vm.EndRename();
        };
        // Clicking blank space doesn't take focus from the box, so a click anywhere else also ends the rename.
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            if (DataContext is ProjectViewModel { IsRenaming: true } vm && !RenameBox.IsPointerOver)
                vm.EndRename();
        }, RoutingStrategies.Tunnel);

        EditorBox.Options.ConvertTabsToSpaces = true;
        EditorBox.Options.IndentationSize = 2;
        EditorBox.Options.EnableHyperlinks = false;
        EditorBox.Options.EnableEmailHyperlinks = false;
        // Pasting is looked at before the editor handles it, because a picture on the clipboard needs saving first.
        EditorBox.TextArea.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        EditorBox.TextChanged += (_, _) =>
        {
            if (!_syncing && DataContext is ProjectViewModel vm)
                vm.DocumentText = EditorBox.Text ?? string.Empty;
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_subscribed is not null)
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;

        _subscribed = DataContext as INotifyPropertyChanged;
        if (_subscribed is not null)
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;

        if (_viewModel is not null)
            _viewModel.EditorFocusRequested -= OnEditorFocusRequested;

        _viewModel = DataContext as ProjectViewModel;
        if (_viewModel is not null)
        {
            _viewModel.EditorFocusRequested += OnEditorFocusRequested;

            // The viewer would open any link, including one to a program on this PC. Jot opens only web and mail links.
            if (NoteViewer.Engine is Markdown.Avalonia.Markdown engine)
                engine.HyperlinkCommand = _viewModel.OpenLinkCommand;
        }

        PushDocumentText();
        FocusOpenDialog();
    }

    /// <summary>Brings the editor's text in line with the document. A difference means the view model changed it (another document was opened), not the user.</summary>
    private void PushDocumentText()
    {
        var text = _viewModel?.DocumentText ?? string.Empty;
        if (EditorBox.Text == text)
            return;

        _syncing = true;
        EditorBox.Text = text;
        EditorBox.CaretOffset = 0;

        // What was typed in the last document must not be undoable in this one.
        EditorBox.Document.UndoStack.ClearAll();
        _syncing = false;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        var isPaste = (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control)
                      || (e.Key == Key.Insert && e.KeyModifiers == KeyModifiers.Shift);

        // Only a note has pictures. Anything else pastes as it always did.
        if (!isPaste || _viewModel is not { IsMarkdownDocument: true })
            return;

        // The clipboard can only be read asynchronously, so take the key now and finish the paste once it is known.
        e.Handled = true;
        _ = PasteAsync();
    }

    /// <summary>
    /// Pastes text as usual. A picture with no text goes into the project as a file, and a link to it goes into the note.
    /// Text wins when there is both: copying from a web page or spreadsheet brings text and a picture of it together.
    /// </summary>
    private async Task PasteAsync()
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null || _viewModel is null)
            return;

        if (!string.IsNullOrEmpty(await clipboard.TryGetTextAsync()))
        {
            EditorBox.Paste();
            return;
        }

        using var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null)
        {
            EditorBox.Paste();
            return;
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

        if (_viewModel.AddPastedImage(stream.ToArray()) is { } markdown)
            EditorBox.TextArea.Selection.ReplaceSelectionWithText(markdown);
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

    // The page is initialized before it is shown, so the rename dialog can already be open by the time the view
    // is attached and bound. Look again then, as well as whenever a dialog opens later.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FocusOpenDialog();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProjectViewModel.IsNewItemVisible) or nameof(ProjectViewModel.IsReviewVisible)
            or nameof(ProjectViewModel.ReviewFolderName))
            FocusOpenDialog();

        else if (e.PropertyName == nameof(ProjectViewModel.IsRenaming) && DataContext is ProjectViewModel { IsRenaming: true })
            FocusAndSelect(RenameBox);

        else if (e.PropertyName == nameof(ProjectViewModel.DocumentText))
            PushDocumentText();

        else if (e.PropertyName == nameof(ProjectViewModel.IsEditorVisible) && _viewModel?.IsEditorVisible == true)
            EnsureEditorReady();

        else if (e.PropertyName == nameof(ProjectViewModel.IsMarkdownDocument))
            UpdateGrammar();
    }

    // Posted, because the box only becomes focusable once it has been shown.
    private void OnEditorFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            EditorBox.TextArea.Focus();
            EditorBox.CaretOffset = EditorBox.Document.TextLength;
        }, DispatcherPriority.Input);

    /// <summary>Puts the cursor in the name box of whichever dialog is open, so the user can type straight away.</summary>
    private void FocusOpenDialog()
    {
        if (DataContext is not ProjectViewModel vm)
            return;

        if (vm.IsReviewVisible)
            FocusAndSelect(ReviewBox);
        else if (vm.IsNewItemVisible)
            FocusAndSelect(NewItemBox);
    }

    // Posted, because the box only becomes focusable once the dialog has been laid out as visible.
    private static void FocusAndSelect(TextBox box) =>
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
}
