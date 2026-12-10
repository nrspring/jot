using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Jot.Plugins;
using Jot.Services.Plugins.Models;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

public partial class ProjectViewModel
{
    /// <summary>What is drawn for an open picture (one bitmap) or PDF (one per page).</summary>
    public ObservableCollection<Avalonia.Media.Imaging.Bitmap> MediaPages { get; } = [];

    /// <summary>True while a PDF is being drawn, which takes a moment for a long one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMediaView))]
    [NotifyPropertyChangedFor(nameof(IsHtmlView))]
    [NotifyPropertyChangedFor(nameof(IsHtmlVisible))]
    private bool isLoadingMedia;

    /// <summary>Set after a copy goes to Downloads, to say so and where.</summary>
    [ObservableProperty]
    private string? downloadNotice;

    /// <summary>Raised on each open, so a render that finishes late can tell it is no longer wanted.</summary>
    private int _mediaVersion;

    /// <summary>A picture or a PDF: shown as it is, never edited.</summary>
    public bool IsMedia => DocumentPath is not null && FileKinds.Of(DocumentPath) is FileKind.Image or FileKind.Pdf;

    /// <summary>The picture or PDF is ready to be drawn.</summary>
    public bool IsMediaView => IsMedia && DocumentError is null && !IsLoadingMedia;

    /// <summary>A workbook, which has Excel to edit it: shown by a viewer plugin if one is in reach, and not shown if none is.</summary>
    public bool IsSpreadsheet => DocumentPath is not null && FileKinds.Of(DocumentPath) == FileKind.Spreadsheet;

    /// <summary>What a workbook shows when no viewer plugin in reach can show it.</summary>
    public const string NoViewerMessage = "Jot has no plugin that can show Excel workbooks here. Open it in Excel to see it.";

    /// <summary>What a web page shows when no viewer plugin in reach can show it.</summary>
    public const string NoPageViewerMessage = "Jot has no plugin that can show web pages here. Open it in your browser to see it.";

    /// <summary>
    /// A file Jot can't show and no plugin in reach shows or calls text: not a note, a text file, a picture, a PDF, a
    /// workbook or a web page. Worked out when it is opened.
    /// </summary>
    public bool IsUnshownFile => DocumentPath is not null && _unshown;

    private bool _unshown;

    /// <summary>What a file nothing can show says, naming its kind.</summary>
    public string UnshownMessage => DocumentPath is null
        ? string.Empty
        : IsProgram
            ? "Jot keeps this file in the project, but it won't open programs or scripts. Find it in File Explorer to use it."
            : $"Jot can't show {KindName()} files. A plugin could, or you can open it in the program your computer uses for it.";

    private string KindName() => Path.GetExtension(DocumentPath ?? string.Empty) is { Length: > 0 } extension ? extension.ToLowerInvariant() : "this kind of";

    /// <summary>The kinds of file that run when they are opened. Jot never offers to open one, since a click would run something that arrived in a notes folder.</summary>
    private static readonly string[] ProgramExtensions =
    [
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp", ".scr", ".lnk",
        ".reg", ".hta", ".jar", ".cpl", ".dll", ".pif", ".url", ".scf", ".appx", ".msix", ".application", ".gadget", ".xll", ".sh", ".command", ".app"
    ];

    /// <summary>The open file runs when opened.</summary>
    public bool IsProgram => DocumentPath is not null && ProgramExtensions.Contains(Path.GetExtension(DocumentPath), StringComparer.OrdinalIgnoreCase);

    /// <summary>Open for a file Jot can't show, with the program the computer uses for it. Not for a program or script.</summary>
    public bool CanOpenUnshown => IsUnshownFile && !IsProgram;

    /// <summary>A workbook, web page or other file no viewer plugin can show: it says so, and offers the program that can open it.</summary>
    public bool HasNoViewer => (IsSpreadsheet || IsHtml || IsUnshownFile) && !IsViewerPage && DocumentError is null;

    /// <summary>A web page, which a viewer plugin shows and which is never edited here. Without one in reach it is not shown.</summary>
    public bool IsHtml => DocumentPath is not null && FileKinds.Of(DocumentPath) == FileKind.Html;

