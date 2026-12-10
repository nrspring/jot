using Jot.Plugins;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.Services.Plugins.Implementations;

internal sealed class PluginCatalog(IAppConfig config, ISettingsService settings, IPluginUi ui, PluginLog log, IPluginApprovals approvals) : IPluginCatalog
{
    /// <summary>Written to the plugin log whenever plugins were loaded, and said in Administration.</summary>
    internal const string UntrustedNotice = "Plugins are not sandboxed: they run inside Jot with full access to your files and your computer. Only use plugins you really, really trust, including any that arrived inside a project or folder you copied, cloned or were sent. Jot asks before it loads a plugin it hasn't been told about, but a plugin that is allowed is trusted completely.";

    /// <summary>How long a plugin gets to finish <c>InitializeAsync</c>.</summary>
    public static readonly TimeSpan InitializeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long a viewer plugin gets to make the page for a file.</summary>
    public static readonly TimeSpan ViewTimeout = TimeSpan.FromSeconds(10);

    private bool _discovered;
    private bool _loaded;
    private bool _initialized;
    private List<(string Folder, PluginPlace Place)> _folders = [];
    private IReadOnlyList<PluginCandidate> _candidates = [];
    private IReadOnlyList<PluginDuplicate> _duplicates = [];

    public string PluginsFolder => PluginFolders.NormalizeNotesRoot(settings.NotesRoot) is { } notes
        ? new PluginPlace(PluginScope.Root, notes).PluginsFolder
        : string.Empty;

    /// <summary>The notes folder as it is now, in the form places use. Null if there is none.</summary>
    internal string? NotesRoot => PluginFolders.NormalizeNotesRoot(settings.NotesRoot);

    public string? NotesFolderAtLoad { get; private set; }

