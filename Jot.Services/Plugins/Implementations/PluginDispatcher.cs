using System.Collections.Concurrent;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

internal sealed class PluginDispatcher(PluginCatalog catalog, PluginLog log, PluginActivity activity) : IPluginDispatcher
{
    /// <summary>How long a plugin gets to answer a "before" hook.</summary>
    public static readonly TimeSpan BeforeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long a queued call may run before its token is cancelled and the plugin's queue moves on.</summary>
    public static readonly TimeSpan QueuedTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long Jot waits for every plugin's <c>JotClosing</c>, all together.</summary>
    public static readonly TimeSpan ClosingWait = TimeSpan.FromSeconds(3);

    /// <summary>How long Jot waits on plugins before the footer says so. An answer that comes sooner is never shown.</summary>
    public static readonly TimeSpan ShowWaitAfter = TimeSpan.FromMilliseconds(400);

    /// <summary>How many "before" hooks in a row a plugin may miss (run out of time, or be skipped by the user) before it is benched.</summary>
    public const int StrikesBeforeBench = 2;

    /// <summary>How long a benched plugin is left out of "before" hooks. After that it is asked again.</summary>
    public static readonly TimeSpan BenchFor = TimeSpan.FromMinutes(5);

    // What the checks change, so they don't have to wait for the real times.
    internal TimeSpan AskLimit { get; init; } = BeforeTimeout;
    internal TimeSpan ShowAfter { get; init; } = ShowWaitAfter;
    internal TimeSpan BenchTime { get; init; } = BenchFor;
    internal Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

    private readonly ConcurrentDictionary<LoadedPlugin, PluginQueue> _queues = new();

    #region "Before"

    public ValueTask<PluginVeto?> NoteCreatingAsync(NoteCreatingArgs e) =>
        Ask(nameof(IJotPlugin.NoteCreatingAsync), "creating a note", e, static e => EventReach.At(Path.Combine(e.ProjectPath, e.ParentRelativePath)), static (p, a, ct) => p.NoteCreatingAsync(a, ct));

    public ValueTask<PluginVeto?> NoteSavingAsync(NoteSavingArgs e) =>
        Ask(nameof(IJotPlugin.NoteSavingAsync), "saving", e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteSavingAsync(a, ct));

    public ValueTask<PluginVeto?> NoteRenamingAsync(NoteRenamingArgs e) =>
        Ask(nameof(IJotPlugin.NoteRenamingAsync), "renaming a note", e, static e => EventReach.At(e.FullPath), static (p, a, ct) => p.NoteRenamingAsync(a, ct));

    public ValueTask<PluginVeto?> NoteMovingAsync(NoteMovingArgs e) =>
        Ask(nameof(IJotPlugin.NoteMovingAsync), "moving", e, static e => EventReach.At(e.FullPath, Path.Combine(e.ProjectPath, e.TargetFolderRelativePath)), static (p, a, ct) => p.NoteMovingAsync(a, ct));

    public ValueTask<PluginVeto?> FolderCreatingAsync(FolderCreatingArgs e) =>
        Ask(nameof(IJotPlugin.FolderCreatingAsync), "creating a folder", e, static e => EventReach.At(Path.Combine(e.ProjectPath, e.ParentRelativePath)), static (p, a, ct) => p.FolderCreatingAsync(a, ct));

    public ValueTask<PluginVeto?> ProjectCreatingAsync(ProjectCreatingArgs e) =>
        // The project has no folder yet, so this is for the plugins that are over every project: the notes folder's.
        Ask(nameof(IJotPlugin.ProjectCreatingAsync), "creating a project", e, _ => EventReach.At(catalog.NotesRoot), static (p, a, ct) => p.ProjectCreatingAsync(a, ct));

    public ValueTask<PluginVeto?> ProjectRenamingAsync(ProjectRenamingArgs e) =>
        Ask(nameof(IJotPlugin.ProjectRenamingAsync), "renaming a project", e, static e => EventReach.At(e.ProjectPath), static (p, a, ct) => p.ProjectRenamingAsync(a, ct));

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
    private ValueTask<PluginVeto?> Ask<TArgs>(string hook, string action, TArgs args, Func<TArgs, EventReach> reach, Func<IJotPlugin, TArgs, CancellationToken, ValueTask<Veto?>> call)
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

