using Jot.Plugins;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Interfaces;

/// <summary>The plugins Jot found in the notes folder, in the projects, and in the folders inside them.</summary>
public interface IPluginCatalog
{
    /// <summary>
    /// The notes folder's own <c>plugins</c> folder, which holds the plugins that hear about every project: one
    /// subfolder per plugin, holding <c>Name\Name.dll</c>. Empty if no notes folder is set. It may not exist.
    /// Projects and the folders in them have their own <c>plugins</c> folders.
    /// </summary>
    string PluginsFolder { get; }

    /// <summary>The notes folder the plugins were looked for under, as a full path. Null before <see cref="Discover"/>, or if none was set.</summary>
    string? NotesFolderAtLoad { get; }

    /// <summary>
    /// True once the notes folder has been changed since <see cref="Discover"/>. The plugins of the new folder aren't
    /// loaded until Jot is restarted, and the ones loaded hear nothing about it.
    /// </summary>
    bool NotesFolderChanged { get; }

    /// <summary>
    /// What was found, one entry per plugin, in the order they are called: the notes folder's, then each project's
    /// with the folders inside it, including ones that weren't loaded and why. Empty until <see cref="Load()"/> has run.
    /// </summary>
    IReadOnlyList<PluginInfo> Plugins { get; }

    /// <summary>
    /// Looks for <c>plugins</c> folders in the notes folder, each project, and the folders inside the projects (to a
    /// fixed depth), and says which plugins there are, in the order they are called, without running any of them: DLLs
    /// are read as data and each folder's contents are fingerprinted. Folders Jot turns away on its own (no DLL, not a
    /// .NET assembly, a contract it doesn't support) are left out, as nobody has anything to decide about them; they are
    /// listed in <see cref="Plugins"/> after loading. Runs once: later calls give the same answer. Nothing is created;
    /// this never throws.
    /// </summary>
    IReadOnlyList<PluginCandidate> Discover();

    /// <summary>
    /// The plugins that are installed again in a place that one of their copies already reaches, such as in the notes folder
    /// and in a project, with which copy is used (the one in the place above) and which isn't. The copy that isn't used is
    /// left out of <see cref="Discover"/>, so nobody is asked about it, and is listed in <see cref="Plugins"/> as
    /// <see cref="PluginStatus.NotUsed"/>. Empty until <see cref="Discover"/> has run.
    /// </summary>
    IReadOnlyList<PluginDuplicate> Duplicates { get; }

    /// <summary>
    /// Loads the plugins the user has already allowed, as they are now, and no others. It is the safe default: a caller
    /// that hasn't asked anybody gets what was allowed before. Calls <see cref="Discover"/> if it hasn't run.
    /// Otherwise as <see cref="Load(IReadOnlyCollection{string})"/>.
    /// </summary>
    void Load();

    /// <summary>
    /// Loads the plugins in <paramref name="allowedFolders"/> (full paths from <see cref="PluginCandidate.FolderPath"/>), and
    /// no others; the rest are listed in <see cref="Plugins"/> as <see cref="PluginStatus.NotAllowed"/> with nothing of
    /// theirs run. A plugin whose files are no longer what <see cref="Discover"/> saw is not loaded either. Runs once:
    /// later calls do nothing, because a plugin can't be unloaded and a changed one, or a new place, is picked up at the
    /// next start. A plugin that fails is recorded with its reason and skipped; this never throws.
    /// </summary>
    void Load(IReadOnlyCollection<string> allowedFolders);

    /// <summary>
    /// The kinds of file plugins offer in a folder, in the order the plugins are called: those of file type plugins
    /// whose place is the folder or above it, such as the notes folder's, the project's, or a folder it is inside.
    /// Empty until <see cref="InitializeAsync"/> has run, and for a folder no file type plugin reaches.
    /// </summary>
    /// <param name="folderFullPath">The folder, as a full path.</param>
    IReadOnlyList<OfferedFileType> FileTypesFor(string folderFullPath);

    /// <summary>
    /// Asks the plugin that offers <paramref name="offered"/> for the bytes of a new, empty file of that type. The plugin
    /// has 5 seconds; one that throws, times out, gives nothing, gives more than 16 MB, no longer offers the type, or
    /// whose place doesn't include the folder, gives an <see cref="NewFileContent.Error"/> worded for the user instead,
    /// and the problem is written to <c>plugins.log</c>. Never throws. The file is not written here.
    /// </summary>
    Task<NewFileContent> CreateFileAsync(OfferedFileType offered, CreateFileArgs e);

