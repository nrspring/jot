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
/// Every hook has a default body that does nothing, so a plugin overrides only the ones it cares about. Hooks are always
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
/// <para>
/// Notifications and "after" hooks return a <see cref="Report"/> when the plugin did something, or null when it did
/// not. Jot shows the latest report in its footer, and lists every one from the session when the user points at it.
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
    ValueTask<Report?> JotStartedAsync(JotStartedArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>Jot is shutting down. Jot waits for this, for at most 3 seconds across all plugins.</summary>
    ValueTask<Report?> JotClosingAsync(JotClosingArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>The user went into a project.</summary>
    ValueTask<Report?> ProjectOpenedAsync(ProjectArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>The user left a project.</summary>
    ValueTask<Report?> ProjectClosedAsync(ProjectArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>The user selected a folder in the project tree.</summary>
    ValueTask<Report?> FolderOpenedAsync(FolderArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>The user selected a note, or any other file, to view or edit.</summary>
    ValueTask<Report?> NoteOpenedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>The user went from a note to something else.</summary>
    ValueTask<Report?> NoteClosedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;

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
    ValueTask<Report?> NoteCreatedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>Jot wrote a note. Only saves made inside Jot count, not changes made by other programs.</summary>
    ValueTask<Report?> NoteUpdatedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>A note was given a new title.</summary>
    ValueTask<Report?> NoteRenamedAsync(NoteRenamedArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>A note or folder was moved to another folder, or a folder was renamed.</summary>
    ValueTask<Report?> NoteMovedAsync(NoteMovedArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>A folder was made.</summary>
    ValueTask<Report?> FolderCreatedAsync(FolderArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>A project was made.</summary>
    ValueTask<Report?> ProjectCreatedAsync(ProjectArgs e, CancellationToken ct) => Report.Nothing;

    /// <summary>A project was renamed.</summary>
    ValueTask<Report?> ProjectRenamedAsync(ProjectRenamedArgs e, CancellationToken ct) => Report.Nothing;

    #endregion
}
