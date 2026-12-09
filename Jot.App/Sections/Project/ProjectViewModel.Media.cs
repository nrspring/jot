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

    /// <summary>A workbook, and no viewer plugin in reach of it: it says so, and offers Excel.</summary>
    public bool HasNoViewer => IsSpreadsheet && !IsViewerPage && DocumentError is null;

    /// <summary>A web page: shown in a browser view, never edited here.</summary>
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

    /// <summary>The Open button: for a file a viewer shows that isn't a workbook, which has its own Open in Excel.</summary>
    public bool CanOpenInApp => IsViewerPage && !IsSpreadsheet;

    /// <summary>The page is ready to be shown.</summary>
    public bool IsHtmlView => (IsHtml || IsViewerPage) && DocumentError is null && !IsLoadingMedia;

    /// <summary>
    /// The page is on screen. The browser view is a window of its own that sits on top of anything Jot draws over it, so
    /// while a dialog is open the page steps out of the way.
    /// </summary>
    public bool IsHtmlVisible => IsHtmlView && !IsNewItemVisible && !IsReviewVisible && !IsDeleteVisible;

    /// <summary>The full path of the page to show, or null when none is open. The browser view reads the file from here, so the pictures and styles beside it load.</summary>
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

        var fullPath = Path.Combine(Project.Path, relativePath);
        _mediaWriteUtc = File.GetLastWriteTimeUtc(fullPath);

        // A page is read by the browser view itself, from where it is, so it isn't loaded here.
        if (FileKinds.Of(relativePath) == FileKind.Html)
        {
            if (!File.Exists(fullPath))
                DocumentError = "This file no longer exists. Refresh to see what is there now.";

            RaiseViewState();
            if (DocumentError is null)
            {
                HtmlFilePath = fullPath;
                HtmlVersion++;
            }

            return;
        }

        // A workbook is shown by a viewer plugin. With none in reach there is nothing to read it for: the page says so.
        if (_viewer is null && FileKinds.Of(relativePath) == FileKind.Spreadsheet)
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
