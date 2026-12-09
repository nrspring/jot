namespace Jot.Services.Plugins.Implementations;

internal enum CallOutcome
{
    Completed,
    TimedOut,
    Failed,
}

/// <param name="Outcome">How the call ended.</param>
/// <param name="Error">The exception, when <paramref name="Outcome"/> is <see cref="CallOutcome.Failed"/>.</param>
internal readonly record struct CallResult(CallOutcome Outcome, Exception? Error = null);

/// <summary>Calls plugin code so that nothing it does can reach Jot: it can throw, or never come back.</summary>
internal static class PluginCall
{
    /// <summary>
    /// Runs <paramref name="call"/> on a thread-pool thread, never the caller's, so a plugin that blocks or does
    /// file I/O can't freeze the window. Waits for it for at most <paramref name="timeout"/>, and cancels the token it
    /// was given when that passes. A plugin that ignores the token keeps running, but nobody waits for it any more.
    /// Never throws.
    /// </summary>
    public static async Task<CallResult> RunAsync(Func<CancellationToken, Task> call, TimeSpan timeout)
    {
        var cts = new CancellationTokenSource(timeout);
        var task = Task.Run(() => call(cts.Token));
        var abandoned = false;
        try
        {
            await task.WaitAsync(timeout).ConfigureAwait(false);
            return new CallResult(CallOutcome.Completed);
        }
        catch (TimeoutException)
        {
            // The wait and the token run out together, so the plugin can have finished (or been cancelled) in the
            // instant between the two. Say what actually happened, and only treat a call still running as abandoned.
            if (task.IsCompletedSuccessfully)
                return new CallResult(CallOutcome.Completed);

            if (task.IsFaulted)
                return new CallResult(CallOutcome.Failed, task.Exception!.GetBaseException());

            abandoned = !task.IsCompleted;
            return new CallResult(CallOutcome.TimedOut);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // The plugin gave up when its token was cancelled, which is the timeout.
            return new CallResult(CallOutcome.TimedOut);
        }
        catch (Exception ex)
        {
            return new CallResult(CallOutcome.Failed, ex);
        }
        finally
        {
            if (abandoned)
            {
                // The plugin may still be using the token, so it isn't disposed. If it fails later, nobody is
                // listening: mark the failure as seen so it doesn't surface as an unobserved task exception.
                _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            else
            {
                cts.Dispose();
            }
        }
    }
}
