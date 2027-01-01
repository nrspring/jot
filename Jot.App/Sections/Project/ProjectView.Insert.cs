using System.Globalization;
using Avalonia.Controls;
using Jot.App.Support.Styles;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using AvaloniaEdit.Document;
using Jot.Services.Export;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Putting things into a note being edited: pictures (chosen, pasted or dragged in), links, a checklist box, a highlight,
/// today's date and a dividing line. They are offered by the Insert button and by right-clicking in the text, and the
/// pictures and links by the table grid too.
/// </summary>
public partial class ProjectView : ICellInserts
{
    private static readonly string[] PicturePatterns = ["*.png", "*.jpg", "*.jpeg", "*.gif", "*.webp", "*.bmp"];

    private void SetUpInserts()
    {
        var insert = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var item in InsertItems())
            insert.Items.Add(item);

        InsertButton.Flyout = insert;

        var context = new MenuFlyout();
        context.Opening += (_, _) => FillContextMenu(context);
        context.Items.Add(new MenuItem());
        EditorBox.ContextFlyout = context;
        EditorBox.TextArea.AddHandler(PointerPressedEvent, OnEditorRightPress, RoutingStrategies.Tunnel);

        DragDrop.SetAllowDrop(EditorBox, true);
        EditorBox.AddHandler(DragDrop.DragOverEvent, OnEditorDragOver, handledEventsToo: true);
        EditorBox.AddHandler(DragDrop.DropEvent, OnEditorDrop, handledEventsToo: true);
    }

    private static MenuItem InsertItem(string header, Action click, KeyGesture? gesture = null)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture };
        item.Click += (_, _) => click();
        return item;
    }

    private IEnumerable<Control> InsertItems() =>
    [
        InsertItem("Picture from a file…", () => _ = InsertPicturesAsync(ChoosePictures)).WithIcon(JotIcons.Picture),
        InsertItem("Picture from the clipboard", () => _ = InsertPicturesAsync(ClipboardPicturesOrSay)).WithIcon(JotIcons.Picture),
        InsertItem("Link…", () => _ = InsertLinkAsync(), new KeyGesture(Key.K, KeyModifiers.Control)).WithIcon(JotIcons.Link),
        new Separator(),
        InsertItem("Checklist item", InsertChecklist).WithIcon(JotIcons.Checkbox),
        InsertItem("Highlight", InsertHighlight).WithIcon(JotIcons.Highlighter),
        InsertItem("Today's date", () => InsertText(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).WithIcon(JotIcons.Calendar),
        InsertItem("Dividing line", InsertDivider).WithIcon(JotIcons.Line)
    ];

    private void FillContextMenu(MenuFlyout menu)
    {
        menu.Items.Clear();
        var selected = EditorBox.SelectionLength > 0;

        var cut = InsertItem("Cut", EditorBox.Cut, new KeyGesture(Key.X, KeyModifiers.Control)).WithIcon(JotIcons.Cut);
        var copy = InsertItem("Copy", EditorBox.Copy, new KeyGesture(Key.C, KeyModifiers.Control)).WithIcon(JotIcons.Copy);
        cut.IsEnabled = copy.IsEnabled = selected;
        menu.Items.Add(cut);
        menu.Items.Add(copy);
        menu.Items.Add(InsertItem("Paste", () => _ = PasteAsync(), new KeyGesture(Key.V, KeyModifiers.Control)).WithIcon(JotIcons.Paste));

        if (selected && SearchItem(EditorBox.SelectedText) is { } search)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(search);
        }

        if (_viewModel is not { IsMarkdownDocument: true })
            return;

        // For when copied cells shouldn't become a table.
        menu.Items.Add(InsertItem("Paste as plain text", EditorBox.Paste, new KeyGesture(Key.V, KeyModifiers.Control | KeyModifiers.Shift)).WithIcon(JotIcons.PlainText));

        menu.Items.Add(new Separator());
        foreach (var item in InsertItems())
            menu.Items.Add(item);

        menu.Items.Add(new Separator());
        foreach (var item in ExportItems(TableAtCaret()))
            menu.Items.Add(item);
    }

    /// <summary>A right click moves the cursor to where it was, so what is inserted goes there. One on the selection leaves it selected.</summary>
    private void OnEditorRightPress(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(EditorBox).Properties.IsRightButtonPressed || EditorBox.GetPositionFromPoint(e.GetPosition(EditorBox)) is not { } position)
            return;

        var offset = EditorBox.Document.GetOffset(position.Location);
        var onSelection = EditorBox.SelectionLength > 0 && offset >= EditorBox.SelectionStart && offset <= EditorBox.SelectionStart + EditorBox.SelectionLength;
        if (!onSelection)
            EditorBox.Select(offset, 0);

        e.Handled = true;
    }

    // ----- Text. -----

    /// <summary>Puts text where the cursor is, in place of any selection. In a table row it is made to fit in a cell.</summary>
    private void InsertText(string text)
    {
        var document = EditorBox.Document;
        var line = document.GetLineByOffset(EditorBox.SelectionStart);
        if (document.GetText(line.Offset, line.Length).TrimStart().StartsWith('|'))
            text = text.ReplaceLineEndings("<br>").Replace("\\|", "|").Replace("|", "\\|");

        EditorBox.TextArea.Selection.ReplaceSelectionWithText(text);
        EditorBox.TextArea.Focus();
        EditorBox.TextArea.Caret.BringCaretToView();
    }

    private void InsertChecklist()
    {
        var document = EditorBox.Document;
        var first = document.GetLineByOffset(EditorBox.SelectionStart);
        var last = document.GetLineByOffset(EditorBox.SelectionStart + EditorBox.SelectionLength);

        // A selection that ends at the start of a line doesn't take that line in.
        if (last.LineNumber > first.LineNumber && last.Offset == EditorBox.SelectionStart + EditorBox.SelectionLength)
            last = last.PreviousLine;

        var lines = new List<string>();
        for (var line = first; line is not null && line.LineNumber <= last.LineNumber; line = line.NextLine)
            lines.Add(document.GetText(line.Offset, line.Length));

        var text = string.Join(Newline(), NoteInserts.ToggleChecklist(lines));
        var start = first.Offset;
        document.Replace(start, last.EndOffset - start, text);

        if (lines.Count == 1)
            EditorBox.Select(start + text.Length, 0);
        else
            EditorBox.Select(start, text.Length);

        EditorBox.TextArea.Focus();
    }

    private void InsertHighlight()
    {
        var document = EditorBox.Document;
        var start = EditorBox.SelectionStart;
        var length = EditorBox.SelectionLength;

        if (length == 0)
        {
            // The cursor goes between the marks, ready for the words.
            document.Insert(start, "====");
            EditorBox.Select(start + 2, 0);
        }
        else if (start >= 2 && start + length + 2 <= document.TextLength && document.GetText(start - 2, 2) == "==" && document.GetText(start + length, 2) == "==")
        {
            // The words inside the marks are selected: take the marks off.
            var words = document.GetText(start, length);
            document.Replace(start - 2, length + 4, words);
            EditorBox.Select(start - 2, length);
        }
        else
        {
            var changed = NoteInserts.ToggleHighlight(document.GetText(start, length));
            document.Replace(start, length, changed);
            EditorBox.Select(start, changed.Length);
        }

        EditorBox.TextArea.Focus();
    }

    /// <summary>A line across the note, on lines of its own: straight under text, "---" would make that text a heading.</summary>
    private void InsertDivider()
    {
        var document = EditorBox.Document;
        var newline = Newline();
        var line = document.GetLineByOffset(EditorBox.CaretOffset);
        bool IsBlank(DocumentLine l) => string.IsNullOrWhiteSpace(document.GetText(l.Offset, l.Length));

        var empty = IsBlank(line);
        var offset = empty ? line.Offset : line.EndOffset;
        var before = !empty ? newline + newline : line.PreviousLine is { } previous && !IsBlank(previous) ? newline : string.Empty;
        var after = line.NextLine is not { } next ? newline + newline : IsBlank(next) ? string.Empty : newline;

        document.Replace(offset, empty ? line.Length : 0, before + "---" + after);

        // The cursor goes to the empty line under it, to carry on typing.
        var below = offset + before.Length + 3 + (line.NextLine is null ? newline.Length * 2 : newline.Length);
        EditorBox.Select(Math.Min(below, document.TextLength), 0);
        EditorBox.TextArea.Focus();
        EditorBox.TextArea.Caret.BringCaretToView();
    }

    // ----- Formatted text from the clipboard. -----

    /// <summary>The HTML on the clipboard as Markdown, or null when there is none worth keeping.</summary>
    private static async Task<string?> ClipboardMarkdown(IClipboard clipboard, IReadOnlyList<DataFormat> formats)
    {
        var name = OperatingSystem.IsWindows() ? "HTML Format" : OperatingSystem.IsMacOS() ? "public.html" : "text/html";
        if (formats.FirstOrDefault(x => x.Identifier == name) is not { } format)
            return null;

        using var data = await clipboard.TryGetDataAsync();
        if (data is null)
            return null;

        var html = DataFormat.CreateBytesPlatformFormat(format.Identifier);
        foreach (var item in data.Items)
        {
            if (await item.TryGetRawAsync(html) is byte[] bytes)
                return HtmlMarkdown.Convert(HtmlMarkdown.FromClipboard(bytes));
        }

        return null;
    }

    /// <summary>
    /// Puts converted Markdown where the cursor is, in place of any selection, with blank lines around anything that is more
    /// than words in a line. False when it can't go there, as in code or, for more than a line, in a table.
    /// </summary>
    private bool PasteMarkdown(string markdown)
    {
        var document = EditorBox.Document;
        var lines = document.Lines.Select(x => document.GetText(x.Offset, x.Length)).ToList();
        if (MarkdownSelection.FenceAt(lines, document.GetLineByOffset(EditorBox.SelectionStart).LineNumber) is not null)
            return false;

        var block = HtmlMarkdown.IsBlock(markdown);
        if (block && TableAtCaret() is not null)
            return false;

        using (document.RunUpdate())
        {
            if (block)
            {
                var newline = Newline();
                var start = EditorBox.SelectionStart;
                var end = start + EditorBox.SelectionLength;
                var first = document.GetLineByOffset(start);
                var last = document.GetLineByOffset(end);

                var before = document.GetText(first.Offset, start - first.Offset);
                var after = document.GetText(end, last.EndOffset - end);
                var above = !string.IsNullOrWhiteSpace(before) ? newline + newline
                    : first.PreviousLine is { } previous && !string.IsNullOrWhiteSpace(document.GetText(previous.Offset, previous.Length)) ? newline
                    : string.Empty;
                var below = !string.IsNullOrWhiteSpace(after) ? newline + newline
                    : last.NextLine is { } next && !string.IsNullOrWhiteSpace(document.GetText(next.Offset, next.Length)) ? newline
                    : string.Empty;

                InsertText(above + markdown.ReplaceLineEndings(newline) + below);
            }
            else
            {
                InsertText(markdown);
            }
        }

        UpdateTableButton();
        return true;
    }

    // ----- Links. -----

    private async Task InsertLinkAsync()
    {
        var path = _viewModel?.DocumentPath;
        var selected = EditorBox.SelectedText;
        if (selected.Contains('\n'))
        {
            // A link is on one line, so a longer selection is left alone and the link goes after it.
            EditorBox.Select(EditorBox.SelectionStart + EditorBox.SelectionLength, 0);
            selected = string.Empty;
        }

        var link = await ChooseLink(selected);
        if (_viewModel?.DocumentPath != path)
            return;

        if (link is not null)
            InsertText(link);
        else
            EditorBox.TextArea.Focus();
    }

    public async Task<string?> ChooseLink(string words)
    {
        if (_viewModel is not { IsMarkdownDocument: true } viewModel)
            return null;

        var choice = await LinkPicker.Ask(viewModel.FilesToLink(), words);
        if (choice is null || _viewModel != viewModel)
            return null;

        return choice.Address is { } address
            ? NoteInserts.WebLink(address, choice.Words)
            : viewModel.LinkToFile(choice.File!, choice.Words);
    }

    // ----- Pictures. -----

    private async Task InsertPicturesAsync(Func<Task<IReadOnlyList<string>>> add)
    {
        var added = await add();
        if (added.Count > 0)
            InsertPictureText(added);
    }

    private void InsertPictureText(IReadOnlyList<string> pictures)
    {
        var document = EditorBox.Document;
        var line = document.GetLineByOffset(EditorBox.SelectionStart);
        var inTable = document.GetText(line.Offset, line.Length).TrimStart().StartsWith('|');
        InsertText(string.Join(inTable ? " " : Newline(), pictures));
    }

    private static bool IsPictureFile(string path) =>
        PicturePatterns.Any(x => path.EndsWith(x[1..], StringComparison.OrdinalIgnoreCase));

    public async Task<IReadOnlyList<string>> ChoosePictures()
    {
        if (_viewModel is not { IsMarkdownDocument: true } viewModel || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
            return [];

        var path = viewModel.DocumentPath;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add a picture",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Pictures") { Patterns = PicturePatterns }]
        });

        // The dialog can be open a long while, and the pictures belong to the note that was open when it was.
        return _viewModel == viewModel && viewModel.DocumentPath == path
            ? viewModel.AddPictureFiles(files.Select(x => x.TryGetLocalPath()).OfType<string>())
            : [];
    }

    /// <summary>The pictures on the clipboard, saved into the note's folder: picture files copied, or a picture itself. Empty when there are none.</summary>
    public async Task<IReadOnlyList<string>> ClipboardPictures()
    {
        if (_viewModel is not { IsMarkdownDocument: true } viewModel || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return [];

        var files = (await clipboard.TryGetFilesAsync() ?? [])
            .Select(x => x.TryGetLocalPath())
            .OfType<string>()
            .Where(IsPictureFile)
            .ToList();
        if (files.Count > 0)
            return viewModel.AddPictureFiles(files);

        using var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null)
            return [];

        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return viewModel.AddPicture(stream.ToArray()) is { } markdown ? [markdown] : [];
    }

    private async Task<IReadOnlyList<string>> ClipboardPicturesOrSay()
    {
        var added = await ClipboardPictures();
        if (added.Count == 0 && string.IsNullOrEmpty(_viewModel?.ToastMessage))
            _viewModel?.ShowToast("There is no picture on the clipboard.");

        return added;
    }

    private IReadOnlyList<string> AddPictures(IReadOnlyList<string> paths) =>
        _viewModel?.AddPictureFiles(paths.Where(IsPictureFile)) ?? [];

    public IReadOnlyList<string> AddDroppedFiles(IReadOnlyList<string> paths)
    {
        if (_viewModel is not { IsMarkdownDocument: true } viewModel)
            return [];

        var added = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
                continue;

            var markdown = IsPictureFile(path) ? viewModel.AddPictureFile(path) : viewModel.AddAttachment(path);
            if (markdown is not null)
                added.Add(markdown);
        }

        return added;
    }

    public IReadOnlyList<string> PictureFiles(string markdown) => _viewModel?.PictureFiles(markdown) ?? [];

    // ----- Dragged onto the text. -----

    private void OnEditorDragOver(object? sender, DragEventArgs e)
    {
        var paths = DraggedFilePaths(e);

        // Text being dragged is the editor's own business.
        if (paths.Count == 0)
            return;

        e.DragEffects = _viewModel is { IsMarkdownDocument: true } && paths.Any(IsPictureFile) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnEditorDrop(object? sender, DragEventArgs e)
    {
        var paths = DraggedFilePaths(e);
        if (paths.Count == 0 || _viewModel is not { IsMarkdownDocument: true })
            return;

        e.Handled = true;
        if (EditorBox.GetPositionFromPoint(e.GetPosition(EditorBox)) is { } position)
            EditorBox.Select(EditorBox.Document.GetOffset(position.Location), 0);

        var added = AddPictures(paths);
        if (added.Count > 0)
            InsertPictureText(added);
    }
}
