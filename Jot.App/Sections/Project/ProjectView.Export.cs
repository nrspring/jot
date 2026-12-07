using System.Text;
using Avalonia.Controls;
using Jot.App.Support.Styles;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using ColorTextBlock.Avalonia;
using Jot.Services.Export;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Exporting a note, the part of it that is selected, or one of its tables: to a PDF file, or to the clipboard as a picture
/// or as HTML. Offered by the Export button and by right-clicking, in the formatted view and the editor.
/// </summary>
public partial class ProjectView
{
    private enum ExportFormat
    {
        Pdf,
        Picture,
        Html
    }

    /// <summary>What to export, worked out when it is chosen.</summary>
    /// <param name="Fit">The page is only as wide as what is in it.</param>
    private sealed record Exported(string Body, string Title, bool Fit);

    private void SetUpExport()
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        menu.Opening += (_, _) => FillExportMenu(menu);
        menu.Items.Add(new MenuItem());
        ExportButton.Flyout = menu;
    }

    private void FillExportMenu(MenuFlyout menu)
    {
        menu.Items.Clear();
        var table = _viewModel?.IsEditing == true ? TableAtCaret() : null;
        var items = ExportItems(table);

        // With nothing but the note to export, there is no need to ask which.
        var only = items.Count == 1 ? items[0].Items.OfType<MenuItem>().ToList() : null;
        if (only is not null)
            items[0].Items.Clear();

        foreach (var item in only ?? items)
            menu.Items.Add(item);
    }

    /// <summary>"Export table", "Export selection" and "Export note", as far as there is a table and a selection.</summary>
    private List<MenuItem> ExportItems(TableInNote? table)
    {
        var items = new List<MenuItem>();
        if (_viewModel is not { IsMarkdownDocument: true } viewModel)
            return items;

        if (table is not null)
            items.Add(ExportItem("Export table", () => TableToExport(viewModel, table)));

        var hasSelection = viewModel.IsEditing ? EditorBox.SelectionLength > 0 : SelectedNoteText().Length > 0;
        if (hasSelection)
            items.Add(ExportItem("Export selection", () => SelectionToExport(viewModel)));

        items.Add(ExportItem("Export note", () => new Exported(BodyOf(viewModel, viewModel.DocumentText), viewModel.DocumentTitle, Fit: false)));
        return items;
    }

    private MenuItem ExportItem(string header, Func<Exported> what)
    {
        var item = new MenuItem { Header = header }.WithIcon(JotIcons.Download);
        item.Items.Add(InsertItem("Save as PDF…", () => _ = ExportAsync(what, ExportFormat.Pdf)).WithIcon(JotIcons.File));
        item.Items.Add(InsertItem("Copy as picture (JPG)", () => _ = ExportAsync(what, ExportFormat.Picture)).WithIcon(JotIcons.Picture));
        item.Items.Add(InsertItem("Copy as HTML", () => _ = ExportAsync(what, ExportFormat.Html)).WithIcon(JotIcons.Code));
        return item;
    }

    private static string BodyOf(ProjectViewModel viewModel, string markdown) =>
        NoteHtml.Body(viewModel.ForExport(markdown), viewModel.DocumentFolderPath, viewModel.Project.Path);

    private static Exported TableToExport(ProjectViewModel viewModel, TableInNote table)
    {
        var lines = viewModel.DocumentText.Replace("\r\n", "\n").Split('\n').Skip(table.FirstLine).Take(table.LineCount);
        return new Exported(BodyOf(viewModel, string.Join('\n', lines)), $"{viewModel.DocumentTitle} - table", Fit: true);
    }

    /// <summary>A table made from the one open in the grid: all of it, or the rows and columns selected there.</summary>
    private Exported PartToExport(MarkdownTable table)
    {
        var viewModel = _viewModel!;
        return new Exported(BodyOf(viewModel, string.Join('\n', table.Write())), $"{viewModel.DocumentTitle} - table", Fit: true);
    }

    private Exported SelectionToExport(ProjectViewModel viewModel)
    {
        string body;
        if (viewModel.IsEditing)
        {
            body = BodyOf(viewModel, MarkdownSelection.Of(EditorBox.Text ?? string.Empty, EditorBox.SelectionStart, EditorBox.SelectionLength));
        }
        else
        {
            var (before, selected) = PreviewSelection();
            body = HtmlSelection.Keep(BodyOf(viewModel, viewModel.DocumentText), before, selected);
        }

        return new Exported(body, $"{viewModel.DocumentTitle} - selection", Fit: true);
    }

    /// <summary>The text of the formatted view ahead of the selection, and the selected text, without list bullets and numbers.</summary>
    private (string Before, string Selected) PreviewSelection()
    {
        var before = new StringBuilder();
        var selected = new StringBuilder();
        foreach (var block in TextBlocks().Where(x => !IsListMarker(x)))
        {
            var text = TextOf(block);
            var (start, end) = block switch
            {
                CTextBlock c when _selectedRanges.TryGetValue(c, out var range) => range,
                SelectableTextBlock s => (Math.Min(s.SelectionStart, s.SelectionEnd), Math.Max(s.SelectionStart, s.SelectionEnd)),
                TextBlock t when IsCode(t) && IsCodeSelected(t) => (0, text.Length),
                _ => (0, 0)
            };

            if (end > start)
            {
                if (selected.Length == 0)
                    before.Append(WordsOf(block, 0, start));

                selected.Append(WordsOf(block, start, end)).Append('\n');
            }
            else if (selected.Length == 0)
            {
                before.Append(WordsOf(block, 0, text.Length)).Append('\n');
            }
        }

        return (before.ToString(), selected.ToString());
    }

    private async Task ExportAsync(Func<Exported> what, ExportFormat format)
    {
        if (_viewModel is not { } viewModel || TopLevel.GetTopLevel(this) is not { } top)
            return;

        try
        {
            // Taken now, before the file dialog, so it is what was there when it was asked for.
            var exported = what();
            if (exported.Body.Trim().Length == 0)
            {
                viewModel.ShowToast("There is nothing there to export.");
                return;
            }

            var page = NoteHtml.Page(exported.Body, exported.Title, exported.Fit);
            if (format == ExportFormat.Pdf)
            {
                if (await PickPdfFile(top.StorageProvider, exported.Title) is not { } path)
                    return;

                viewModel.ShowToast("Exporting…", good: true);
                await File.WriteAllBytesAsync(path, await Task.Run(() => BrowserRenderer.ToPdfAsync(page)));
                viewModel.ShowToast($"Saved \"{Path.GetFileName(path)}\".", good: true);
                return;
            }

            if (top.Clipboard is not { } clipboard)
                return;

            if (format == ExportFormat.Picture)
            {
                viewModel.ShowToast("Making the picture…", good: true);
                var picture = await Task.Run(() => BrowserRenderer.ToPictureAsync(page));
                await clipboard.SetBitmapAsync(new Bitmap(new MemoryStream(picture)));
            }
            else
            {
                await clipboard.SetDataAsync(HtmlData(page));
            }

            // So it can still be pasted after Jot is closed.
            await clipboard.FlushAsync();
            viewModel.ShowToast($"Copied {(format == ExportFormat.Picture ? "the picture" : "as HTML")}. Paste it where you want it.", good: true);
        }
        catch (Exception ex)
        {
            // Whatever went wrong, the note is untouched, and the reason is worth more than a crash.
            viewModel.ShowToast($"Jot couldn't export that: {ex.Message}");
        }
    }

    /// <summary>
    /// The page for the clipboard twice over: as HTML, which mail and word processors paste formatted, and as plain text,
    /// which a text editor pastes as the HTML itself.
    /// </summary>
    private static DataTransfer HtmlData(string page)
    {
        var item = DataTransferItem.CreateText(page);
        var (name, bytes) = OperatingSystem.IsWindows() ? ("HTML Format", ClipboardHtml.ForWindows(page))
            : (OperatingSystem.IsMacOS() ? "public.html" : "text/html", Encoding.UTF8.GetBytes(page));
        item.Set(DataFormat.CreateBytesPlatformFormat(name), bytes);

        var data = new DataTransfer();
        data.Add(item);
        return data;
    }

    private static async Task<string?> PickPdfFile(IStorageProvider storage, string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim();

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export",
            SuggestedFileName = $"{(name.Length > 0 ? name : "note")}.pdf",
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads),
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("PDF files") { Patterns = ["*.pdf"] }]
        });

        return file?.TryGetLocalPath();
    }
}