    public bool NotesFolderChanged =>
        _discovered && !string.Equals(NotesFolderAtLoad, NotesRoot, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<PluginInfo> Plugins { get; private set; } = [];

    /// <summary>The plugins that can be called, in the order they are called.</summary>
    internal IReadOnlyList<LoadedPlugin> Active { get; set; } = [];

    public IReadOnlyList<PluginCandidate> Discover()
    {
        if (_discovered)
            return _candidates;
        _discovered = true;

        NotesFolderAtLoad = NotesRoot;
        EmptyPageCache();

        // Nothing is made in the notes folder: someone who wants a plugin there makes its plugins folder themselves.
        // Nothing is run here either: DLLs are only read as data and the folders' contents are hashed.
        var places = PluginDiscovery.Find(settings.NotesRoot, skipped => log.Info("Couldn't look for plugins in " + skipped));
        _folders = PluginLoader.ListFolders(places);
        var found = _folders
            .Select(x => PluginLoader.Discover(x.Folder, x.Place, approvals))
            .OfType<PluginCandidate>()
            .ToList();

        // A plugin installed again below a place that has it isn't a second plugin: the copy that reaches furthest is used,
        // so nobody is asked about the other.
        _duplicates = PluginDuplicates.Find(found);
        var notUsed = _duplicates.Select(x => Normalize(x.NotUsed.FolderPath)).ToHashSet(PathComparer);
        _candidates = found.Where(x => !notUsed.Contains(Normalize(x.FolderPath))).ToList();
        foreach (var duplicate in _duplicates)
            log.Info($"{duplicate.Name} is installed in {duplicate.Kept.Place.Describe(NotesFolderAtLoad)} and again in {duplicate.NotUsed.Place.Describe(NotesFolderAtLoad)}. The first is used; the second is not.");

        return _candidates;
    }

    public IReadOnlyList<PluginDuplicate> Duplicates => _duplicates;

    public void Load() => Load(Discover().Where(x => !x.NeedsAnswer).Select(x => x.FolderPath).ToList());

    public void Load(IReadOnlyCollection<string> allowedFolders)
    {
        if (_loaded)
            return;
        _loaded = true;

        var candidates = Discover();
        var allowed = new HashSet<string>(allowedFolders.Select(Normalize), PathComparer);

        string? WhyNot(string folder)
        {
            var key = Normalize(folder);
            var candidate = candidates.FirstOrDefault(x => PathComparer.Equals(Normalize(x.FolderPath), key));
            if (candidate is null || !allowed.Contains(key))
                return candidate?.State == ApprovalState.Changed
                    ? "This plugin has changed since you last allowed it, and you didn't allow it at start-up. Jot asks again next time it starts."
                    : "You didn't allow this plugin at start-up. Jot asks again next time it starts.";

            // Allowed means allowed as it was when it was looked at. If its files are not what was shown, it isn't loaded.
            if (candidate.Fingerprint is null)
                return "Jot couldn't read all of this plugin's files, so it can't say what the plugin would run. It was not loaded.";
            return PluginFingerprint.Of(folder) == candidate.Fingerprint
                ? null
                : "This plugin's files changed while Jot was starting, so it was not loaded. Jot asks again next time it starts.";
        }

        string? Instead(string folder)
        {
            var key = Normalize(folder);
            return _duplicates.FirstOrDefault(x => PathComparer.Equals(Normalize(x.NotUsed.FolderPath), key))?.Explain(NotesFolderAtLoad);
        }

        var result = PluginLoader.LoadAll(_folders, WhyNot, Instead);
        Plugins = result.All;
        Active = result.Active;

        foreach (var plugin in result.All.Where(x => x.Status is PluginStatus.Failed or PluginStatus.Refused))
            log.LoadFailure(plugin);
        foreach (var plugin in result.All.Where(x => x.Status == PluginStatus.NotAllowed))
            log.Info($"Not loaded: {plugin.FolderPath}. {plugin.Error}");
        if (result.All.Count > 0)
            log.Info($"Loaded {result.Active.Count} of {result.All.Count} plugin(s) found in {_folders.Select(x => x.Place.Path).Distinct().Count()} place(s) under {NotesFolderAtLoad}.");

        // Said every time, in the log where anyone who looks at what Jot did will see it.
        if (result.Active.Count > 0)
            log.Warning(UntrustedNotice);
    }

    /// <summary>A folder in one form, so two spellings of it are the same.</summary>
    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public async Task InitializeAsync()
    {
        Load();
        if (_initialized)
            return;
        _initialized = true;

        var started = Active;
        if (started.Count == 0)
            return;

        var outcomes = await Task.WhenAll(started.Select(InitializeOneAsync)).ConfigureAwait(false);

        // A plugin whose info changed: one that started, with the file types it offers, or one switched off.
        var changed = outcomes.Where(x => x.Info is not null).ToList();
        if (changed.Count == 0)
            return;

        // Both lists change in one go, so nothing sees a plugin that is listed as loaded but already switched off.
        var off = changed.Where(x => x.Off).Select(x => x.Plugin).ToHashSet();
        var replacements = changed.Select(x => (Old: x.Plugin.Info, New: x.Info!)).ToList();
        foreach (var x in changed)
            x.Plugin.Info = x.Info!;

        Plugins = Plugins.Select(x => replacements.FirstOrDefault(r => ReferenceEquals(r.Old, x)).New ?? x).ToList();
        Active = started.Where(x => !off.Contains(x)).ToList();
    }

    public IReadOnlyList<OfferedFileType> FileTypesFor(string folderFullPath)
    {
        var reach = EventReach.At(folderFullPath);
        var offered = new List<OfferedFileType>();
        foreach (var plugin in Active)
        {
            if (plugin.FileTypes.Count == 0 || !reach.Includes(plugin.Info.Place))
                continue;

            foreach (var type in plugin.FileTypes)
                offered.Add(new OfferedFileType(plugin.Info.Name, plugin.Key, type));
        }

        return offered;
    }

    /// <summary>The most a plugin may give for one new file. An empty file's template is tiny; this only stops a runaway.</summary>
    internal const int MaxNewFileBytes = 16 * 1024 * 1024;

    public async Task<NewFileContent> CreateFileAsync(OfferedFileType offered, CreateFileArgs e)
    {
        var plugin = Active.FirstOrDefault(x => x.Key == offered.PluginKey);
        if (plugin?.Files is not { } files || !plugin.FileTypes.Any(x => x.Id == e.TypeId))
            return new NewFileContent(null, $"{offered.PluginName} no longer offers \"{offered.Type.Name}\".");

        var folder = Path.Combine(e.ProjectPath, e.FolderPath);
        if (!EventReach.At(folder).Includes(plugin.Info.Place))
            return new NewFileContent(null, $"{plugin.Info.Name} can't make files in this folder.");

        byte[]? bytes = null;
        var result = await PluginCall.RunAsync(async ct => bytes = await files.CreateFileAsync(e, ct).ConfigureAwait(false), InitializeTimeout)
            .ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"It didn't answer within {InitializeTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => PluginLoader.Describe(result.Error!),
            _ when bytes is null => "It gave no content.",
            _ when bytes.Length > MaxNewFileBytes => $"It gave more than {MaxNewFileBytes / (1024 * 1024)} MB for an empty file.",
            _ => null,
        };
        if (problem is null)
            return new NewFileContent(bytes, null);

        log.Problem(plugin, nameof(IFileTypePlugin.CreateFileAsync), $"Making \"{offered.Type.Name}\": {problem}", result.Error);
        return new NewFileContent(null, $"{plugin.Info.Name} couldn't make the file. {problem}");
    }