    /// <summary>
    /// The viewer plugin that shows the open file as a web page, or null when the file is shown another way. Looked up
    /// when the file is opened, so what is on screen doesn't change under the user.
    /// </summary>
    private OfferedViewer? _viewer;

    /// <summary>The cache file holding the viewer's page, to delete once something else is shown.</summary>
    private string? _pagePath;

    /// <summary>The open file is shown by a viewer plugin: its page goes in the web view, and the file is never edited here.</summary>
    public bool IsViewerPage => DocumentPath is not null && _viewer is not null;

    /// <summary>The Open button: for a file a viewer shows that isn't a workbook or a web page, which have their own Open in Excel and Open in browser.</summary>
    public bool CanOpenInApp => IsViewerPage && !IsSpreadsheet && !IsHtml;

    /// <summary>The page is ready to be shown.</summary>
    public bool IsHtmlView => IsViewerPage && DocumentError is null && !IsLoadingMedia;

    /// <summary>
    /// The page is on screen. The browser view is a window of its own that sits on top of anything Jot draws over it, so
    /// while a dialog is open the page steps out of the way.
    /// </summary>
    public bool IsHtmlVisible => IsHtmlView && !IsNewItemVisible && !IsReviewVisible && !IsDeleteVisible;

    /// <summary>The full path of the page to show, or null when none is open. It is the page a viewer plugin made, in a cache folder of Jot's own.</summary>
    [ObservableProperty]
    private string? htmlFilePath;

    /// <summary>Counted up each time a page is opened, so the same page opened again is shown again.</summary>
    [ObservableProperty]
    private int htmlVersion;

    /// <summary>When the open picture, PDF or workbook was last changed, to read it again if something else changes it.</summary>
    private DateTime _mediaWriteUtc;

    private void ClearMedia()
    {
        _mediaVersion++;
        _unshown = false;
        HtmlFilePath = null;
        pluginCatalog.DiscardPage(_pagePath);
        _pagePath = null;
        IsLoadingMedia = false;
        DownloadNotice = null;
        foreach (var page in MediaPages)
            page.Dispose();

        MediaPages.Clear();
    }

    /// <summary>Shows a picture or PDF in place of whatever was open. PDFs are drawn in the background.</summary>
    private void OpenMedia(string relativePath, string title)
    {
        _savedText = string.Empty;
        _fileWriteUtc = default;
        DocumentPath = relativePath;
        DocumentTitle = title;
        DocumentText = string.Empty;
        IsDirty = false;
        SaveError = null;
        IsConflict = false;
        DocumentError = null;
        UpdateDocumentLocation();
        IsEditing = false;

        var fullPath = Path.Combine(Project.Path, relativePath);
        _mediaWriteUtc = File.GetLastWriteTimeUtc(fullPath);

        // A workbook or a web page is shown by a viewer plugin. With none in reach there is nothing to read it for: the page says so.
        if (_viewer is null && (_unshown || FileKinds.Of(relativePath) is FileKind.Spreadsheet or FileKind.Html))
        {
            if (!File.Exists(fullPath))
                DocumentError = "This file no longer exists. Refresh to see what is there now.";

            RaiseViewState();
            return;
        }

        var bytes = content.ReadBytes(Project.Path, relativePath);
        if (bytes.Data is null)
        {
            DocumentError = bytes.Error;
            RaiseViewState();
            return;
        }

        IsLoadingMedia = true;
        RaiseViewState();
        _ = _viewer is { } viewer
            ? ShowWithViewerAsync(viewer, relativePath, bytes.Data, _mediaVersion)
            : DrawMediaAsync(relativePath, bytes.Data, _mediaVersion);
    }

    /// <summary>True when the file is of a kind Jot can't show itself and no text format plugin in reach calls it text.</summary>
    private bool IsUnshown(string relativePath)
    {
        if (FileKinds.Of(relativePath) != FileKind.Other)
            return false;

        var extension = Path.GetExtension(relativePath);
        return extension.Length == 0
            || !pluginCatalog.IsTextFormat(Path.Combine(Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty), extension);
    }

