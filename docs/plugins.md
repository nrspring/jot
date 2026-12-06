# Jot plugins: design spec

Status: built, all twelve steps of the build order. Plugins are found in the notes folder, in projects, and in
folders inside them, and each hears only what is at or below its place. The `plugins` folder is reserved and hidden,
Administration shows where each plugin is, and the sample plugin has been run at all three levels. Decisions here
were made in a design discussion; the "Out of scope" and "Open points" sections at the end say what was left alone
on purpose.

## Goal

Let a user drop DLLs into a `plugins` folder and have Jot hook them into the app. A `plugins` folder can sit in
the notes folder, in a project, or in any folder of a project, and a plugin only hears about what happens at or
below the place its `plugins` folder is in. A plugin is a .NET assembly with a class that implements `IJotPlugin`.
Jot finds it at startup and calls it when things happen (a note is created, a project is opened, the app starts),
and lets it **veto** some actions before they happen.

A plugin does its own work. If it wants to make a file, such as a Markdown note, it writes the file itself with
ordinary file I/O. Jot shows the file because it is in the notes folder. The only thing Jot offers in return is a
way to tell Jot to refresh what it shows, and a way to show a toast.

## Pieces

| Piece | Where | What it holds |
|---|---|---|
| `Jot.Plugins` (new project) | `Jot.Plugins/` | The contract only: `IJotPlugin`, `IJotHost`, event argument types, `Veto`. Targets `net11.0`. No packages, no Avalonia. Plugin authors reference this and nothing else of Jot's. |
| Plugin runtime | `Jot.Services/Plugins/` | Finding and loading plugins, calling them, timeouts, the background queue, logging. Registered in `RegisterServicesDependencies`. |
| App integration | `Jot.App` | View models `await` the "before" hooks and raise the "after" hooks. Administration shows a read-only list of plugins. `IJotHost` calls that touch the UI are marshalled to the UI thread here. |

`Jot.Services` and `Jot.App` reference `Jot.Plugins`. `Jot.Plugins` references nothing.

## Discovery and loading

- Folder: `<place>\plugins\<Name>\<Name>.dll`, with the plugin's own dependency DLLs beside it, where `<place>` is
  the notes folder, a project folder, or any folder inside a project (see "Places and scope"). Jot only looks at the
  DLL whose file name matches its folder name; other DLLs in the folder are dependencies and are never scanned for
  plugins. Jot's data folder (`IAppConfig.DataLocation`) is no longer searched; it keeps only settings and logs.
- Everything is found and loaded once, at startup: the notes folder first, then each project in alphabetical order
  with the folders inside it, and within one `plugins` folder alphabetically. That is also the order plugins are
  called in. There is no hot reload, no unloading and no watching of any folder. Adding, changing or removing a
  plugin, or changing the notes folder, takes effect on the next start.
- The same DLL put in two places is two plugins: two instances, each in its own load context, each with its own
  place and so its own scope.
- Each plugin DLL gets its own `AssemblyLoadContext`, resolving its dependencies from its own folder through
  `AssemblyDependencyResolver` (so a `.deps.json` is honoured if there is one). The context never loads
  `Jot.Plugins` itself: that assembly always comes from Jot, so `IJotPlugin` is the same type on both sides. A
  copy of `Jot.Plugins.dll` shipped inside a plugin folder is ignored.
- Every public, non-abstract class in the DLL that implements `IJotPlugin` and has a public parameterless
  constructor is instantiated once. A DLL may hold more than one.
- Anything that goes wrong while loading (not a managed assembly, missing dependency, no plugin class, a
  constructor that throws, incompatible contract version) marks that plugin as failed, records the error, and
  moves on. It never stops Jot starting.
- Plugins run with full trust inside the Jot process. There is no sandbox. The isolation above prevents
  dependency clashes and contains exceptions; it is not a security boundary. Only put DLLs you trust in a plugins
  folder. **Jot loads plugins from notes and project folders without asking.** Anyone who can put a DLL in a notes
  folder, for instance through a sync service, a shared drive or a copied or cloned project, can run code inside
  Jot. Administration lists where each plugin was found so it can be seen, and the open points mention a prompt.

### Contract versioning

`Jot.Plugins` has an assembly version. Its **major** number is the contract version.

