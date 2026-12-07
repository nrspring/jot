using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using ColorTextBlock.Avalonia;
using Jot.Services.Export;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// Exporting a note, the part of it that is selected, or one of its tables: to a PDF file, to the clipboard as a picture,
/// or to an HTML file. Offered by the Export button and by right-clicking, in the formatted view and the editor.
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
        var item = new MenuItem { Header = header };
        item.Items.Add(InsertItem("Save as PDF…", () => _ = ExportAsync(what, ExportFormat.Pdf)));
        item.Items.Add(InsertItem("Copy as picture (JPG)", () => _ = ExportAsync(what, ExportFormat.Picture)));
        item.Items.Add(InsertItem("Save as HTML…", () => _ = ExportAsync(what, ExportFormat.Html)));
        return item;
    }

    private static string BodyOf(ProjectViewModel viewModel, string markdown) =>
        NoteHtml.Body(viewModel.ForExport(markdown), viewModel.DocumentFolderPath, viewModel.Project.Path);

    private static Exported TableToExport(ProjectViewModel viewModel, TableInNote table)
    {
        var lines = viewModel.DocumentText.Replace("\r\n", "\n").Split('\n').Skip(table.FirstLine).Take(table.LineCount);
        return new Exported(BodyOf(viewModel, string.Join('\n', lines)), $"{viewModel.DocumentTitle} - table", Fit: true);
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
            if (format == ExportFormat.Picture)
            {
                if (top.Clipboard is not { } clipboard)
                    return;

                viewModel.ShowToast("Making the picture…", good: true);
                var picture = await Task.Run(() => BrowserRenderer.ToPictureAsync(page));
                await clipboard.SetBitmapAsync(new Bitmap(new MemoryStream(picture)));
                viewModel.ShowToast("Copied the picture. Paste it where you want it.", good: true);
                return;
            }

            if (await PickExportFile(top.StorageProvider, exported.Title, format) is not { } path)
                return;

            viewModel.ShowToast("Exporting…", good: true);
            var bytes = format == ExportFormat.Pdf
                ? await Task.Run(() => BrowserRenderer.ToPdfAsync(page))
                : Encoding.UTF8.GetBytes(page);
            await File.WriteAllBytesAsync(path, bytes);
            viewModel.ShowToast($"Saved \"{Path.GetFileName(path)}\".", good: true);
        }
        catch (Exception ex)
        {
            // Whatever went wrong, the note is untouched, and the reason is worth more than a crash.
            viewModel.ShowToast($"Jot couldn't export that: {ex.Message}");
        }
    }

    private static async Task<string?> PickExportFile(IStorageProvider storage, string title, ExportFormat format)
    {
        var (extension, kind) = format == ExportFormat.Pdf ? ("pdf", "PDF files") : ("html", "Web pages");
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim();

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export",
            SuggestedFileName = $"{(name.Length > 0 ? name : "note")}.{extension}",
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads),
            DefaultExtension = extension,
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(kind) { Patterns = [$"*.{extension}"] }]
        });

        return file?.TryGetLocalPath();
    }
}
