using CommunityToolkit.Mvvm.ComponentModel;
using Jot.Services.Notes;

namespace Jot.App.Sections.Project;

/// <summary>
/// A text file that a text format plugin says is a table of cells, such as a .csv file: it can be shown as a table, formatted
/// like a table in a note, and edited in the grid that notes' tables are edited in, or shown and edited as the text it is.
/// The plugin reads the text into cells and writes the cells back; the file stays what the plugin writes.
/// </summary>
public partial class ProjectViewModel
{
    /// <summary>The most rows shown as a table, or opened in the grid. A bigger file is shown as text, and can still be edited as text.</summary>
    public const int MaxTableRows = 300;

    /// <summary>The open file is a table format. Worked out when it is opened.</summary>
    private bool _tableFormat;

    private int _tableVersion;
    private int _tableApplyVersion;

    /// <summary>For a table format: shown as a table (true) or as the text it is (false).</summary>
    [ObservableProperty]
    private bool showAsTable = true;

    partial void OnShowAsTableChanged(bool value)
    {
        if (value)
            UpdateTablePreview();
        else
            UpdatePlainViewText();

        RaiseViewState();
    }

    /// <summary>The open file can be shown as a table.</summary>
    public bool IsTableFormat => DocumentPath is not null && _tableFormat && DocumentError is null;

    /// <summary>The Table and Text buttons: for a table format file that isn't being edited as text.</summary>
    public bool CanSwitchTableView => IsTableFormat && !IsEditing;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ShowTable() => ShowAsTable = true;

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ShowText() => ShowAsTable = false;

    /// <summary>The open file is on screen as a table.</summary>
    public bool ShowsTable => IsTableFormat && ShowAsTable;

    /// <summary>Raised when the grid should open, because the Edit button was pressed on a table.</summary>
    public event EventHandler? TableEditRequested;

    /// <summary>Set by the view while the grid is open on this file's table.</summary>
    public bool TableGridOpen { get; set; }

    /// <summary>Draws the table again from the text, as the grid is closed.</summary>
    public void RefreshTable() => UpdateTablePreview();

    private string FolderOfDocument() => Path.Combine(Project.Path, Path.GetDirectoryName(DocumentPath ?? string.Empty) ?? string.Empty);

    /// <summary>Draws the table from the text. Called when the text changes while it isn't being edited, and when the file is switched to a table.</summary>
    private void UpdateTablePreview()
    {
        var version = ++_tableVersion;

        // Behind the grid nothing is drawn: it is drawn once, when the grid is closed.
        if (!ShowsTable || IsEditing || TableGridOpen || DocumentPath is not { } path)
            return;

        _ = PreviewTableAsync(FolderOfDocument(), Path.GetExtension(path), DocumentText, version);
    }

    private async Task PreviewTableAsync(string folder, string extension, string text, int version)
    {
        var rows = await pluginCatalog.ReadTableAsync(folder, extension, text);
        if (version != _tableVersion)
            return;

        RenderedText = rows is null
            ? "*This file can't be read as a table. Choose Text to see it as it is.*"
            : ForDisplay(TableMarkdown(rows));
    }

    /// <summary>The rows as a table in a note: the first row is the headings. A long file is cut short, and says so.</summary>
    internal static string TableMarkdown(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (rows.Count == 0)
            return "*This file is empty. Choose Edit to add rows.*";

        var shown = rows.Count > MaxTableRows ? rows.Take(MaxTableRows).ToList() : rows;
        var markdown = string.Join("\n", MarkdownTable.FromCells(shown).Write());
        return rows.Count > MaxTableRows
            ? markdown + $"\n\n*The first {MaxTableRows:N0} of {rows.Count:N0} rows. Choose Text to see all of them.*"
            : markdown;
    }

    /// <summary>The file's cells, or null if the plugin can't read them. At least one row, so the grid has somewhere to type.</summary>
    public async Task<IReadOnlyList<IReadOnlyList<string>>?> ReadTableRowsAsync()
    {
        if (!IsTableFormat || DocumentPath is not { } path)
            return null;

        var rows = await pluginCatalog.ReadTableAsync(FolderOfDocument(), Path.GetExtension(path), DocumentText);
        return rows is { Count: 0 } ? [[string.Empty]] : rows;
    }

    /// <summary>
    /// The grid has changed the table: the file's text becomes what the plugin writes for these cells, and is saved like
    /// anything typed. Answers that come back late, after a newer change, are dropped.
    /// </summary>
    public async Task ApplyTableAsync(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (!IsTableFormat || DocumentPath is not { } path)
            return;

        var version = ++_tableApplyVersion;
        var text = await pluginCatalog.WriteTableAsync(FolderOfDocument(), Path.GetExtension(path), rows, DocumentText);
        if (version != _tableApplyVersion || text is null || !string.Equals(DocumentPath, path, StringComparison.OrdinalIgnoreCase))
            return;

        DocumentText = text;
        if (IsDirty)
            RestartAutosave();
    }

    /// <summary>The grid was cancelled: the text goes back to what it was when the grid opened.</summary>
    public void RestoreText(string text)
    {
        _tableApplyVersion++;
        DocumentText = text;
        if (IsDirty)
            RestartAutosave();
    }

    private void AskForTableGrid() => TableEditRequested?.Invoke(this, EventArgs.Empty);
}
