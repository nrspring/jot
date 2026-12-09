using System.Threading.Channels;
using Jot.Plugins;

namespace Jot.Services.Plugins.Implementations;

/// <summary>One call waiting its turn. <paramref name="Done"/> is set when it has run, or been dropped.</summary>
internal sealed record QueueItem(string Hook, Func<CancellationToken, ValueTask<Report?>> Run, TimeSpan Timeout, TaskCompletionSource? Done = null);

/// <summary>
/// The calls waiting for one plugin. They run one at a time, in the order they were raised, so a plugin sees events
/// in the order they happened. One plugin being slow holds up only its own queue.
/// </summary>
internal sealed class PluginQueue
{
    public const int Capacity = 1000;

    private readonly LoadedPlugin _plugin;
    private readonly PluginLog _log;
    private readonly PluginActivity _activity;
    private readonly Channel<QueueItem> _channel;
    private int _dropped;

    public PluginQueue(LoadedPlugin plugin, PluginLog log, PluginActivity activity)
    {
        _plugin = plugin;
        _log = log;
        _activity = activity;
        _channel = Channel.CreateBounded<QueueItem>(
            new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            OnDropped);
        _ = Task.Run(PumpAsync);
    }

    /// <summary>Adds a call to the end. If the queue is full, the oldest call waiting is dropped instead. Never blocks.</summary>
    public void Enqueue(QueueItem item) => _channel.Writer.TryWrite(item);

    /// <summary>Takes no more calls. What is already waiting still runs.</summary>
    public void Complete() => _channel.Writer.TryComplete();

    private void OnDropped(QueueItem item)
    {
        item.Done?.TrySetResult();

        // Say so the first time and then now and then, so a plugin that is far behind doesn't fill the log.
        var count = Interlocked.Increment(ref _dropped);
        if (count == 1 || count % 100 == 0)
        {
            // Off this thread: dropping happens as an event is raised, which may be on the UI thread.
            var hook = item.Hook;
            _ = Task.Run(() => _log.Problem(_plugin, hook, $"The plugin is too far behind: {count} event(s) dropped so far, oldest first.", throttle: false));
        }
    }

    private async Task PumpAsync()
    {
        await foreach (var item in _channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                // What the plugin says it did is read only when it finished in time.
                Report? report = null;
                var result = await PluginCall.RunAsync(async ct => report = await item.Run(ct).ConfigureAwait(false), item.Timeout).ConfigureAwait(false);
                switch (result.Outcome)
                {
                    case CallOutcome.Completed:
                        if (report is not null)
                            _activity.Report(_plugin.Info.Name, report.What);
                        break;
                    case CallOutcome.TimedOut:
                        _log.Problem(_plugin, item.Hook, $"Didn't finish within {item.Timeout.TotalSeconds:0} seconds.");
                        break;
                    case CallOutcome.Failed:
                        _log.Problem(_plugin, item.Hook, PluginLoader.Describe(result.Error!), result.Error);
                        break;
                }
            }
            finally
            {
                item.Done?.TrySetResult();
            }
        }
    }
}