- A plugin built against a newer major than Jot has is refused ("needs a newer Jot").
- A plugin built against the same major always loads. Within a major, changes are additive only: new events
  arrive as new default interface methods, so an old DLL keeps working and simply never overrides them.
- A plugin built against an older major is refused unless that major is still supported. Nothing is deprecated yet.

## Places and scope

A plugin's **place** is the folder that holds its `plugins` folder. Its **scope** follows from the place:

| Scope | Place | Example |
|---|---|---|
| Root | the notes folder (`IJotHost.NotesRoot`) | `D:\Notes\plugins\Backup\Backup.dll` |
| Project | a project folder | `D:\Notes\Work\plugins\Tagger\Tagger.dll` |
| Folder | any folder inside a project | `D:\Notes\Work\Meetings\plugins\Minutes\Minutes.dll` |

### The rule

A plugin is told about an event when **the event's path is at or below the plugin's place**. "At or below" is a
whole-folder test, so `D:\Notes2` is not inside `D:\Notes`, and on Windows the comparison ignores case. Each event
has one path, or two for a move:

| Event | Its path |
|---|---|
| `ProjectOpened`, `ProjectClosed`, `ProjectRenaming`, `ProjectRenamed`, `ProjectCreated` | the project folder |
| `ProjectCreating` | the notes folder (the project has no folder yet) |
| `FolderOpened`, `FolderCreated`, `NoteOpened`, `NoteClosed`, `NoteCreated`, `NoteUpdated`, `NoteRenamed`, `NoteSaving`, `NoteRenaming` | the folder or file |
| `FolderCreating`, `NoteCreating` | the folder it is going into |
| `NoteMoving` | the item's current path, and the folder it is going to; in scope if either is |
| `NoteMoved` | the item's old path and its new one; in scope if either is |
| `JotStarted`, `JotClosing` | none: **every plugin is told, wherever it is** |

What that gives, for the three scopes:

- **Startup and closing:** every plugin, at any level.
- **Project opened and closed:** root plugins hear about every project. A project plugin hears about its own project
  only. A folder plugin never does, because the project folder is above its place.
- **Folder opened:** a folder plugin hears when its folder, or any folder below it, is opened. A project plugin hears
  about any folder of its project. A root plugin hears about every folder.
- **Notes, folders and their vetoes:** the same rule. A folder plugin sees, and can veto, notes created, saved,
  renamed or moved in its folder and below; a project plugin, those in its project; a root plugin, all of them.
  A plugin is never asked to veto something outside its place, and a veto only ever applies to what it was asked
  about.
- **Creating a project:** root plugins only. A project plugin can't exist before its project does.

The dispatcher applies the rule before it queues or asks anyone, using the plugin's place and the event's path(s),
so a plugin is never called about something out of scope and the per-plugin queue only holds what it can see. The
"no plugin overrides this hook" fast path is checked first and is unchanged.

### Finding them

At startup, after the notes folder is known and before anything is initialized:

1. `<NotesRoot>\plugins` is the root `plugins` folder. Jot doesn't make it: create it yourself to put plugins there.
2. Each project is an ordinary subfolder of the notes folder (as today). Its `plugins` folder, if it has one, holds
   project plugins.
3. Each project's folder tree is walked, to a depth of 8 folders below the project, for folders named `plugins`.
   Each one holds folder plugins for the folder it sits in. The walk doesn't go into a `plugins` folder it has found,
   nor into hidden, system, dot-prefixed, `.assets` or link folders. A folder that can't be read is skipped and
   noted in the log.

