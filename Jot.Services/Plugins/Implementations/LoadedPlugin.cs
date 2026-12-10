using Jot.Plugins;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// A plugin that was made, with the hooks it overrides worked out once so calling it can skip the rest. It is an
/// <see cref="IJotPlugin"/>, an <see cref="IFileTypePlugin"/>, an <see cref="IFileViewerPlugin"/>, an <see cref="ITextFormatPlugin"/>, or any mix.
/// </summary>
internal sealed class LoadedPlugin(object instance, string typeName, PluginInfo info)
{
    private readonly HashSet<string> _hooks = new(info.Hooks, StringComparer.Ordinal);
    private readonly IJotPlugin? _events = instance as IJotPlugin;

    /// <summary>The plugin as an event plugin. Only valid when <see cref="Overrides"/> says it overrides something.</summary>
    public IJotPlugin Instance => _events ?? throw new InvalidOperationException($"{TypeName} doesn't implement IJotPlugin.");

    /// <summary>The plugin as a file type plugin, or null if it isn't one.</summary>
    public IFileTypePlugin? Files { get; } = instance as IFileTypePlugin;

    /// <summary>The plugin as a file viewer plugin, or null if it isn't one.</summary>
    public IFileViewerPlugin? Viewer { get; } = instance as IFileViewerPlugin;

    /// <summary>The plugin as a text format plugin, or null if it isn't one.</summary>
    public ITextFormatPlugin? TextFormat { get; } = instance as ITextFormatPlugin;

    /// <summary>The plugin's class. Together with its folder it tells apart two plugins in one DLL.</summary>
    public string TypeName { get; } = typeName;

    /// <summary>Names this plugin: its folder and its class.</summary>
    public string Key => PluginKey.Of(Info.FolderPath, TypeName);

    /// <summary>What Jot knows about it. Replaced once it has started, with the file types it offers.</summary>
    public PluginInfo Info { get; set; } = info;

    /// <summary>The file types it offers that passed the checks, in the order it listed them. Set after it starts.</summary>
    public IReadOnlyList<NewFileType> FileTypes { get; set; } = [];

    /// <summary>The extensions it shows that passed the checks, in lower case. Set after it starts.</summary>
    public IReadOnlyList<string> ViewerExtensions { get; set; } = [];

    /// <summary>The extensions it says are text that passed the checks, in lower case. Set after it starts.</summary>
    public IReadOnlyList<string> TextExtensions { get; set; } = [];

    /// <summary>The extensions among those whose files are tables of cells. Set after it starts.</summary>
    public IReadOnlyList<string> TableExtensions { get; set; } = [];

    /// <summary>The extensions among those whose files are shown with a colour for each level of indentation. Set after it starts.</summary>
    public IReadOnlyList<string> LevelExtensions { get; set; } = [];

    private readonly object _gate = new();
    private int _strikes;
    private DateTime _benchedUntilUtc;

    /// <summary>True while the plugin is being left out of "before" hooks because it keeps not answering.</summary>
    public bool IsBenched(DateTime nowUtc)
    {
        lock (_gate)
            return nowUtc < _benchedUntilUtc;
    }

    /// <summary>It answered a "before" hook in time. Its record is clean again.</summary>
    public void AnsweredInTime()
    {
        lock (_gate)
        {
            _strikes = 0;
            _benchedUntilUtc = default;
        }
    }

    /// <summary>
    /// It didn't answer a "before" hook in time, or the user stopped waiting for it. After <paramref name="strikes"/> in
    /// a row it is benched for <paramref name="benchFor"/>, and one more miss after that benches it again at once.
    /// </summary>
    /// <returns>True if this miss benched it.</returns>
    public bool DidNotAnswer(DateTime nowUtc, int strikes, TimeSpan benchFor)
    {
        lock (_gate)
        {
            if (++_strikes < strikes)
                return false;

            _benchedUntilUtc = nowUtc + benchFor;
            return true;
        }
    }

    /// <summary>True if the plugin overrides the hook, given as <c>nameof(IJotPlugin.NoteSavingAsync)</c>.</summary>
    public bool Overrides(string hook) => _hooks.Contains(hook);

    /// <summary>Calls <c>InitializeAsync</c>, once even for a class that is more than one kind of plugin.</summary>
    public ValueTask InitializeAsync(IJotHost host, CancellationToken ct) =>
        _events is not null ? _events.InitializeAsync(host, ct)
        : Files is not null ? Files.InitializeAsync(host, ct)
        : Viewer is not null ? Viewer.InitializeAsync(host, ct)
        : TextFormat!.InitializeAsync(host, ct);
}

/// <summary>How a plugin class is named in a list of file types.</summary>
internal static class PluginKey
{
    public static string Of(string folderPath, string typeName) => folderPath + "|" + typeName;
}
