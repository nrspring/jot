using Jot.Plugins;
using Jot.Services.Interfaces;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;
using Jot.Services.Settings.Interfaces;

namespace Jot.Services.Plugins.Implementations;

internal sealed class PluginCatalog(IAppConfig config, ISettingsService settings, IPluginUi ui, PluginLog log) : IPluginCatalog
{
    /// <summary>How long a plugin gets to finish <c>InitializeAsync</c>.</summary>
    public static readonly TimeSpan InitializeTimeout = TimeSpan.FromSeconds(5);

    private bool _loaded;
    private bool _initialized;

    public string PluginsFolder => PluginFolders.NormalizeNotesRoot(settings.NotesRoot) is { } notes
        ? new PluginPlace(PluginScope.Root, notes).PluginsFolder
        : string.Empty;

    /// <summary>The notes folder as it is now, in the form places use. Null if there is none.</summary>
    internal string? NotesRoot => PluginFolders.NormalizeNotesRoot(settings.NotesRoot);

    public string? NotesFolderAtLoad { get; private set; }

    public bool NotesFolderChanged =>
        _loaded && !string.Equals(NotesFolderAtLoad, NotesRoot, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<PluginInfo> Plugins { get; private set; } = [];

    /// <summary>The plugins that can be called, in the order they are called.</summary>
    internal IReadOnlyList<LoadedPlugin> Active { get; private set; } = [];

    public void Load()
    {
        if (_loaded)
            return;
        _loaded = true;

        NotesFolderAtLoad = NotesRoot;

        // Nothing is made in the notes folder: someone who wants a plugin there makes its plugins folder themselves.
        var places = PluginDiscovery.Find(settings.NotesRoot, skipped => log.Info("Couldn't look for plugins in " + skipped));
        var result = PluginLoader.LoadAll(places);
        Plugins = result.All;
        Active = result.Active;

        foreach (var plugin in result.All.Where(x => x.Status != PluginStatus.Loaded))
            log.LoadFailure(plugin);
        if (result.All.Count > 0)
            log.Info($"Loaded {result.Active.Count} of {result.All.Count} plugin(s) found in {places.Count(x => Directory.Exists(x.PluginsFolder))} place(s) under {NotesFolderAtLoad}.");
    }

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
            return await ReadFileTypesAsync(plugin).ConfigureAwait(false);

        return SwitchOff(plugin, nameof(Jot.Plugins.IJotPlugin.InitializeAsync), problem, result.Error);
    }

    /// <summary>Asks a file type plugin what it can make, and keeps the types that pass the checks. Any other plugin is left as it is.</summary>
    private async Task<(LoadedPlugin Plugin, PluginInfo? Info, bool Off)> ReadFileTypesAsync(LoadedPlugin plugin)
    {
        if (plugin.Files is not { } files)
            return (plugin, null, false);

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
        return (plugin, plugin.Info with { FileTypes = valid }, false);
    }

    private (LoadedPlugin Plugin, PluginInfo? Info, bool Off) SwitchOff(LoadedPlugin plugin, string where, string problem, Exception? error)
    {
        log.Problem(plugin, where, problem + " The plugin is switched off until Jot is restarted.", error);
        plugin.FileTypes = [];
        return (plugin, plugin.Info with { Status = PluginStatus.Failed, Error = problem, Hooks = [], FileTypes = [] }, true);
    }
}