Every plugin found, at any level, is then initialized together, within the usual 5 seconds (see "Starting plugins and
the host").

### The `plugins` folder is reserved

Jot treats a folder named `plugins` (any case) as machinery, not content:

- A `plugins` folder in the notes folder is **not a project**: the project scan skips it and never writes a settings
  file into it.
- Inside a project, `plugins` folders are **not shown in the folder tree**, and so can't be selected, opened, renamed
  or dragged, and their DLLs are never offered as importable files.
- Users can't make their own folder or project called `plugins`: New folder and New project refuse the name, as they
  do for any name Jot reserves. An existing folder of that name inside a project stops showing in the tree.

### Changing the notes folder

What was found is fixed for the run. After the notes folder is changed in Administration, the plugins of the new
folder are loaded on the next start. Until then the plugins from the old folder stay loaded, but their places are in
the old folder, so by the rule above they hear nothing about the new one, except startup and closing. Administration
says that a restart is needed when the folder changes.

### The `logs` folder is reserved

A folder called `logs` (any case) in the **notes folder** holds Jot's logs (see Logging). It is not a project: the
project scan skips it, it is never given a settings file, and New project and adopting a folder refuse the name
(`ProjectNaming.GetProjectProblem`, which adds this to the `plugins` rule). A `logs` folder *inside* a project is an
ordinary folder. An existing project that is called `logs` stops showing in the Projects list; nothing in it is
touched.

## The contract

All hooks are default interface methods, so a plugin overrides only the ones it cares about. All are async and
take a `CancellationToken`.

```csharp
namespace Jot.Plugins;

public interface IJotPlugin
{
    /// <summary>Shown in Administration. Should be stable between releases of the plugin.</summary>
    string Name { get; }

    /// <summary>Called once, right after the plugin is created. Keep it short.</summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    // Notifications: nothing to decide.
    ValueTask JotStartedAsync(JotStartedArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask JotClosingAsync(JotClosingArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask ProjectOpenedAsync(ProjectArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask ProjectClosedAsync(ProjectArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask FolderOpenedAsync(FolderArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask NoteOpenedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask NoteClosedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;

    // "Before" hooks: return null to allow, or a Veto to stop the action.
    ValueTask<Veto?> NoteCreatingAsync(NoteCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> NoteSavingAsync(NoteSavingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> NoteRenamingAsync(NoteRenamingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> NoteMovingAsync(NoteMovingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> FolderCreatingAsync(FolderCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> ProjectCreatingAsync(ProjectCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> ProjectRenamingAsync(ProjectRenamingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    // "After" hooks: the action happened.
    ValueTask NoteCreatedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask NoteUpdatedAsync(NoteArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask NoteRenamedAsync(NoteRenamedArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask NoteMovedAsync(NoteMovedArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask FolderCreatedAsync(FolderArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask ProjectCreatedAsync(ProjectArgs e, CancellationToken ct) => ValueTask.CompletedTask;
    ValueTask ProjectRenamedAsync(ProjectRenamedArgs e, CancellationToken ct) => ValueTask.CompletedTask;
}

/// <summary>A refusal. The reason is shown to the user, so write it for them.</summary>
public sealed record Veto(string Reason);

public enum PluginScope { Root, Project, Folder }

public interface IJotHost
{
    /// <summary>The folder holding the projects.</summary>
    string NotesRoot { get; }

    /// <summary>Jot's own settings folder.</summary>
    string DataFolder { get; }

    /// <summary>This plugin's folder. A good place for the plugin's own config and state.</summary>
    string PluginFolder { get; }

    /// <summary>Where this plugin was found: the notes folder, a project, or a folder inside a project.</summary>
    PluginScope Scope { get; }

    /// <summary>
    /// The folder the plugin's `plugins` folder is in, and so the folder it hears about. For a root plugin this is
    /// <see cref="NotesRoot"/>; it is the project or the folder for the other two.
    /// </summary>
    string ScopePath { get; }

    Version JotVersion { get; }

    /// <summary>
    /// Writes to Jot's <c>plugins.log</c>, tagged with this plugin's name and place. Never throws, and is safe to
    /// call from any thread. Don't log the text of the user's notes: the file sits in the notes folder.
    /// </summary>
    IPluginLogger Log { get; }

    /// <summary>Shows a short message in Jot. Safe to call from any thread.</summary>
    void Notify(string message);

    /// <summary>
    /// Re-reads the open project's folder tree, so files the plugin just made or changed appear. Does nothing if
    /// no project is open. Safe to call from any thread.
    /// </summary>
    void RefreshProject();

    /// <summary>
    /// Re-reads one folder of the open project. Does nothing if the folder isn't inside the open project.
    /// Safe to call from any thread.
    /// </summary>
    void RefreshFolder(string fullPath);
}
```

### Starting plugins and the host

- `IPluginCatalog.InitializeAsync()` gives each loaded plugin its own `IJotHost` and calls its `InitializeAsync`, all
  plugins at once, 5 seconds each. It runs after the notes folder is known and before any event is raised.
- A plugin that throws or runs out of time is **switched off for that run**: it is shown as Failed, with the reason,
  and never called again until Jot restarts. (A plugin that never got its host isn't safe to call.)
- `IJotHost` is built in `Jot.Services`, but what it does to the window goes through `IPluginUi`, a small interface
  Jot.App implements (`PluginUi`). The services can't reach the screens, and this keeps Avalonia out of them.
  `PluginUi` moves every call to the UI thread and swallows anything that goes wrong there, so a plugin can't take
  the app down through the host.
- `Notify` shows an Avalonia notification titled with the plugin's name. Blank messages are ignored and messages over
  500 characters are cut.
- `RefreshProject` and `RefreshFolder` re-read the open project's tree, keeping the same folders open and the same
  item selected. `RefreshFolder` only checks that the folder is inside the open project; it doesn't re-read just that
  folder. A relative path is ignored.
- A refresh from a plugin is not the same as the user's Refresh button: it doesn't save first (that would be a save the
  user didn't ask for, and would raise `NoteSaving`), it doesn't scan for folders without a settings file (which can
  open a question for the user), and it never throws away unsaved edits in the open note.

### Event arguments

Arguments carry names and paths only, never file content. A plugin reads the file itself if it wants the text.
They are immutable records. Paths are absolute unless the name says "relative"; relative paths are relative to the
project folder and use the platform separator, as Jot uses them internally.

| Type | Members |
|---|---|
| `JotStartedArgs` | `JotVersion`, `NotesRoot` |
| `JotClosingArgs` | `NotesRoot` |
| `ProjectArgs` | `ProjectName` (display name), `ProjectPath` |
| `ProjectRenamedArgs : ProjectArgs` | `OldProjectName` |
| `ProjectCreatingArgs` | `DisplayName` (as typed) |
| `ProjectRenamingArgs : ProjectArgs` | `NewName` |
| `FolderArgs : ProjectArgs` | `RelativePath`, `FullPath` |
| `FolderCreatingArgs : ProjectArgs` | `ParentRelativePath`, `DisplayName` (as typed) |
| `NoteArgs : ProjectArgs` | `RelativePath`, `FullPath` |
| `NoteCreatingArgs : ProjectArgs` | `ParentRelativePath`, `Title` (as typed; for an import, the file name), `Source` (`Created` or `Imported`) |
| `NoteSavingArgs : NoteArgs` | `IsAutosave` |
| `NoteRenamingArgs : NoteArgs` | `OldTitle`, `NewTitle` |
| `NoteRenamedArgs : NoteArgs` | `OldTitle`, `NewTitle` (the file keeps its name and place) |
| `NoteMovingArgs : NoteArgs` | `TargetFolderRelativePath` |
| `NoteMovedArgs : NoteArgs` | `OldRelativePath` |

A "note" here means any file of the project the user works with in Jot (Markdown notes, but also an imported
picture or PDF). `NoteOpened` fires for any file the user selects; `FolderOpened` when a folder is selected in the
tree. `ProjectOpened` fires when the user switches into a project; `ProjectClosed` when they leave it.

### What counts as each event

- `NoteCreating` / `NoteCreated`: a note made with New note, or a file imported into the project (drag and drop,
  paste, import). Not an image saved from the editor into a note's assets folder.
- `NoteSaving` / `NoteUpdated`: Jot writing a note's text, whether the user saved or autosave did. Only saves made
  inside Jot count. A change made by another program, or by a plugin writing a file itself, raises nothing. This is
  also what stops a plugin that writes a file from being called back about its own write.
- `NoteRenaming` / `NoteRenamed`: giving a note a new title. The file keeps its name; the first heading changes.
- `NoteMoving` / `NoteMoved`: moving a note or folder to another folder.
- `FolderCreating` / `FolderCreated`, `ProjectCreating` / `ProjectCreated`, `ProjectRenaming` / `ProjectRenamed`:
  as they say.
- Starring a note and adopting a folder raise nothing in v1.

## How hooks are called

### Threading

Plugin code never runs on the UI thread. The dispatcher calls every hook through `Task.Run`, so a plugin that
blocks, or does file I/O, cannot freeze Jot's window. Plugins must not touch Avalonia types. `IJotHost` methods
marshal to the UI thread on their own.

### Notifications and "after" hooks

- Queued, and never awaited by the UI. The user action finishes first. Only plugins in scope of the event get it.
- Each plugin has its own queue and its own background worker, so one slow plugin delays only itself. Order is
  preserved within a plugin: it sees events in the order they happened.
- Each call has its own `CancellationToken`, cancelled after 30 seconds. A plugin that ignores it keeps running in
  the background, but its worker moves on to the next call and the overrun is logged.
- An exception in one plugin is logged and has no effect on other plugins or on Jot.
- Each queue holds at most 1,000 events. If a plugin falls that far behind, the oldest waiting events are dropped
  and the drop is logged (the first time, then every 100th).
- `JotClosing` goes through the same queue, so a plugin sees the events before it first. The window waits for it,
  for at most 3 seconds across all plugins, then closes. After that the queues take no more events.

### "Before" hooks and vetoes

- The view model `await`s the dispatcher, so the UI thread stays free while it waits (an operation-in-progress
  state, not a frozen window). The existing synchronous service call runs only afterwards, and only if nothing
  vetoed.
- Plugins in scope of the action (see "Places and scope") are asked one at a time, in load order, which is root
  first, then project, then folder. The first `Veto` wins, later plugins are not asked, and the action doesn't happen.
- Each plugin gets 5 seconds per hook. If it throws or the timeout passes, that counts as "no objection" (**fail
  open**), the problem is logged, and the next plugin is asked. A broken plugin must never stop a user from
  working on their own notes. A plugin whose hook times out repeatedly is not disabled in v1.
- When a veto happens, the user is shown `"<Plugin name>: <Reason>"` through the screen's existing error surface:
  - `NoteSaving`: the existing `SaveError` banner. The edits stay in the editor, as they do for any failed save.
    `NoteSaving` is raised for autosaves too (`IsAutosave` is true), so a plugin that only cares about explicit
    saves should return null when it is set.
  - Other hooks: the toast or inline message the screen already uses for a refused operation.
- If no plugin overrides a hook, the dispatcher completes synchronously without allocating, so a Jot with no
  plugins pays nothing. This works because each hook's call is a static lambda that takes its arguments.

Detecting "overrides this hook" is done once at load time by comparing each interface method's implementation to
its default body, and cached per plugin.

## Integration points in Jot

These are the places that call the dispatcher. All of them exist today.

| Hook | Called from |
|---|---|
| `JotStarted` | `MainWindowViewModel.Initialize`, once the window and settings are ready |
| `JotClosing` | The main window's closing handler |
| `ProjectOpened` / `ProjectClosed` | When the main window switches to or away from the project page |
| `FolderOpened`, `NoteOpened` / `NoteClosed` | `ProjectViewModel`, where selection changes and `OpenDocument` runs |
| `NoteSaving` / `NoteUpdated` | `ProjectViewModel.TrySave`, around `content.WriteFile` |
| `NoteCreating` / `NoteCreated` | `ProjectViewModel` around `content.CreateNote` and `content.Import` |
| `FolderCreating` / `FolderCreated` | `ProjectViewModel` around `content.CreateFolder` |
| `NoteRenaming` / `NoteRenamed` | `ProjectViewModel` around `content.RenameNote` |
| `NoteMoving` / `NoteMoved` | `ProjectViewModel` around `content.Move` |
| `ProjectCreating` / `ProjectCreated` | `HomeViewModel` around `projectService.CreateProject` |
| `ProjectRenaming` / `ProjectRenamed` | `ProjectViewModel` around `projectService.RenameProject` |

`TrySave` is synchronous today and returns a `bool` that callers use straight away. It becomes
`async Task<bool>`, and the callers that need the answer (leaving a note, closing, switching project) await it.
This is the one non-mechanical change to existing code.

The "before"/"after" pairs live in the view models rather than in `ProjectContentService`. The services stay
synchronous and plugin-free, and the user-facing reason and busy state belong to the screen anyway.

### How the screens use it

- **Startup:** after the notes folder is known, `MainWindowViewModel` finds and loads the plugins at every level (off
  the UI thread; the walk of the project folders is part of this), initializes them, shows the first page, and then
  raises `JotStarted`, once, to all of them. A plugin that is slow to start holds the spinner up for at most its 5
  seconds. Walking a very large project can slow startup; the depth limit is there to bound it.
- **Closing:** the window first asks the open page to save, then raises `ProjectClosed` for the open project and waits
  for `JotClosing` (at most 3 seconds) before it closes.
- **`ProjectOpened` / `ProjectClosed`:** a project is open from when the user chooses it on the Projects page until they
  choose another, change the notes folder, or close Jot. Choosing the open project again is a close followed by an open.
  Leaving the Project page for another page does not close it: the menu still leads back to it. Closing a project does
  not raise `NoteClosed` for the note that was open in it.
- **`NoteOpened` / `NoteClosed`:** raised when the user selects a file in the tree. Opening another file closes the
  previous one first; a note that is closed by a refresh (its file is gone) is closed too.
- **`FolderOpened`:** raised when the user selects a folder in the tree.
- **Saving:** `TrySave` is now async. A save completes at once when no plugin overrides `NoteSaving`. When one does, the
  save waits for plugins, and selecting another note meanwhile stays on the current one until they answer, then goes on
  to the note chosen. A vetoed save leaves the user where they are, with the reason in the save-error banner.
- **A veto's reason** appears where a refusal of that action already does: the New note or New folder dialog, the
  rename box, the save-error banner, or the page's toast for a drag and drop. A vetoed project creation shows in the
  New project box.
- **Import:** each dropped file is offered to plugins as `NoteCreating` (`Source = Imported`), but only files Jot would
  take. A file type Jot refuses is refused as before, without asking.

## Administration

A read-only "Plugins" list in the Administration section. One row per plugin folder found, at any level:

- name (the plugin's `Name`, or the folder name if it failed to load), version (from the DLL), folder
- **where it is**: its scope and place, as "Notes folder", "Project: Work" or "Folder: Work\Meetings" (the folder
  relative to the notes folder), so a plugin that came with a copied project can be seen and found
- status: Loaded, Failed or Refused
- the last error, if any (load failure, or the latest hook exception or timeout), with when it happened
- hooks it overrides

Rows are in call order, which groups them: the notes folder's first, then each project in alphabetical order with the
folders inside it. The place is the first thing on each row's detail line ("Notes folder", "Project: work", "Folder:
work\meetings", the last two as folder names relative to the notes folder). There are no group headings. The section
also shows the notes folder's `plugins` path, the plugin log path (the Storage card shows the logs folder), and a warning once the notes folder has been changed
(`IPluginCatalog.NotesFolderChanged`) that Jot must be restarted to load that folder's plugins, and that the plugins
listed hear nothing about the new folder. The list itself is read when the page is built, so it keeps showing what
was loaded at startup.

No switches in v1. To disable a plugin, remove its folder and restart.

## Logging

Everything is written to `<notes folder>\logs`, a folder Jot makes itself (see "The `logs` folder is reserved"). If no
notes folder is set yet, the data folder's `logs` is used instead; the location is looked up for every line, so
changing the notes folder moves the logs from then on. Earlier lines stay where they were written, and the old
`<DataLocation>\logs\plugins.log` is not moved or deleted. Both files use the same line format
(`2026-12-06 13:17:17  INFO   message`, `WARN `, `ERROR`; an exception's stack trace follows, indented), roll to
`<name>.1` at 1 MB, and never throw: if a log can't be written the line is dropped.

### `jot.log`: what Jot does

- Startup (version, OS, runtime, data folder, notes folder, how many plugins loaded), closing, the notes folder being
  chosen or changed, settings exported or imported.
- Unhandled exceptions: anywhere in the app, on the window's thread, and in tasks nobody was watching.
- Projects: created, renamed, opened, closed. Notes and folders: created, renamed, moved, starred, saved, imported,
  copied out, pictures saved. Each is tagged with its project's folder name and uses paths relative to it. Opening a
  note, folder or project is logged; reading one is not unless it fails.
- Every failure: refusals and errors are warnings ("Couldn't create note ...: reason"), unexpected exceptions are
  errors, and a plugin vetoing something is a warning naming the action.

**Note text is never logged**, nor are search terms, only names and paths. These are done as decorators
(`LoggedProjectService`, `LoggedProjectContentService`, `LoggedPluginDispatcher`) around the real services, so the
services themselves are unchanged and each logs only what it learned.

### `plugins.log`: what plugins do

One file for all plugins, each line tagged `[Name @ folder]`, since two plugins can share a name. It holds what Jot
says about plugins (load results, hook exceptions, timeouts, dropped events) and what plugins say through
`IJotHost.Log` (`IPluginLogger`: `Info`, `Warning`, `Error(message, exception?)`).

- A plugin can write at most 50 lines a second and 4,000 characters a line. Past that, lines are dropped and one line
  per second says how many.
- A hook that fails every time is written in full the first 3 times and then once per 100 failures. The most recent
  problem per plugin is also kept in memory (`IPluginLog.LastProblems`) for the Administration list.
- The logger works as soon as the host exists, and never throws into the plugin.

### Privacy

The logs sit in the notes folder, so they may be synced or shared with it. They hold names and paths, never note
text, but a plugin can write anything: its author is told not to log private content. Administration shows the logs
folder.

## Sample plugin

`Jot.Plugins.Sample` in the solution (not referenced by the app). It works at any level. It writes a Markdown note
called `Activity.md` at the top of the project the note is in, adding a line each time a note is created, saved or retitled, then calls
`host.RefreshFolder` so the note shows up. It shows the intended way to use the contract: its own file I/O for the
work, the host only for refreshing, and `IsAutosave` handling (`NoteSaving` sees the flag and remembers it, so
`NoteUpdated`, which doesn't carry it, can skip autosaves). It ignores saves of `Activity.md` itself. When Jot starts it also shows a "Hello From Sample Plugin" toast, with `host.Notify`.

A build copies the DLL into a `plugins` folder you name, as `<that folder>\Jot.Plugins.Sample\`, so it is picked up the
next time Jot starts. Name it with `-p:JotPluginsFolder=D:\Notes\plugins` or the environment variable
`JOT_PLUGINS_DIR`; with neither set nothing is copied. (The earlier default of Jot's data folder goes away with the
data folder no longer being searched, and the notes folder can't be found from MSBuild, since it is in a JSON file.)
Copying can fail while Jot is running and has the DLL open; the build then warns and carries on. The reference to
`Jot.Plugins` is not copied; Jot supplies that assembly. Put it in a project's `plugins` folder to see it hear only
that project.

## Out of scope for v1

- Hot reload and unloading
- Plugins adding menus, buttons or panels
- Event arguments that carry file content
- Reacting to changes made outside Jot (a file watcher)
- Delete hooks. Jot has no delete today; the hooks can be added later without breaking existing plugin DLLs
- Per-plugin enable/disable, or fail-closed behaviour for a plugin that wants it
- Any sandbox. Plugins are fully trusted code
- Asking before loading a plugin that came with a project or folder (decided: load without asking)
- Loading plugins found after startup, such as a new project's, or the new notes folder's after it is changed
- Plugins that see across places, for example a folder plugin that also wants a sibling folder. Use a higher level
- A host API for creating or reading notes; plugins do their own file I/O

## Open points

- Whether starring a note should raise something (a `NoteStarred` hook) once someone needs it.
- Whether a plugin that keeps timing out should be skipped for the rest of the session.
- Whether `RefreshProject` should also reload the open note when its file changed on disk, or leave that to the
  existing conflict check, which already notices a note changed outside Jot when the user next saves. This spec
  reloads it only when it has no unsaved edits, the same as the window being brought back to the front.
- Whether to ask before loading plugins that arrive with a project or folder, or only ones that changed since last
  time. Today they load without asking, which is as much trust as the data-folder plugins had but is a bigger
  exposure, since notes folders get synced, shared and cloned.
- Whether a depth of 8 is the right limit for finding folder plugins, and whether the walk should skip hidden folders
  and the folders Jot makes for pictures. It is not measured on a large tree.
- Whether a folder a plugin makes should be adopted (given a settings file) on refresh, as the user's Refresh button
  does for folders made outside Jot. Today it isn't.

## Suggested build order

1. `Jot.Plugins` contract project and the argument types.
2. Loader: discovery, `AssemblyLoadContext`, version check, override detection, load-status records.
3. Dispatcher: the "before" path with timeout and fail-open, the background queue for the rest, logging.
4. Wire the view models, including making `TrySave` async. Start with save and create, since they exercise both
   kinds of hook.
5. `IJotHost` with `Notify` and the refresh calls.
6. The Administration list.
7. The sample plugin, and a pass using it to check each hook fires.

Steps 1 to 7 are done. The scoped placement is the next piece, in this order:

8. **Done.** Places: a `PluginScope` and place for each loaded plugin, discovery of the three levels (root, projects,
   the depth-limited walk), `IJotHost.Scope` and `ScopePath`, and the plugin's folder path as its identity in the
   catalog and log. The data folder is no longer searched. Plugins are found and loaded from all three levels, but
   every plugin still hears every event: filtering is step 9. Also done early from later steps, because leaving them
   would have been harmful or pointless: the project scan skips a `plugins` folder in the notes folder (otherwise it
   would be registered as a project), and the sample plugin copies to a folder you name instead of the data folder.
   Decided while building it: Jot **creates no `plugins` folder** itself (not wanted in a synced notes folder), so
   the notes folder's has to be made by hand; the walk also skips link (reparse point) folders, hidden and system
   folders, dot-folders and `.assets` folders; `IJotHost.NotesRoot` is given as a full path with no trailing
   separator, the same form as `ScopePath`.
9. **Done.** Scope filtering in the dispatcher: the path of each event and the "at or below" test, applied before
   queueing and before asking (`EventReach`). The path is only worked out once some plugin overrides the hook, so a
   Jot with no plugins still allocates nothing. Tested with plugins at the notes folder, in two projects and in
   sibling, nested and look-alike (`meetings` vs `meetings2`) folders; the earlier 36-check run through the real
   view models still passes. Paths are compared in one normalized form, ignoring case on Windows only.
10. **Done.** Reserve `plugins`: the project scan skips it (done in step 8), the project tree hides it everywhere (a
    folder holding only a `plugins` folder shows no expander, and the scan for folders Jot didn't make skips it), and
    `ProjectNaming.GetFolderProblem` refuses it, in any case, as a new project name, a new folder name, or a name to
    adopt a folder or project under. A note called "plugins" is still allowed, since it is only a file (`plugins.md`).
    A folder of that name that a project already had stops showing in the tree.
11. **Done.** Administration: scope and place on each row, and the restart note. Tested by rendering the page with
    plugins at the notes folder, in two projects and in a folder (and one broken one), then changing the notes folder
    through the real command.
12. **Done.** The sample plugin's copy step (done in step 8), and a pass with plugins at each level checking who
    hears what. The real sample plugin, put in the notes folder, in a project and in a folder of that project, was
    driven through the real view models: a note in another project got one line, one at the top of the project two,
    one in the folder three, and a save in the project but outside the folder got two. This showed that the same
    plugin in several places writes the same file from several copies at once, which have separate statics, so the
    sample now opens `Activity.md` for appending without sharing and retries while it is busy; the heading is written
    by whichever copy finds the file empty. The real app was also started with plugins at all three levels: all three
    loaded and heard `JotStarted`, and the window closed cleanly.

All twelve steps are done. Nothing here has been seen in the running window beyond that start and close, and there is
no permanent test project: the checks were run from scratch harnesses.

Logging was added after the build order above:

13. **Done.** `<notes folder>\logs` with `jot.log` and `plugins.log` (the data folder's `logs` when no notes folder is
    set), the `logs` name reserved for projects, `IJotHost.Log`, and app logging (startup, closing, notes folder
    changes, settings export and import, crashes, and the decorated services). Tested: log placement and the fallback,
    that `logs` isn't a project and can't be made one, the lines written for creates, saves, refusals and opens, that
    note text never appears, a plugin's lines tagged with its place, the flood and long-line limits, a failing hook;
    the earlier reserve, who-hears-what, Administration and 36-check view-model runs still pass; the real app writes
    its start, plugin count and closing lines.
