using Jot.Plugins;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Interfaces;

/// <summary>
/// What the screens call to tell plugins what is happening. Plugin code never runs on the caller's thread.
/// <para>
/// A "before" method (<c>…ingAsync</c>) asks each plugin that overrides the hook, all at once, and returns the
/// first <see cref="PluginVeto"/> in load order, or null if none objected. Each plugin gets 5 seconds; one that throws
/// or doesn't answer in time counts as no objection. A plugin that misses two answers in a row is left out of these
/// calls for 5 minutes. While it waits, <see cref="IPluginActivity"/> says so, and the user can stop waiting. Await
/// it, then do the action only if it returned null. With no plugin overriding the hook it completes at once, without
/// allocating.
/// </para>
/// <para>
/// The other methods return straight away. The call is queued for each plugin that overrides the hook, and runs in
/// the background, in order for that plugin. Nothing a plugin does can hold the caller up or reach it.
/// </para>
/// </summary>
public interface IPluginDispatcher
{
    #region "Before": ask, then act only if null comes back

    ValueTask<PluginVeto?> NoteCreatingAsync(NoteCreatingArgs e);

    ValueTask<PluginVeto?> NoteSavingAsync(NoteSavingArgs e);

    ValueTask<PluginVeto?> NoteRenamingAsync(NoteRenamingArgs e);

    ValueTask<PluginVeto?> NoteMovingAsync(NoteMovingArgs e);

    ValueTask<PluginVeto?> FolderCreatingAsync(FolderCreatingArgs e);

    ValueTask<PluginVeto?> ProjectCreatingAsync(ProjectCreatingArgs e);

    ValueTask<PluginVeto?> ProjectRenamingAsync(ProjectRenamingArgs e);

    #endregion

    #region Notifications

    void JotStarted(JotStartedArgs e);

    void ProjectOpened(ProjectArgs e);

    void ProjectClosed(ProjectArgs e);

    void FolderOpened(FolderArgs e);

    void NoteOpened(NoteArgs e);

    void NoteClosed(NoteArgs e);

    /// <summary>
    /// Tells plugins Jot is closing, and waits for them, for at most 3 seconds across all of them. Calls already
    /// queued for a plugin run first. After this the queues take no more events.
    /// </summary>
    Task JotClosingAsync(JotClosingArgs e);

    #endregion

    #region "After": it happened

    void NoteCreated(NoteArgs e);

    void NoteUpdated(NoteArgs e);

    void NoteRenamed(NoteRenamedArgs e);

    void NoteMoved(NoteMovedArgs e);

    void FolderCreated(FolderArgs e);

    void ProjectCreated(ProjectArgs e);

    void ProjectRenamed(ProjectRenamedArgs e);

    #endregion
}