    /// <summary>Where viewers' pages are kept while they are on show. Not in the notes folder, which is synced.</summary>
    internal string PageCacheFolder => Path.Combine(config.DataLocation, "viewer-pages");

    /// <summary>Pages left from a run that didn't close cleanly are of no use to anything.</summary>
    private void EmptyPageCache()
    {
        try
        {
            if (Directory.Exists(PageCacheFolder))
                Directory.Delete(PageCacheFolder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Info("Couldn't empty the folder of viewer pages: " + ex.Message);
        }
    }

    public async Task<string?> SavePageAsync(string html)
    {
        try
        {
            Directory.CreateDirectory(PageCacheFolder);
            var path = Path.Combine(PageCacheFolder, Guid.NewGuid().ToString("N") + ".html");

            // With a byte order mark, so the page is read as UTF-8 whatever it says about itself.
            await File.WriteAllTextAsync(path, html, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true)).ConfigureAwait(false);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Info("Couldn't save a viewer's page: " + ex.Message);
            return null;
        }
    }

    public void DiscardPage(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return;

        try
        {
            // Only a page of Jot's own: the path comes from outside this class.
            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(PageCacheFolder));
            if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), folder, StringComparison.OrdinalIgnoreCase))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Still in use, or gone: the next start empties the folder.
        }
    }

    /// <summary>The most a viewer may give for one page. A big workbook's table is a few megabytes; this only stops a runaway.</summary>
    internal const int MaxPageBytes = 16 * 1024 * 1024;

    public OfferedViewer? ViewerFor(string folderFullPath, string extension)
    {
        var reach = EventReach.At(folderFullPath);
        var wanted = extension.ToLowerInvariant();

        // Every plugin that reaches the folder is in it or above it, so a longer place path is a nearer one. The sort is
        // stable, so within one place the first loaded stays first.
        var viewer = Active
            .Where(x => x.ViewerExtensions.Contains(wanted) && reach.Includes(x.Info.Place))
            .OrderByDescending(x => x.Info.Place.Path.Length)
            .FirstOrDefault();

        return viewer is null ? null : new OfferedViewer(viewer.Info.Name, viewer.Key);
    }

    public bool IsTextFormat(string folderFullPath, string extension)
    {
        var reach = EventReach.At(folderFullPath);
        var wanted = extension.ToLowerInvariant();
        return Active.Any(x => x.TextExtensions.Contains(wanted) && reach.Includes(x.Info.Place));
    }

    /// <summary>How long a text format plugin gets to lay a file out for reading.</summary>
    private static readonly TimeSpan FormatTimeout = TimeSpan.FromSeconds(3);

    /// <summary>The most text a text format plugin may give back for one file.</summary>
    internal const int MaxFormattedChars = 4 * 1024 * 1024;

    /// <summary>The nearest text format plugin in reach of the folder that lists the extension (as a table extension, if asked).</summary>
    private LoadedPlugin? TextPluginFor(string folderFullPath, string wanted, bool asTable, bool asLevels = false)
    {
        var reach = EventReach.At(folderFullPath);
        return Active
            .Where(x => x.TextFormat is not null && (asLevels ? x.LevelExtensions : asTable ? x.TableExtensions : x.TextExtensions).Contains(wanted) && reach.Includes(x.Info.Place))
            .OrderByDescending(x => x.Info.Place.Path.Length)
            .FirstOrDefault();
    }

    public bool IsLevelFormat(string folderFullPath, string extension) => TextPluginFor(folderFullPath, extension.ToLowerInvariant(), asTable: false, asLevels: true) is not null;

    public bool IsTableFormat(string folderFullPath, string extension) => TextPluginFor(folderFullPath, extension.ToLowerInvariant(), asTable: true) is not null;

    public async Task<IReadOnlyList<IReadOnlyList<string>>?> ReadTableAsync(string folderFullPath, string extension, string text)
    {
        var wanted = extension.ToLowerInvariant();
        if (TextPluginFor(folderFullPath, wanted, asTable: true) is not { } plugin)
            return null;

        IReadOnlyList<IReadOnlyList<string>>? rows = null;
        var result = await PluginCall.RunAsync(_ =>
        {
            rows = plugin.TextFormat!.ReadTable(wanted, text);
            return Task.CompletedTask;
        }, FormatTimeout).ConfigureAwait(false);

        if (result.Outcome == CallOutcome.Completed)
            return rows;

        log.Problem(plugin, nameof(ITextFormatPlugin.ReadTable), $"Reading a {wanted} file as a table: " + (result.Outcome == CallOutcome.TimedOut
            ? $"It didn't answer within {FormatTimeout.TotalSeconds:0} seconds."
            : PluginLoader.Describe(result.Error!)), result.Error);
        return null;
    }

    public async Task<string?> WriteTableAsync(string folderFullPath, string extension, IReadOnlyList<IReadOnlyList<string>> rows, string original)
    {
        var wanted = extension.ToLowerInvariant();
        if (TextPluginFor(folderFullPath, wanted, asTable: true) is not { } plugin)
            return null;

        string? text = null;
        var result = await PluginCall.RunAsync(_ =>
        {
            text = plugin.TextFormat!.WriteTable(wanted, rows, original);
            return Task.CompletedTask;
        }, FormatTimeout).ConfigureAwait(false);

        if (result.Outcome == CallOutcome.Completed)
            return text;

        log.Problem(plugin, nameof(ITextFormatPlugin.WriteTable), $"Writing a {wanted} file from a table: " + (result.Outcome == CallOutcome.TimedOut
            ? $"It didn't answer within {FormatTimeout.TotalSeconds:0} seconds."
            : PluginLoader.Describe(result.Error!)), result.Error);
        return null;
    }

    public async Task<string?> FormatForReadingAsync(string folderFullPath, string extension, string text)
    {
        var reach = EventReach.At(folderFullPath);
        var wanted = extension.ToLowerInvariant();
        var plugin = Active
            .Where(x => x.TextFormat is not null && x.TextExtensions.Contains(wanted) && reach.Includes(x.Info.Place))
            .OrderByDescending(x => x.Info.Place.Path.Length)
            .FirstOrDefault();
        if (plugin is null)
            return null;

        string? formatted = null;
        var result = await PluginCall.RunAsync(_ =>
        {
            formatted = plugin.TextFormat!.FormatForReading(wanted, text);
            return Task.CompletedTask;
        }, FormatTimeout).ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"It didn't answer within {FormatTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => PluginLoader.Describe(result.Error!),
            _ when formatted is not null && formatted.Length > MaxFormattedChars => $"Its answer is more than {MaxFormattedChars / (1024 * 1024)} million characters.",
            _ => null,
        };
        if (problem is null)
            return formatted;

        log.Problem(plugin, nameof(ITextFormatPlugin.FormatForReading), $"Laying out a {wanted} file: {problem}", result.Error);
        return null;
    }

    public async Task<ViewedPage> ViewAsync(OfferedViewer viewer, ViewFileArgs e)
    {
        var plugin = Active.FirstOrDefault(x => x.Key == viewer.PluginKey);
        if (plugin?.Viewer is not { } viewing || !plugin.ViewerExtensions.Contains(e.Extension.ToLowerInvariant()))
            return new ViewedPage(null, $"{viewer.PluginName} no longer shows {e.Extension} files.");

        var folder = Path.Combine(e.ProjectPath, e.FolderPath);
        if (!EventReach.At(folder).Includes(plugin.Info.Place))
            return new ViewedPage(null, $"{plugin.Info.Name} can't show files in this folder.");

        string? html = null;
        var result = await PluginCall.RunAsync(async ct => html = await viewing.ViewAsync(e, ct).ConfigureAwait(false), ViewTimeout)
            .ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"It didn't answer within {ViewTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => PluginLoader.Describe(result.Error!),
            _ when html is null => "It gave no page.",
            _ when System.Text.Encoding.UTF8.GetByteCount(html) > MaxPageBytes => $"Its page is more than {MaxPageBytes / (1024 * 1024)} MB.",
            _ => null,
        };
        if (problem is null)
            return new ViewedPage(html, null);

        log.Problem(plugin, nameof(IFileViewerPlugin.ViewAsync), $"Showing \"{e.FileName}\": {problem}", result.Error);
        return new ViewedPage(null, $"{plugin.Info.Name} couldn't show this file. {problem}");
    }

    private async Task<(LoadedPlugin Plugin, PluginInfo? Info, bool Off)> InitializeOneAsync(LoadedPlugin plugin)
    {
        var host = new PluginHost(plugin.Info.Name, plugin.Info.FolderPath, plugin.Info.Place, new PluginLogger(plugin.Info, log), config, settings, ui);

        var result = await PluginCall.RunAsync(ct => plugin.InitializeAsync(host, ct).AsTask(), InitializeTimeout)
            .ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"InitializeAsync didn't finish within {InitializeTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => "InitializeAsync failed: " + PluginLoader.Describe(result.Error!),
            _ => null,
        };
        if (problem is null)
            return await ReadCapabilitiesAsync(plugin).ConfigureAwait(false);

        return SwitchOff(plugin, nameof(Jot.Plugins.IJotPlugin.InitializeAsync), problem, result.Error);
    }

    /// <summary>
    /// Asks a file type plugin what it can make and a viewer plugin what it can show, as one that is both is asked both. A
    /// plugin that is neither is left as it is. One that fails either question is switched off whole.
    /// </summary>
    private async Task<(LoadedPlugin Plugin, PluginInfo? Info, bool Off)> ReadCapabilitiesAsync(LoadedPlugin plugin)
    {
        if (plugin.Files is null && plugin.Viewer is null && plugin.TextFormat is null)
            return (plugin, null, false);

        var info = plugin.Info;
        if (plugin.Files is not null)
        {
            var read = await ReadFileTypesAsync(plugin, info).ConfigureAwait(false);
            if (read.Off)
                return read;

            info = read.Info!;
        }

        if (plugin.Viewer is not null)
        {
            var read = await ReadViewerExtensionsAsync(plugin, info).ConfigureAwait(false);
            if (read.Off)
                return read;

            info = read.Info!;
        }

        if (plugin.TextFormat is not null)
        {
            var read = await ReadTextExtensionsAsync(plugin, info).ConfigureAwait(false);
            if (read.Off)
                return read;

            info = read.Info!;
        }

        return (plugin, info, false);
    }

    /// <summary>Asks a text format plugin which extensions are text, and keeps the ones that pass the checks.</summary>
    private async Task<(LoadedPlugin Plugin, PluginInfo? Info, bool Off)> ReadTextExtensionsAsync(LoadedPlugin plugin, PluginInfo info)
    {
        IReadOnlyList<string?>? listed = null;
        IReadOnlyList<string?>? tables = null;
        IReadOnlyList<string?>? levels = null;
        var result = await PluginCall.RunAsync(_ =>
        {
            listed = plugin.TextFormat!.Extensions;
            tables = plugin.TextFormat.TableExtensions;
            levels = plugin.TextFormat.LevelExtensions;
            return Task.CompletedTask;
        }, InitializeTimeout).ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"Extensions didn't answer within {InitializeTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => "Extensions failed: " + PluginLoader.Describe(result.Error!),
            _ => null,
        };
        if (problem is not null)
            return SwitchOff(plugin, nameof(ITextFormatPlugin.Extensions), problem, result.Error);

        var (valid, dropped) = ViewerCheck.Check(listed);
        foreach (var reason in dropped)
            log.FromPlugin(plugin.Info, LogLevel.Warning, "Text format extension " + reason + ".", null);

        plugin.TextExtensions = valid;

        // A table format is a text format too: only the ones the plugin also listed as text count.
        var (tableValid, _) = ViewerCheck.Check(tables);
        plugin.TableExtensions = tableValid.Where(valid.Contains).ToList();
        var (levelValid, _) = ViewerCheck.Check(levels);
        plugin.LevelExtensions = levelValid.Where(valid.Contains).ToList();
        return (plugin, info with { TextExtensions = valid }, false);
    }

    /// <summary>Asks a viewer plugin what it can show, and keeps the extensions that pass the checks.</summary>
    private async Task<(LoadedPlugin Plugin, PluginInfo? Info, bool Off)> ReadViewerExtensionsAsync(LoadedPlugin plugin, PluginInfo info)
    {
        IReadOnlyList<string?>? listed = null;
        var result = await PluginCall.RunAsync(_ =>
        {
            listed = plugin.Viewer!.Extensions;
            return Task.CompletedTask;
        }, InitializeTimeout).ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"Extensions didn't answer within {InitializeTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => "Extensions failed: " + PluginLoader.Describe(result.Error!),
            _ => null,
        };
        if (problem is not null)
            return SwitchOff(plugin, nameof(IFileViewerPlugin.Extensions), problem, result.Error);

        var (valid, dropped) = ViewerCheck.Check(listed);
        foreach (var reason in dropped)
            log.FromPlugin(plugin.Info, LogLevel.Warning, "Viewer extension " + reason + ".", null);

        plugin.ViewerExtensions = valid;
        return (plugin, info with { ViewerExtensions = valid }, false);
    }

    /// <summary>Asks a file type plugin what it can make, and keeps the types that pass the checks.</summary>
    private async Task<(LoadedPlugin Plugin, PluginInfo? Info, bool Off)> ReadFileTypesAsync(LoadedPlugin plugin, PluginInfo info)
    {
        var files = plugin.Files!;

        IReadOnlyList<NewFileType?>? listed = null;
        var result = await PluginCall.RunAsync(_ =>
        {
            listed = files.FileTypes;
            return Task.CompletedTask;
        }, InitializeTimeout).ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"FileTypes didn't answer within {InitializeTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => "FileTypes failed: " + PluginLoader.Describe(result.Error!),
            _ => null,
        };
        if (problem is not null)
            return SwitchOff(plugin, nameof(IFileTypePlugin.FileTypes), problem, result.Error);

        var (valid, dropped) = FileTypeCheck.Check(listed);
        foreach (var reason in dropped)
            log.FromPlugin(plugin.Info, LogLevel.Warning, "File type " + reason + ".", null);

        plugin.FileTypes = valid;
        return (plugin, info with { FileTypes = valid }, false);
    }

    private (LoadedPlugin Plugin, PluginInfo? Info, bool Off) SwitchOff(LoadedPlugin plugin, string where, string problem, Exception? error)
    {
        log.Problem(plugin, where, problem + " The plugin is switched off until Jot is restarted.", error);
        plugin.FileTypes = [];
        plugin.ViewerExtensions = [];
        plugin.TextExtensions = [];
        plugin.TableExtensions = [];
        plugin.LevelExtensions = [];
        return (plugin, plugin.Info with { Status = PluginStatus.Failed, Error = problem, Hooks = [], FileTypes = [], ViewerExtensions = [], TextExtensions = [] }, true);
    }
}
