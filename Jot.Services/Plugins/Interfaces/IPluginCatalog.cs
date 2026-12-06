using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Interfaces;

/// <summary>The plugins Jot found in the notes folder, in the projects, and in the folders inside them.</summary>
public interface IPluginCatalog
{
    /// <summary>
    /// The notes folder's own <c>plugins</c> folder, which holds the plugins that hear about every project: one
    /// subfolder per plugin, holding <c>Name\Name.dll</c>. Empty if no notes folder is set. It may not exist.
    /// Projects and the folders in them have their own <c>plugins</c> folders.
    /// </summary>
    string PluginsFolder { get; }

    /// <summary>The notes folder the plugins were looked for under, as a full path. Null before <see cref="Load"/>, or if none was set.</summary>
    string? NotesFolderAtLoad { get; }

    /// <summary>
    /// True once the notes folder has been changed since <see cref="Load"/>. The plugins of the new folder aren't
    /// loaded until Jot is restarted, and the ones loaded hear nothing about it.
    /// </summary>
    bool NotesFolderChanged { get; }

    /// <summary>
    /// What was found, one entry per plugin, in the order they are called: the notes folder's, then each project's
    /// with the folders inside it. Empty until <see cref="Load"/> has run.
    /// </summary>
    IReadOnlyList<PluginInfo> Plugins { get; }

    /// <summary>
    /// Looks for <c>plugins</c> folders in the notes folder, each project, and the folders inside the projects (to a
    /// fixed depth), and loads what it finds. Nothing is created. Runs once: later calls do nothing, because a plugin
    /// can't be unloaded and a changed one, or a new place, is picked up at the next start. A plugin that fails is
    /// recorded with its reason and skipped; this never throws.
    /// </summary>
    void Load();

    /// <summary>
    /// Hands each loaded plugin its <c>IJotHost</c> and calls its <c>InitializeAsync</c>, all at once, giving each 5
    /// seconds. A plugin that throws or runs out of time is switched off for this run and shown as failed in
    /// <see cref="Plugins"/>. Call after <see cref="Load"/>, once the notes folder is known, and before raising
    /// any event. Runs once: later calls do nothing. Never throws.
    /// </summary>
    Task InitializeAsync();
}