    /// <summary>True when a text format plugin in reach says the file's indentation shows how it is grouped, so its levels are coloured.</summary>
    private bool IsLevel(string relativePath)
    {
        var extension = Path.GetExtension(relativePath);
        return extension.Length > 0
            && FileKinds.Of(relativePath) == FileKind.Other
            && pluginCatalog.IsLevelFormat(Path.Combine(Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty), extension);
    }

    /// <summary>True when a text format plugin in reach says the file is a table of cells.</summary>
    private bool IsTable(string relativePath)
    {
        var extension = Path.GetExtension(relativePath);
        return extension.Length > 0
            && FileKinds.Of(relativePath) == FileKind.Other
            && pluginCatalog.IsTableFormat(Path.Combine(Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty), extension);
    }

    /// <summary>The viewer plugin in reach of the file, if one claims its extension.</summary>
    private OfferedViewer? FindViewer(string relativePath)
    {
        var extension = Path.GetExtension(relativePath);
        return extension.Length == 0
            ? null
            : pluginCatalog.ViewerFor(Path.Combine(Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty), extension);
    }

    /// <summary>Has the plugin make a page for the file, in the background, and shows it in the web view.</summary>
    private async Task ShowWithViewerAsync(OfferedViewer viewer, string relativePath, byte[] data, int version)
    {
        string? savedPage = null;
        try
        {
            var args = new ViewFileArgs(Path.GetExtension(relativePath).ToLowerInvariant(), Path.GetFileName(relativePath), data,
                Project.Name, Project.Path, Path.GetDirectoryName(relativePath) ?? string.Empty);
            var page = await pluginCatalog.ViewAsync(viewer, args);

            if (version == _mediaVersion && !page.Succeeded)
            {
                DocumentError = page.Error;
                return;
            }

            if (version != _mediaVersion)
                return;

            savedPage = await pluginCatalog.SavePageAsync(page.Html!);

            // The user moved on while the page was made or saved.
            if (version != _mediaVersion)
            {
                pluginCatalog.DiscardPage(savedPage);
                return;
            }

            if (savedPage is null)
            {
                DocumentError = $"Jot couldn't prepare the page that {viewer.PluginName} made for this file.";
                return;
            }

            _pagePath = savedPage;
            HtmlFilePath = savedPage;
            HtmlVersion++;
        }
        finally
        {
            if (version == _mediaVersion)
            {
                IsLoadingMedia = false;
                RaiseViewState();
            }
        }
    }

    private async Task DrawMediaAsync(string relativePath, byte[] data, int version)
    {
        try
        {
            var pages = await DocumentPreview.RenderAsync(FileKinds.Of(relativePath), data);

            // The user moved on while this was drawing.
            if (version != _mediaVersion)
            {
                foreach (var page in pages)
                    page.Dispose();

                return;
            }

            foreach (var page in pages)
                MediaPages.Add(page);

            if (pages.Count == 0)
                DocumentError = "Jot couldn't show this file.";
        }
        catch (Exception)
        {
            // A damaged or password-protected file; the drawing libraries throw all sorts.
            if (version == _mediaVersion)
                DocumentError = FileKinds.Of(relativePath) == FileKind.Pdf
                    ? $"Jot couldn't open this PDF. It may be damaged or protected by a password."
                    : $"Jot couldn't open this picture. It may be damaged.";
        }
        finally
        {
            if (version == _mediaVersion)
            {
                IsLoadingMedia = false;
                RaiseViewState();
            }
        }
    }

    /// <summary>Copies the open picture, PDF or workbook into a folder, such as Downloads, and says where it went.</summary>
    public void SaveCopyTo(string folder, string folderName)
    {
        if (DocumentPath is not { } path || !CanDownload)
            return;

        var result = content.CopyOut(Project.Path, path, folder);
        if (!result.Succeeded)
        {
            DownloadNotice = null;
            ShowToast(result.Reason ?? "Jot couldn't save a copy.");
            return;
        }

        DownloadNotice = $"Saved to {folderName} as {Path.GetFileName(result.SavedPath)}";
    }
}
