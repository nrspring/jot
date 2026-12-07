namespace Jot.Plugins;

/// <summary>
/// A plugin. Jot finds every public, non-abstract class with a public parameterless constructor that implements
/// this, in the DLL <c>plugins\Name\Name.dll</c>, and makes one of each at startup.
/// <para>
/// <b>Plugins are not sandboxed.</b> A plugin is ordinary code running inside Jot with full access to the user's files
/// and computer. Jot loads one from a notes, project or folder <c>plugins</c> folder only after the user has allowed
/// it when Jot starts, and asks again if its files change, but an allowed plugin is trusted completely. Only write
/// plugins for people who will trust them, and only install ones you trust.
/// </para>
/// <para>
/// Every hook has an empty default body, so a plugin overrides only the ones it cares about. Hooks are always
/// called on a background thread, never the UI thread: don't touch Avalonia types. The <see cref="CancellationToken"/>
/// is cancelled when Jot stops waiting; honour it, because a plugin that ignores it keeps running but is no longer
/// listened to.
/// </para>
/// <para>
/// Hooks come in three kinds. Notifications say something happened. "Before" hooks (named like
/// <see cref="NoteSavingAsync"/>) are asked first and can return a <see cref="Veto"/> to stop the action; they
/// get 5 seconds, and a throw or a timeout counts as no objection. "After" hooks say the action happened.
/// </para>
/// <para>
/// A plugin that writes files itself raises none of these events: they are about what is done inside Jot.
/// </para>
/// </summary>
public interface IJotPlugin
{
    /// <summary>Shown in Administration. Keep it the same between releases of the plugin.</summary>
    string Name { get; }

    /// <summary>Called once, right after the plugin is made. Keep it short.</summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    #region Notifications

    /// <summary>Jot has finished starting.</summary>
    ValueTask JotStartedAsync(JotStartedArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>Jot is shutting down. Jot waits for this, for at most 3 seconds across all plugins.</summary>
    ValueTask JotClosingAsync(JotClosingArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The user went into a project.</summary>
    ValueTask ProjectOpenedAsync(ProjectArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The user left a project.</summary>
    ValueTask ProjectClosedAsync(ProjectArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The user selected a folder in the project tree.</summary>
    ValueTask FolderOpenedAsync(FolderArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The user selected a note, or any other file, to view or edit.</summary>
    ValueTask NoteOpenedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The user went from a note to something else.</summary>
    ValueTask NoteClosedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    #endregion

    #region "Before" hooks: return null to allow, or a Veto to stop the action

    /// <summary>A note is about to be made, or a file imported.</summary>
    ValueTask<Veto?> NoteCreatingAsync(NoteCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    /// <summary>
    /// A note is about to be written, by the user or by autosave (<see cref="NoteSavingArgs.IsAutosave"/>). A veto
    /// leaves the edits in the editor and shows the reason as a save error.
    /// </summary>
    ValueTask<Veto?> NoteSavingAsync(NoteSavingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    /// <summary>A note is about to be given a new title (its file keeps its name).</summary>
    ValueTask<Veto?> NoteRenamingAsync(NoteRenamingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    /// <summary>A note or folder is about to be moved to another folder, or a folder renamed.</summary>
    ValueTask<Veto?> NoteMovingAsync(NoteMovingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    /// <summary>A folder is about to be made.</summary>
    ValueTask<Veto?> FolderCreatingAsync(FolderCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    /// <summary>A project is about to be made.</summary>
    ValueTask<Veto?> ProjectCreatingAsync(ProjectCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    /// <summary>A project is about to be renamed.</summary>
    ValueTask<Veto?> ProjectRenamingAsync(ProjectRenamingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    #endregion

    #region "After" hooks

    /// <summary>A note was made, or a file imported.</summary>
    ValueTask NoteCreatedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>Jot wrote a note. Only saves made inside Jot count, not changes made by other programs.</summary>
    ValueTask NoteUpdatedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>A note was given a new title.</summary>
    ValueTask NoteRenamedAsync(NoteRenamedArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>A note or folder was moved to another folder, or a folder was renamed.</summary>
    ValueTask NoteMovedAsync(NoteMovedArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>A folder was made.</summary>
    ValueTask FolderCreatedAsync(FolderArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>A project was made.</summary>
    ValueTask ProjectCreatedAsync(ProjectArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>A project was renamed.</summary>
    ValueTask ProjectRenamedAsync(ProjectRenamedArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    #endregion
}
