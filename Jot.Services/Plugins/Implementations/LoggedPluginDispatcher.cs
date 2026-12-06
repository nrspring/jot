using Jot.Plugins;
using Jot.Services.Logging;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// Wraps the plugin dispatcher and writes to the app log what it is told that the file operations don't already
/// cover: projects, folders and notes opened and closed, and any action a plugin stopped. The rest goes straight
/// through, so it works the same with or without it, and plugins are not slowed down by it.
/// </summary>
internal sealed class LoggedPluginDispatcher(IPluginDispatcher inner, IAppLog log) : IPluginDispatcher
{
    #region "Before": only a veto is worth a line

    public ValueTask<PluginVeto?> NoteCreatingAsync(NoteCreatingArgs e) =>
        Vetoed(inner.NoteCreatingAsync(e), e.ProjectName, $"creating {(e.Source == NoteSource.Imported ? "import of " : "note ")}\"{e.Title}\"");

    public ValueTask<PluginVeto?> NoteSavingAsync(NoteSavingArgs e) =>
        Vetoed(inner.NoteSavingAsync(e), e.ProjectName, $"saving {e.RelativePath}{(e.IsAutosave ? " (autosave)" : string.Empty)}");

    public ValueTask<PluginVeto?> NoteRenamingAsync(NoteRenamingArgs e) =>
        Vetoed(inner.NoteRenamingAsync(e), e.ProjectName, $"renaming {e.RelativePath} to \"{e.NewTitle}\"");

    public ValueTask<PluginVeto?> NoteMovingAsync(NoteMovingArgs e) =>
        Vetoed(inner.NoteMovingAsync(e), e.ProjectName, $"moving {e.RelativePath} to {e.TargetFolderRelativePath}");

    public ValueTask<PluginVeto?> FolderCreatingAsync(FolderCreatingArgs e) =>
        Vetoed(inner.FolderCreatingAsync(e), e.ProjectName, $"creating folder \"{e.DisplayName}\"");

    public ValueTask<PluginVeto?> ProjectCreatingAsync(ProjectCreatingArgs e) =>
        Vetoed(inner.ProjectCreatingAsync(e), null, $"creating project \"{e.DisplayName}\"");

    public ValueTask<PluginVeto?> ProjectRenamingAsync(ProjectRenamingArgs e) =>
        Vetoed(inner.ProjectRenamingAsync(e), e.ProjectName, $"renaming project to \"{e.NewName}\"");

    private async ValueTask<PluginVeto?> Vetoed(ValueTask<PluginVeto?> call, string? project, string what)
    {
        var veto = await call.ConfigureAwait(false);
        if (veto is not null)
            log.Warning($"{(project is null ? string.Empty : $"[{project}] ")}A plugin stopped {what}. {veto.Message}");
        return veto;
    }

    #endregion

    #region Notifications

    public void JotStarted(JotStartedArgs e) => inner.JotStarted(e);

    public void ProjectOpened(ProjectArgs e)
    {
        log.Info($"Opened project \"{e.ProjectName}\" ({e.ProjectPath})");
        inner.ProjectOpened(e);
    }

    public void ProjectClosed(ProjectArgs e)
    {
        log.Info($"Closed project \"{e.ProjectName}\"");
        inner.ProjectClosed(e);
    }

    public void FolderOpened(FolderArgs e)
    {
        log.Info($"[{e.ProjectName}] Opened folder {(e.RelativePath.Length == 0 ? "the project folder" : e.RelativePath)}");
        inner.FolderOpened(e);
    }

    public void NoteOpened(NoteArgs e)
    {
        log.Info($"[{e.ProjectName}] Opened {e.RelativePath}");
        inner.NoteOpened(e);
    }

    public void NoteClosed(NoteArgs e)
    {
        log.Info($"[{e.ProjectName}] Closed {e.RelativePath}");
        inner.NoteClosed(e);
    }

    public Task JotClosingAsync(JotClosingArgs e) => inner.JotClosingAsync(e);

    #endregion

    #region "After": the file operations are logged where they happen

    public void NoteCreated(NoteArgs e) => inner.NoteCreated(e);

    public void NoteUpdated(NoteArgs e) => inner.NoteUpdated(e);

    public void NoteRenamed(NoteRenamedArgs e) => inner.NoteRenamed(e);

    public void NoteMoved(NoteMovedArgs e) => inner.NoteMoved(e);

    public void FolderCreated(FolderArgs e) => inner.FolderCreated(e);

    public void ProjectCreated(ProjectArgs e) => inner.ProjectCreated(e);

    public void ProjectRenamed(ProjectRenamedArgs e) => inner.ProjectRenamed(e);

    #endregion
}