        return any ? AskAllAsync(hook, action, args, reach(args), call) : default;
    }

    /// <summary>
    /// Asks every plugin that overrides the hook and is in reach, all at once, so the wait is the slowest one rather
    /// than the sum. The first veto in load order wins, as it would if they were asked one at a time. If it takes more
    /// than a moment the footer says who is being waited for, and lets the user stop waiting.
    /// </summary>
    private async ValueTask<PluginVeto?> AskAllAsync<TArgs>(string hook, string action, TArgs args, EventReach reach, Func<IJotPlugin, TArgs, CancellationToken, ValueTask<Veto?>> call)
    {
        var now = Clock();
        var asked = new List<LoadedPlugin>();
        foreach (var plugin in catalog.Active)
        {
            // A plugin is only asked about what is in its own place: it can't veto what it can't see. One that has been
            // missing its answers is left out for a while, so it doesn't hold up every save.
            if (plugin.Overrides(hook) && reach.Includes(plugin.Info.Place) && !plugin.IsBenched(now))
                asked.Add(plugin);
        }

        if (asked.Count == 0)
            return null;

        // Not disposed: the answers still being waited for when a veto comes back early may yet look at it.
        var skip = new CancellationTokenSource();
        var wait = new PluginWait(action, asked.Select(x => x.Info.Name), () => skip.Cancel());
        var answers = asked.Select(x => AskOneAsync(x, hook, args, call, wait, skip.Token)).ToList();

        async Task<PluginVeto?> FirstVetoAsync()
        {
            for (var i = 0; i < asked.Count; i++)
            {
                if (await answers[i].ConfigureAwait(false) is { } veto)
                {
                    var reason = string.IsNullOrWhiteSpace(veto.Reason) ? "It said no, without giving a reason." : veto.Reason.Trim();
                    return new PluginVeto(asked[i].Info.Name, reason);
                }
            }

            return null;
        }

        var resolving = FirstVetoAsync();
        using (var quick = new CancellationTokenSource())
        {
            var shown = Task.Delay(ShowAfter, quick.Token);
            var first = await Task.WhenAny(resolving, shown).ConfigureAwait(false);
            quick.Cancel();
            if (first == resolving)
                return await resolving.ConfigureAwait(false);
        }

        activity.Begin(wait);
        try
        {
            return await resolving.ConfigureAwait(false);
        }
        finally
        {
            activity.End(wait);
        }
    }

    /// <summary>Asks one plugin. Never throws: a plugin that throws, or doesn't answer, is no objection.</summary>
    private async Task<Veto?> AskOneAsync<TArgs>(LoadedPlugin plugin, string hook, TArgs args, Func<IJotPlugin, TArgs, CancellationToken, ValueTask<Veto?>> call, PluginWait wait, CancellationToken stopWaiting)
    {
        Veto? veto = null;
        var running = PluginCall.RunAsync(async ct => veto = await call(plugin.Instance, args, ct).ConfigureAwait(false), AskLimit);

        CallResult result;
        var skipped = false;
        try
        {
            result = await running.WaitAsync(stopWaiting).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The user stopped waiting. The plugin is left to finish or run out of time on its own.
            skipped = true;
            result = new CallResult(CallOutcome.TimedOut);
        }

        wait.Answered(plugin.Info.Name);
        activity.Changed(wait);

        switch (result.Outcome)
        {
            case CallOutcome.Completed:
                plugin.AnsweredInTime();
                return veto;

            case CallOutcome.Failed:
                log.Problem(plugin, hook, PluginLoader.Describe(result.Error!) + " The action went ahead.", result.Error);
                return null;

            default:
                var limit = Spoken(AskLimit);
                log.Problem(plugin, hook, skipped
                    ? "You stopped waiting for it, so the action went ahead."
                    : $"Didn't answer within {limit}, so the action went ahead.");

                var benched = plugin.DidNotAnswer(Clock(), StrikesBeforeBench, BenchTime);
                var name = plugin.Info.Name;
                var skipping = $"It will be skipped for {Spoken(BenchTime)}.";
                if (benched)
                    log.Problem(plugin, hook, $"Missed {StrikesBeforeBench} answers in a row, so it is skipped for {Spoken(BenchTime)}.", throttle: false);

                var said = skipped ? $"{name}: you stopped waiting for it." : $"{name} didn't answer within {limit}.";
                activity.Notify(name, $"{said} {(benched ? skipping : "Jot went ahead without it.")}");
                return null;
        }
    }

    /// <summary>A length of time as a person says it: "5 seconds", "5 minutes".</summary>
    private static string Spoken(TimeSpan time) =>
        time.TotalSeconds < 90 ? $"{time.TotalSeconds:0.#} seconds" : $"{time.TotalMinutes:0.#} minutes";

    private void Raise<TArgs>(string hook, TArgs args, Func<TArgs, EventReach> reachOf, Func<IJotPlugin, TArgs, CancellationToken, ValueTask<Report?>> call)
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

    private PluginQueue QueueFor(LoadedPlugin plugin) => _queues.GetOrAdd(plugin, static (p, a) => new PluginQueue(p, a.log, a.activity), (log, activity));
}
