using System.Collections.Concurrent;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

internal sealed class PluginDispatcher(PluginCatalog catalog, PluginLog log) : IPluginDispatcher
{
    /// <summary>How long a plugin gets to answer a "before" hook.</summary>
    public static readonly TimeSpan BeforeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long a queued call may run before its token is cancelled and the plugin's queue moves on.</summary>
    public static readonly TimeSpan QueuedTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long Jot waits for every plugin's <c>JotClosing</c>, all together.</summary>
    public static readonly TimeSpan ClosingWait = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<LoadedPlugin, PluginQueue> _queues = new();

    #region "Before"

    public ValueTask<PluginVeto?> NoteCreatingAsync(NoteCreatingArgs e) =>
        Ask(nameof(IJotPlugin.NoteCreatingAsync), e, static e => EventReach.At(Path.Combine(e.ProjectPath, e.ParentRelativePath)), static (p, a, ct) => p.NoteCreatingAsync(a, ct));

    public ValueTask<PluginVeto?> NoteSavingAsync(NoteSavingArgs e) =>
        Ask(nameof(IJotPlugin.NoteSavingAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteSavingAsync(a, ct));

    public ValueTask<PluginVeto?> NoteRenamingAsync(NoteRenamingArgs e) =>
        Ask(nameof(IJotPlugin.NoteRenamingAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteRenamingAsync(a, ct));

    public ValueTask<PluginVeto?> NoteMovingAsync(NoteMovingArgs e) =>
        Ask(nameof(IJotPlugin.NoteMovingAsync), e, static e => EventReach.At(e.FullPath, Path.Combine(e.ProjectPath, e.TargetFolderRelativePath)), static (p, a, ct) => p.NoteMovingAsync(a, ct));

    public ValueTask<PluginVeto?> FolderCreatingAsync(FolderCreatingArgs e) =>
        Ask(nameof(IJotPlugin.FolderCreatingAsync), e, static e => EventReach.At(Path.Combine(e.ProjectPath, e.ParentRelativePath)), static (p, a, ct) => p.FolderCreatingAsync(a, ct));

    public ValueTask<PluginVeto?> ProjectCreatingAsync(ProjectCreatingArgs e) =>
        // The project has no folder yet, so this is for the plugins that are over every project: the notes folder's.
        Ask(nameof(IJotPlugin.ProjectCreatingAsync), e, _ => EventReach.At(catalog.NotesRoot), static (p, a, ct) => p.ProjectCreatingAsync(a, ct));

    public ValueTask<PluginVeto?> ProjectRenamingAsync(ProjectRenamingArgs e) =>
        Ask(nameof(IJotPlugin.ProjectRenamingAsync), e, static e => EventReach.At(e.ProjectPath), static (p, a, ct) => p.ProjectRenamingAsync(a, ct));

    #endregion

    #region Notifications

    public void JotStarted(JotStartedArgs e) =>
        Raise(nameof(IJotPlugin.JotStartedAsync), e, static _ => EventReach.Everyone, static (p, a, ct) => p.JotStartedAsync(a, ct));

    public void ProjectOpened(ProjectArgs e) =>
        Raise(nameof(IJotPlugin.ProjectOpenedAsync), e, static e => EventReach.At(e.ProjectPath), static (p, a, ct) => p.ProjectOpenedAsync(a, ct));

    public void ProjectClosed(ProjectArgs e) =>
        Raise(nameof(IJotPlugin.ProjectClosedAsync), e, static e => EventReach.At(e.ProjectPath), static (p, a, ct) => p.ProjectClosedAsync(a, ct));

    public void FolderOpened(FolderArgs e) =>
        Raise(nameof(IJotPlugin.FolderOpenedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.FolderOpenedAsync(a, ct));

    public void NoteOpened(NoteArgs e) =>
        Raise(nameof(IJotPlugin.NoteOpenedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteOpenedAsync(a, ct));

    public void NoteClosed(NoteArgs e) =>
        Raise(nameof(IJotPlugin.NoteClosedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteClosedAsync(a, ct));

    public async Task JotClosingAsync(JotClosingArgs e)
    {
        // Queued behind whatever each plugin still has waiting, so it sees the last events before this one.
        var finished = new List<Task>();
        foreach (var plugin in catalog.Active)
        {
            if (!plugin.Overrides(nameof(IJotPlugin.JotClosingAsync)))
                continue;

            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var instance = plugin.Instance;
            QueueFor(plugin).Enqueue(new QueueItem(nameof(IJotPlugin.JotClosingAsync), ct => instance.JotClosingAsync(e, ct), ClosingWait, done));
            finished.Add(done.Task);
        }

        if (finished.Count > 0)
        {
            try
            {
                await Task.WhenAll(finished).WaitAsync(ClosingWait).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                log.Info($"Closing: gave up waiting for plugins after {ClosingWait.TotalSeconds:0} seconds.");
            }
        }

        foreach (var queue in _queues.Values)
            queue.Complete();
    }

    #endregion

    #region "After"

    public void NoteCreated(NoteArgs e) =>
        Raise(nameof(IJotPlugin.NoteCreatedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteCreatedAsync(a, ct));

    public void NoteUpdated(NoteArgs e) =>
        Raise(nameof(IJotPlugin.NoteUpdatedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteUpdatedAsync(a, ct));

    public void NoteRenamed(NoteRenamedArgs e) =>
        Raise(nameof(IJotPlugin.NoteRenamedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteRenamedAsync(a, ct));

    public void NoteMoved(NoteMovedArgs e) =>
        Raise(nameof(IJotPlugin.NoteMovedAsync), e, static e => EventReach.At(e.FullPath, Path.Combine(e.ProjectPath, e.OldRelativePath)), static (p, a, ct) => p.NoteMovedAsync(a, ct));

    public void FolderCreated(FolderArgs e) =>
        Raise(nameof(IJotPlugin.FolderCreatedAsync), e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.FolderCreatedAsync(a, ct));

    public void ProjectCreated(ProjectArgs e) =>
        Raise(nameof(IJotPlugin.ProjectCreatedAsync), e, static e => EventReach.At(e.ProjectPath), static (p, a, ct) => p.ProjectCreatedAsync(a, ct));

    public void ProjectRenamed(ProjectRenamedArgs e) =>
        Raise(nameof(IJotPlugin.ProjectRenamedAsync), e, static e => EventReach.At(e.ProjectPath), static (p, a, ct) => p.ProjectRenamedAsync(a, ct));

    #endregion

    // The call is a static lambda that takes its arguments, so with no plugin interested nothing is allocated.
    // `reach` says whom the event is for; it only runs once some plugin overrides the hook.
    private ValueTask<PluginVeto?> Ask<TArgs>(string hook, TArgs args, Func<TArgs, EventReach> reach, Func<IJotPlugin, TArgs, CancellationToken, ValueTask<Veto?>> call)
    {
        var any = false;
        foreach (var plugin in catalog.Active)
        {
            if (plugin.Overrides(hook))
            {
                any = true;
                break;
            }
        }

        return any ? AskAllAsync(hook, args, reach(args), call) : default;
    }

    private async ValueTask<PluginVeto?> AskAllAsync<TArgs>(string hook, TArgs args, EventReach reach, Func<IJotPlugin, TArgs, CancellationToken, ValueTask<Veto?>> call)
    {
        foreach (var plugin in catalog.Active)
        {
            // A plugin is only asked about what is in its own place: it can't veto what it can't see.
            if (!plugin.Overrides(hook) || !reach.Includes(plugin.Info.Place))
                continue;

            Veto? veto = null;
            var result = await PluginCall.RunAsync(async ct => veto = await call(plugin.Instance, args, ct).ConfigureAwait(false), BeforeTimeout)
                .ConfigureAwait(false);

            switch (result.Outcome)
            {
                case CallOutcome.TimedOut:
                    log.Problem(plugin, hook, $"Didn't answer within {BeforeTimeout.TotalSeconds:0} seconds, so the action went ahead.");
                    break;
                case CallOutcome.Failed:
                    log.Problem(plugin, hook, PluginLoader.Describe(result.Error!) + " The action went ahead.", result.Error);
                    break;
                default:
                    if (veto is not null)
                    {
                        var reason = string.IsNullOrWhiteSpace(veto.Reason) ? "It said no, without giving a reason." : veto.Reason.Trim();
                        return new PluginVeto(plugin.Info.Name, reason);
                    }

                    break;
            }
        }

        return null;
    }

    private void Raise<TArgs>(string hook, TArgs args, Func<TArgs, EventReach> reachOf, Func<IJotPlugin, TArgs, CancellationToken, ValueTask> call)
    {
        EventReach? reach = null;
        foreach (var plugin in catalog.Active)
        {
            if (!plugin.Overrides(hook))
                continue;

            // Worked out once, and only if some plugin overrides the hook, so with none nothing is allocated.
            reach ??= reachOf(args);
            if (!reach.Value.Includes(plugin.Info.Place))
                continue;

            var instance = plugin.Instance;
            QueueFor(plugin).Enqueue(new QueueItem(hook, ct => call(instance, args, ct), QueuedTimeout));
        }
    }

    private PluginQueue QueueFor(LoadedPlugin plugin) => _queues.GetOrAdd(plugin, static (p, l) => new PluginQueue(p, l), log);
}