    /// <summary>
    /// The viewer plugin that shows files of an extension in a folder, or null if there is none: of those whose place is
    /// the folder or above it, the nearest to the folder, and within one place the one loaded first. Null until
    /// <see cref="InitializeAsync"/> has run.
    /// </summary>
    /// <param name="folderFullPath">The folder the file is in, as a full path.</param>
    /// <param name="extension">The file's extension with its dot, in any case.</param>
    OfferedViewer? ViewerFor(string folderFullPath, string extension);

    /// <summary>
    /// True if a text format plugin whose place is the folder or above it says files of the extension are text, so Jot
    /// shows and edits them itself. False until <see cref="InitializeAsync"/> has run. A viewer for the same extension
    /// takes precedence, which the caller asks first.
    /// </summary>
    /// <param name="folderFullPath">The folder the file is in, as a full path.</param>
    /// <param name="extension">The file's extension with its dot, in any case.</param>
    bool IsTextFormat(string folderFullPath, string extension);

    /// <summary>True if the nearest text format plugin in reach that lists the extension also lists it as a format whose indentation levels are coloured when it is read. False until <see cref="InitializeAsync"/> has run.</summary>
    bool IsLevelFormat(string folderFullPath, string extension);

    /// <summary>True if the nearest text format plugin in reach that lists the extension also lists it as a table format. False until <see cref="InitializeAsync"/> has run.</summary>
    bool IsTableFormat(string folderFullPath, string extension);

    /// <summary>The cells of a table format file (see <see cref="ITextFormatPlugin.ReadTable"/>), or null if it can't be read as a table, the plugin failed or took too long. Never throws.</summary>
    Task<IReadOnlyList<IReadOnlyList<string>>?> ReadTableAsync(string folderFullPath, string extension, string text);

    /// <summary>The text of a table format file made from cells (see <see cref="ITextFormatPlugin.WriteTable"/>), or null if it can't be made, the plugin failed or took too long. Never throws.</summary>
    Task<string?> WriteTableAsync(string folderFullPath, string extension, IReadOnlyList<IReadOnlyList<string>> rows, string original);

    /// <summary>
    /// The text to show for a text file that is being read, not edited, as the nearest text format plugin in reach that
    /// lists its extension lays it out (see <see cref="ITextFormatPlugin.FormatForReading"/>), or null to show it as it
    /// is: no plugin, none that changes it, or one that failed. The plugin has 3 seconds and may answer with up to 4 MB;
    /// problems are written to <c>plugins.log</c>. Never throws.
    /// </summary>
    /// <param name="folderFullPath">The folder the file is in, as a full path.</param>
    /// <param name="extension">The file's extension with its dot, in any case.</param>
    /// <param name="text">What the file holds.</param>
    Task<string?> FormatForReadingAsync(string folderFullPath, string extension, string text);

    /// <summary>
    /// Asks <paramref name="viewer"/> for a web page showing the file. The plugin has 10 seconds; one that throws, times
    /// out, gives nothing, gives more than 16 MB, no longer shows the extension, or whose place doesn't include the file's
    /// folder, gives an <see cref="ViewedPage.Error"/> worded for the user instead, and the problem is written to
    /// <c>plugins.log</c>. Never throws.
    /// </summary>
    Task<ViewedPage> ViewAsync(OfferedViewer viewer, ViewFileArgs e);

    /// <summary>
    /// Writes a viewer's page to a file of its own in Jot's cache folder (in the data folder, never in a project) and gives
    /// its full path, for the web view to load. Null if it couldn't be written, which is logged. Never throws. The cache is
    /// emptied each time Jot starts, and a page that is no longer on show is given to <see cref="DiscardPage"/>.
    /// </summary>
    Task<string?> SavePageAsync(string html);

    /// <summary>Deletes a page made by <see cref="SavePageAsync"/>. Does nothing for a path that isn't one of those, or that is already gone. Never throws.</summary>
    void DiscardPage(string? path);

    /// <summary>
    /// Hands each loaded plugin its <c>IJotHost</c> and calls its <c>InitializeAsync</c>, all at once, giving each 5
    /// seconds. A plugin that throws or runs out of time is switched off for this run and shown as failed in
    /// <see cref="Plugins"/>. Call after <see cref="Load()"/>, once the notes folder is known, and before raising
    /// any event. Runs once: later calls do nothing. Never throws.
    /// </summary>
    Task InitializeAsync();
}
