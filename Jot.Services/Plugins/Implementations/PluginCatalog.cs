using Jot.Plugins;
using Jot.Services.Interfaces;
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

        var failed = outcomes.Where(x => x.Info is not null).ToList();
        if (failed.Count == 0)
            return;

        // Both lists change in one go, so nothing sees a plugin that is listed as loaded but already switched off.
        var off = failed.Select(x => x.Plugin).ToHashSet();
        var replacements = failed.Select(x => (Old: x.Plugin.Info, New: x.Info!)).ToList();
        Plugins = Plugins.Select(x => replacements.FirstOrDefault(r => ReferenceEquals(r.Old, x)).New ?? x).ToList();
        Active = started.Where(x => !off.Contains(x)).ToList();
    }

    private async Task<(LoadedPlugin Plugin, PluginInfo? Info)> InitializeOneAsync(LoadedPlugin plugin)
    {
        var host = new PluginHost(plugin.Info.Name, plugin.Info.FolderPath, plugin.Info.Place, new PluginLogger(plugin.Info, log), config, settings, ui);

        var result = await PluginCall.RunAsync(ct => plugin.Instance.InitializeAsync(host, ct).AsTask(), InitializeTimeout)
            .ConfigureAwait(false);

        string? problem = result.Outcome switch
        {
            CallOutcome.TimedOut => $"InitializeAsync didn't finish within {InitializeTimeout.TotalSeconds:0} seconds.",
            CallOutcome.Failed => "InitializeAsync failed: " + PluginLoader.Describe(result.Error!),
            _ => null,
        };
        if (problem is null)
            return (plugin, null);

        log.Problem(plugin, nameof(Jot.Plugins.IJotPlugin.InitializeAsync), problem + " The plugin is switched off until Jot is restarted.", result.Error);
        return (plugin, plugin.Info with { Status = PluginStatus.Failed, Error = problem, Hooks = [] });
    }
}
