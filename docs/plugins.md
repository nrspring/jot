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

## File type plugins

A second kind of plugin. Where an event plugin reacts to what happens in Jot, a **file type plugin** adds something to
the Files panel: new kinds of file the user can make, besides notes. The first is Excel workbooks (`.xlsx`), in its
own assembly, `Jot.Plugins.Excel`.

It lives and is scoped the same way as every other plugin: `<place>\plugins\Name\Name.dll`, found at startup, in the notes
folder, a project, or a folder inside a project, and offered only in its place and below (see "Places and scope").
A file type in the notes folder's `plugins` folder is offered in every project; one in a project's, only in that
project; one in a folder's, in that folder and the folders inside it.

### The contract

A new interface in `Jot.Plugins`, separate from `IJotPlugin` (decided). A class can implement either or both; Jot
makes one of it either way, gives it its `IJotHost`, and lists it in Administration.

```csharp
public interface IFileTypePlugin
{
    /// <summary>Shown in Administration.</summary>
    string Name { get; }

    /// <summary>Same as IJotPlugin's: called once, right after the plugin is made.</summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The kinds of file this plugin can make. Read once, after InitializeAsync.</summary>
    IReadOnlyList<NewFileType> FileTypes { get; }

    /// <summary>
    /// The bytes of a new, empty file of the type. Jot writes them, so the plugin never touches the user's folders.
    /// Gets 5 seconds. A throw or a timeout means no file is made, and the user is told why.
    /// </summary>
    ValueTask<byte[]> CreateFileAsync(CreateFileArgs e, CancellationToken ct);
}

/// <summary>One kind of file: "Excel workbook", ".xlsx".</summary>
/// <param name="Id">Tells the plugin's types apart. Stable between releases.</param>
/// <param name="Name">Shown in the menu, the dialog's title and its button.</param>
/// <param name="Extension">With the dot. Jot adds it to the name, and takes it off a name that already ends in it.</param>
public sealed record NewFileType(string Id, string Name, string Extension);

/// <param name="TypeId">The <see cref="NewFileType.Id"/> chosen.</param>
/// <param name="Title">What the user typed, before it was made into a file name. A plugin may use it (a document's title).</param>
/// <param name="ProjectName">The open project's name, and <paramref name="ProjectPath"/> its folder.</param>
/// <param name="FolderPath">The folder the file will go in, relative to the project folder. Empty for the top.</param>
public sealed record CreateFileArgs(string TypeId, string Title, string ProjectName, string ProjectPath, string FolderPath);
```

Jot owns everything else about making the file: the name, the check that nothing of that name is there, the write
(to a temporary file and then moved into place, so a half-written file is never left), logging, putting it in the
tree and selecting it. A plugin that wants the file opened in its program does that from its own code.

### In the Files panel

- The new-file button becomes a small menu: **Note**, then one entry per file type offered in the folder that is
  open, in load order. With nothing offered the button makes a note straight away, as it does today.
- Choosing a type opens the same dialog as "New note", headed "New Excel workbook", with the file name previewed
  as it will be on disk (`budget-2026.xlsx`). The name follows the same rule as other names in Jot (lowercase
  letters, digits and hyphens; see `ProjectNaming`): the name typed is also what the plugin is given as `Title`.
- The new file appears in the tree and is selected, like any new file. An Excel workbook shows as the grid it already
  shows; it is edited in Excel from the viewer, as now.
- Which types are offered depends on the open folder, so the menu changes as the user moves around the tree.

### Events and rules

- Making a file raises `NoteCreatingAsync` (veto, with `Source = NoteSource.FileType`) before and `NoteCreatedAsync` after, as any note or imported file
  does: they are about any file in the project, and event plugins hear it by their usual place rule.
- A file type plugin that fails to load, or whose `FileTypes` throws, offers nothing and is shown as Failed in
  Administration. One whose `CreateFileAsync` fails keeps offering its types, and the failure is logged in
  `plugins.log` (throttled like a failing hook).
- Two plugins offering the same extension, or one type twice: both are listed, labelled by plugin name when the
  names would otherwise be the same.
- Jot refuses a type whose extension is blank, is a note (`.md`), is more than one segment (`.tar.gz`), or has
  anything but letters and digits after the dot; and one whose name is blank. That type is dropped and logged.

### Administration

A file type plugin has a row like any other, with "File types: Excel workbook (.xlsx)" where an event plugin shows
its hooks. A class that does both shows both.

### Excel (`Jot.Plugins.Excel`)

- One class, `ExcelFilePlugin`, offering one type: id `workbook`, "Excel workbook", `.xlsx`.
- `CreateFileAsync` builds the smallest valid empty workbook in memory with `System.IO.Compression`, no package
  needed: the content-types part, the package and workbook relationships, a workbook with one sheet called "Sheet1",
  and the empty sheet. Opened in Excel it is a blank workbook; in Jot it shows the empty grid.
- Built like the sample: a project in the solution, `-p:JotPluginsFolder=...` copies it to a `plugins` folder.

### Not in this step

Any file type other than Excel, a plugin that opens or edits its own files inside Jot, templates (a type with
content other than an empty file), and offering a type for the "Import" command.

## File viewer plugins

A third kind of plugin. A **file viewer plugin** shows files in the viewer that Jot has no built-in way to show. The
first is Excel: reading `.xlsx` moves out of the app and into `Jot.Plugins.Excel`, which already makes the files. Jot
no longer carries a spreadsheet library of its own.

It lives and is scoped like every other plugin (see "Places and scope"): found at startup in the notes folder, a
project, or a folder, and used only for files in its place and below. A viewer in the notes folder's `plugins` folder
shows its files in every project; one in a project's, only in that project.

### The contract

A new interface in `Jot.Plugins`, separate from `IJotPlugin` and `IFileTypePlugin` (decided). A class can implement
any of the three; Jot makes one of it either way and gives it its `IJotHost`. Excel implements the file type and the
viewer.

```csharp
public interface IFileViewerPlugin
{
    /// <summary>Shown in Administration.</summary>
    string Name { get; }

    /// <summary>Same as the others: called once, right after the plugin is made.</summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>The extensions it can show, with the dot: ".xlsx", ".xlsm". Read once, after InitializeAsync.</summary>
    IReadOnlyList<string> Extensions { get; }

    /// <summary>
    /// A web page showing the file. Jot reads the file and hands over its bytes, so the plugin never touches the user's
    /// folders. Gets 10 seconds. A throw or a timeout shows the user an error in place of the file, and is logged.
    /// </summary>
    ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct);
}

/// <param name="Extension">The file's extension, lowercase, with the dot.</param>
/// <param name="FileName">The name, without its folder.</param>
/// <param name="Content">The file's bytes.</param>
/// <param name="ProjectName">The open project, and <paramref name="ProjectPath"/> its folder.</param>
/// <param name="FolderPath">The file's folder, relative to the project folder. Empty for the top.</param>
public sealed record ViewFileArgs(string Extension, string FileName, byte[] Content, string ProjectName, string ProjectPath, string FolderPath);
```

The contract version goes to 1.2.0: an addition, so plugins built against 1.0 and 1.1 still load.

### The page

What `ViewAsync` returns is the HTML of a whole page. Jot shows it in the web view that already shows `.html` files,
under the same rules: **scripts are off**, links go to the real browser, a page that sends itself elsewhere is stopped.
So a viewer is plain HTML and CSS: no script, no external fetches it depends on. Jot does this:

- writes the page to a file of its own in a cache folder in Jot's data folder (not in the user's project), so the
  view loads it like any page and `#section` links inside it work; the folder is emptied when Jot starts and a
  page's file is removed when something else is shown;
- sets nothing else: the plugin owns the look. It is white-backed, as `.html` is, and a plugin should size and
  colour its page for that;
- limits the page to 16 MB; more is refused as a failure.

Several views in one file (the sheets of a workbook) are the plugin's to do in HTML: a row of `#sheet2` links over
sections, with the CSS `:target` rule showing the one chosen, works with scripts off. Jot offers no tab control for it.

### In the viewer

- A file whose extension a viewer in its place claims is shown by that viewer, loaded in the background like a PDF
  with the same "loading" state, then drawn in the web view.
- The file is never edited in Jot. As with `.html` and workbooks today, the viewer's buttons are **Open in Excel**
  (for `.xlsx` and `.xlsm`) or Open in default app, and Download. The command that opens the file externally stays in
  the app; it doesn't need the plugin.
- When the file changes on disk (Excel saved it), Jot reads it again and shows the new version when the user comes back,
  as it does today. A reloaded workbook starts at its first sheet: the sheet on show lived in the app and now lives in
  the page.
- **No viewer in that place** for a file Jot knows is a workbook (`.xlsx`, `.xlsm`): the viewer says so, in words: "Jot
  has no plugin that can show Excel workbooks here. Open it in Excel to see it.", with the **Open in Excel**
  button. Any other file is as it is today: text if it is text, otherwise the usual message.
- A viewer can claim any extension but the ones Jot shows itself: `.md`, `.png`, `.jpg`, `.jpeg`, `.pdf`, `.html`,
  `.htm`. Others, including `.txt` or `.csv`, are shown by the viewer in its place instead of as text. An extension
  that is blank, has more than one segment, or has anything but letters and digits after the dot is dropped and
  logged, as a bad file type is.
- Two viewers claiming one extension in one place: the one nearest the file wins (a folder's over a project's over the
  notes folder's); within one place, load order.

### Events and rules

- Viewing raises nothing. `NoteOpenedAsync` is already raised when a file is opened, for any kind of file.
- A viewer that fails to load, or whose `Extensions` throws or hangs, claims nothing and is shown as Failed in
  Administration. One whose `ViewAsync` fails keeps its extensions; the user sees "Excel couldn't show this file. ..."
  naming the plugin, and the failure goes to `plugins.log`, throttled like a failing hook.
- Plugins are fully trusted, as everywhere: the page is shown with scripts off to keep a page from a file's contents
  from running, not to contain the plugin.

### Administration

A viewer's row shows "File viewer: .xlsx, .xlsm" with the hooks and file types lines, for a class that is more than
one kind. One that kept no extensions says "Views no file types."; `PluginInfo` gains `ViewerExtensions` and
`IsFileViewerPlugin`.

### Excel takes over reading (`Jot.Plugins.Excel`)

- `ExcelFilePlugin` also implements `IFileViewerPlugin`: `Extensions` are `.xlsx` and `.xlsm`.
- `ViewAsync` reads the workbook with ClosedXML and writes the HTML: a row of sheet links, then a table per sheet, as
  the app's grid does today (values as the cell shows them, the sheet's column widths, hidden columns left out,
  numbers right-aligned, row numbers, at most 5,000 rows and 100 columns with a note saying so, and the "Values only:
  no colours, charts or pictures" note). Everything is HTML-escaped; a damaged or protected workbook is an error the
  user sees, as now.
- ClosedXML and what it needs ship **beside the plugin** in its folder. A plugin already loads in its own
  `AssemblyLoadContext`, which resolves its dependencies from its folder, so this needs no change in Jot. The build's
  copy step copies the plugin's whole output (the DLLs and their dependencies, still not `Jot.Plugins`) instead of the
  DLL and pdb. This makes the Excel plugin folder a few megabytes instead of a few kilobytes.
- Gone from the app: `SpreadsheetReader`, `SpreadsheetContent` and `SheetData`, the `ClosedXML` package reference in
  `Jot.Services`, and the grid, sheet tabs and their state in `ProjectView` and `ProjectViewModel` (`Sheets`,
  `SelectedSheet`, `SheetNote`, the preferred sheet, and `IsSheetView`). `FileKind.Spreadsheet` stays, so Jot can say
  what is missing, and so an `.xlsx` can still be imported and downloaded.
- A project that has Excel workbooks and no Excel plugin in reach shows the "no plugin" message above for them. That is
  a change from today, and it is wanted.

### Not in this step

A viewer that edits, a viewer that shows more than one file at once, a script-running page, images or other files
beside the page (a plugin inlines what it needs, as `data:` URLs if it must), a viewer for files Jot already shows
itself, and any viewer other than Excel.

## Administration

A read-only "Plugins" list in the Administration section. One row per plugin folder found, at any level:

- name (the plugin's `Name`, or the folder name if it failed to load), version (from the DLL), folder
- **where it is**: its scope and place, as "Notes folder", "Project: Work" or "Folder: Work\Meetings" (the folder
  relative to the notes folder), so a plugin that came with a copied project can be seen and found
- status: Loaded, Failed or Refused
- the last error, if any (load failure, or the latest hook exception or timeout), with when it happened
- hooks it overrides, the file types it offers (see "File type plugins"), and the extensions it shows (see "File viewer plugins")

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
- Plugins adding menus, buttons or panels (a file type plugin adds entries to the new-file menu, and a viewer plugin fills the web view, and nothing else)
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

File type plugins (see "File type plugins") come next, in this order:

14. **Done.** `IFileTypePlugin`, `NewFileType` and `CreateFileArgs` in `Jot.Plugins` (contract version 1.1.0, an
    additive change), and the loader: a class implementing either interface, or both, is found and made like any
    plugin. `LoadedPlugin` holds it as either or both; a class that is both has `InitializeAsync` called once. After
    it starts, a file type plugin's `FileTypes` is read once (5 seconds), checked, and kept on `PluginInfo.FileTypes`:
    a type is dropped, with a line in `plugins.log`, for a blank id or name, an extension that isn't a dot and one to
    ten letters or digits, ".md", or an id the plugin already used. A plugin whose `FileTypes` throws or hangs is
    switched off and shown as Failed. `IPluginCatalog.FileTypesFor(folderFullPath)` returns the types offered in a
    folder (the plugin's place is the folder or above it), in call order, as `OfferedFileType` (plugin name, a key
    naming the plugin class, and the type); it is empty until the plugins have started. Tested with file type
    plugins at the notes folder, in two projects and in a folder (and a sibling and a look-alike name), a class that
    is both kinds, one that throws, and one that lists bad entries; the earlier runs still pass.
15. **Done.** `IProjectContentService.CreateFile(project, folder, title, extension, content)`: the name is made from the
    title as a note's is, a typed ending is taken off, the extension is lowered, nothing is replaced (a file or folder of
    that name refuses it), and the bytes are written to a hidden temporary file beside it and moved into place, so a
    half-written file is never left. The decorator logs it to `jot.log` (names only, never content).
    `IPluginCatalog.CreateFileAsync(offered, args)` asks the plugin for the bytes with a 5 second limit and gives a
    `NewFileContent`: the bytes, or an error worded for the user ("Excel couldn't make the file. ..."). It refuses a
    plugin that no longer offers the type, a folder outside the plugin's place, no content, and more than 16 MB, and
    logs each failure to `plugins.log` (throttled like a failing hook). It writes nothing. Tested with the naming and
    refusal rules, and with plugins that return bytes, return nothing, throw, hang and return too much.
16. **Done.** The Files panel. The new-file button opens a menu (`ProjectViewModel.NewFileChoices()`): Note, then each
    type offered in the open folder, with the plugin's name added when two types share a name; with none offered the
    button makes a note straight away, as before. A type opens the new-item dialog headed "New Excel workbook"
    (file name label, `Create Excel workbook` button, preview `quarterly-figures.xlsx`). Creating asks event plugins
    `NoteCreating` with a new source, `NoteSource.FileType` (added to the contract, still 1.1.0), then the file type
    plugin for the bytes, then writes the file, raises `NoteCreated`, and puts it in the tree, selected. It isn't
    opened for editing. A veto, a plugin that throws or hangs, and a name in use all leave the dialog open with the reason.
    `ProjectViewModel` takes the `IPluginCatalog`. Tested through the real view model and the real view (the button
    with and without types offered, the menu's entries, a folder plugin's type appearing only in its folder); the
    earlier runs pass, and the real app starts with a file type plugin in a project.
17. **Done.** Administration: a file type plugin's row shows "File types: Excel workbook (.xlsx), Word document (.docx)"
    where an event plugin shows its hooks. A plugin that is both shows both lines; one that only offers file types has
    no "Doesn't override any hooks" line; one that kept no types (all dropped, or none listed) says "Offers no file
    types."; a failed one shows its error and neither line. `PluginInfo.IsFileTypePlugin` tells the last two apart. This
    also fixed a mix-up the render showed: a DLL can hold several plugins, which share its folder, and one plugin's
    last problem was shown on all of them, so problems are now matched by folder and plugin name. Tested by rendering
    the real page with file type plugins at the notes folder (listing, none kept, failed, both kinds) and an event plugin.
18. **Done.** `Jot.Plugins.Excel`, in the solution beside the sample: one class, `ExcelFilePlugin`, offering one type (id
    `workbook`, "Excel workbook", `.xlsx`). `CreateFileAsync` builds the blank workbook with `ZipArchive` (about 2 KB:
    content types, package and workbook relationships, a workbook with one sheet called "Sheet1", the empty sheet, and a
    minimal styles part) and has no dependency but the contract. The build copies only the plugin DLL and its `.pdb` to
    `-p:JotPluginsFolder=...` (or `JOT_PLUGINS_DIR`), as the sample does, so the folder is
    `plugins\Jot.Plugins.Excel\Jot.Plugins.Excel.dll`. Tested by loading it from a project's `plugins` folder and making
    a workbook through the real view model: every part is well-formed XML, ClosedXML opens it, edits it and saves it
    again, Jot's own grid reader shows the empty sheet, the viewer loads it, and Excel 16 opened it and re-saved it
    (with Excel's alerts switched off to run unattended, so a silent repair would not have shown).
19. **Done.** The whole set run together against the finished build: the reserved names (`plugins`, `logs`), who hears
    what, the 36-check run through the real view models, Administration (events, and file types: listing, none kept,
    failed, both kinds), the new-file menu and dialog through the real view (with and without types, a folder plugin's
    type only in its folder, veto, throw, hang, name in use), file type loading and scope, `CreateFile` and the plugin
    calls, logging, and the Excel plugin end to end. All pass. The real app, started with the Excel and Sample plugins in
    the notes folder's `plugins` folder, loaded both and closed cleanly. Not done: opening the new-file menu by hand in
    the running window (the headless clicks stood in), and running Excel with its alerts on. The older loader,
    dispatcher and init harnesses put plugins in the data folder, which is no longer searched, and were replaced by the
    scoped ones.

File viewer plugins (see "File viewer plugins") come next, in this order. None is started:

20. **Done.** `IFileViewerPlugin` and `ViewFileArgs` in `Jot.Plugins` (contract 1.2.0), and the loader: a class
    implementing any of the three interfaces is found and made; one that is more than one kind has `InitializeAsync`
    called once. After it starts, `Extensions` is read once (5 seconds), checked, and kept on `PluginInfo`
    (`ViewerExtensions`, `IsFileViewerPlugin`). `IPluginCatalog.ViewerFor(folderFullPath, extension)` returns the
    nearest viewer in reach, and `ViewAsync(viewer, args)` calls it with the time limit, the size limit and logging,
    giving the page or an error worded for the user. Tested with viewers at the notes folder, in projects and in
    folders, two claiming one extension, bad extensions, one that throws, hangs and returns too much.
    Built as specified, with these details: `ViewFileArgs` carries the project path as a full path, as `CreateFileArgs`
    does; the extensions a viewer lists are trimmed, lowered and de-duplicated, and are dropped, with a line in
    `plugins.log`, when they aren't a dot and one to ten letters or digits or are one Jot shows itself (`.md`, `.png`,
    `.jpg`, `.jpeg`, `.pdf`, `.html`, `.htm`); a plugin whose `Extensions` throws or hangs is switched off whole and shown
    as Failed (and so is a class that is also a file type plugin whose `FileTypes` fails). "Nearest" is the longest place
    path, which works because every viewer in reach is in the file's folder or above it. `ViewAsync` also refuses an
    extension the plugin doesn't claim and a folder outside its place. Tested with the viewers at the notes folder, in
    a project and in a folder (nearer wins, an extension only the farther one has still goes to it), a tie in one
    place (first loaded), a class that is all three kinds (initialized once, its file type and hook still work), and
    viewers that throw, hang (gave up at 10 seconds), give nothing or give a page over 16 MB; the earlier who-hears-what,
    file type, new-file, Administration and logging runs still pass. Nothing in the app calls a viewer yet.
21. **Done.** The web view shows a viewer's page: the page is written to the cache folder and shown through the
    existing HTML view, with the loading state while the viewer works, an error when it fails, and the cache emptied
    at startup. Files claimed by a viewer take this path; others are as before. Open in Excel and Download keep working
    for workbooks. Tested through the real view model and view with a throw-away viewer.
    How it is built: `IPluginCatalog.SavePageAsync(html)` writes the page, with a UTF-8 byte order mark, to
    `<data folder>\viewer-pages\<guid>.html` and gives its path (null, logged, if it can't); `DiscardPage(path)`
    deletes it, and only if it is in that folder; the folder is deleted when the catalog loads at startup. The view model
    looks a viewer up when a file is opened (`FindViewer`, stored so nothing changes under the user) and, for a file
    that has one, reads the bytes and calls the viewer in the background with the "Opening…" state, then sets the
    page's path as `HtmlFilePath`, which the existing web view already loads. `IsViewerPage` is true for these files;
    they can't be edited and can be downloaded. A workbook still has Open in Excel; any other file a viewer shows gets
    a new **Open** button (`OpenInAppCommand`, the system's program for the file). A failure puts the plugin's error
    where a file's error goes, with Download still offered. A page is deleted when something else is shown, the file
    is deleted, or the file is read again after changing (the web view then loads a new path, so the new page shows;
    a workbook reloads at its first sheet). If the user moves on while a page is being made, it is thrown away.
    Workbooks no viewer claims still go to the app's own grid, so nothing is lost until step 23. `IsHtmlView` now also
    waits for the loading to end. Tested through the real view model and view (headless) with throw-away viewers for
    `.xlsx` and a text extension, a throwing one and a slow one: loading state, page file and its contents, a file in
    a folder being told its folder, switching files, a viewer that fails, moving on mid-load, a real `.html` file
    untouched, reload after a change, delete, stale pages at startup, which buttons show, and a project with no viewer
    still showing its grid. The real app starts with viewers in a project's `plugins` folder, loads them and closes
    cleanly. Not seen: a plugin's page drawn by the real web view in the running window (the headless view has no
    browser engine), so that is checked first when the Excel plugin takes over in step 23.
22. **Done.** The no-viewer message for `.xlsx` and `.xlsm`, with Open in Excel. A workbook with no viewer in reach is
    no longer read: opening it shows "Jot has no plugin that can show Excel workbooks here. Open it in Excel to see
    it." in the middle of the viewer with an **Open in Excel** button under it (the toolbar still has the same button and
    Download). `ProjectViewModel.HasNoViewer` says when; a workbook that doesn't exist any more still gets the usual
    "no longer exists" error. The grid is now unreachable: `IsSheetView` needs sheets that nothing fills, so the
    `SpreadsheetReader`, the sheet state and the grid in the view are dead code until step 23 deletes them. **The
    spec's first idea, keeping the app's reader as a fall-back, is not done**: it would have made the plugin optional
    for ever, which is what this change is meant to end. The result is that between this step and step 23 no workbook
    can be seen in Jot, with the Excel plugin or without it, because the plugin can't show them yet; Open in Excel
    works. Steps 22 and 23 should therefore land together. Tested through the real view model and view: a workbook
    in a project whose viewers don't claim it (`.xlsm`, and a project with no plugins at all) shows the message, is
    not loading, has no page and no grid, and can still be downloaded and opened in Excel; the message and button are
    on screen and the web view isn't; one a viewer does claim shows no message; a deleted workbook closes. The earlier
    Excel plugin run now expects the message where it expected the grid; the new-file and viewer-catalog runs still pass.
23. **Done.** `Jot.Plugins.Excel` reads workbooks (version 2.0.0). `ExcelFilePlugin` is now a file type plugin and a viewer
    (`.xlsx`, `.xlsm`), with one `InitializeAsync` that keeps the host for logging. `WorkbookPage` reads with ClosedXML
    and writes the page: a sticky row of sheet links (none for a workbook with one sheet), a section per visible
    sheet shown by `:target` CSS, a table with lettered columns and numbered rows as Excel has them, cell text as
    Excel shows it, the workbook's column widths (widened to fit what is in them), hidden columns, rows and sheets left
    out, numeric columns right-aligned, every value HTML-escaped, no script and nothing fetched. The note ("Values only:
    no colours, charts or pictures.", or "First 5,000 rows and 100 columns only. …") is above each table. A sheet
    that would make more than 14 MB of page stops early and says "The first N rows only: the sheet is too big to show
    in full", counted in bytes as it is written, so a dense 5,000 by 100 sheet is shown whole and one of long text is
    cut. A damaged or password-protected workbook, and one with no visible sheet, give a page saying so (the reason
    goes to `plugins.log`) rather than an error, so the user sees the sentence the app used to show. ClosedXML ships
    beside the plugin: the project has `EnableDynamicLoading`, and the build copies the whole output (the DLLs, the
    `deps.json`, folders such as `runtimes`) to `<plugins>\Jot.Plugins.Excel\`, minus the contract and the runtime
    config; the folder is about 10 MB. The plugin's own load context finds its dependencies there with no change in
    Jot. Gone from the app: `SpreadsheetReader`, `SpreadsheetContent`, `SheetData`, the `ClosedXML` reference in
    `Jot.Services`, the grid, the sheet tabs and their styles in `ProjectView`, `BuildSheetGrid`, and `Sheets`,
    `SelectedSheet`, `SheetNote`, `IsSheetView` and the preferred sheet in `ProjectViewModel`. The `Avalonia.Controls.DataGrid`
    package and its style includes stay, as NRS.Mvvm brings them anyway. Tested with the real plugin loaded from its
    own folder: a workbook with several sheets, a hidden sheet, a hidden column and row, currency, date, percentage and
    formula cells, markup and unicode (the page has no script, no event attributes and no external addresses, and the
    markup is escaped); `.xlsm`; one sheet; a 6,000 by 120 sheet (cut to 5,000 by 100 with the note, 4.6 MB, 0.4 s);
    a heavy one (cut by the size limit, 13.6 MB, under 16); an empty sheet; a damaged file; no visible sheet; through
    the real view model (page shown, Open in Excel and Download, a change made in Excel showing on return, a project
    without the plugin showing the no-viewer message); and no ClosedXML in the app's references. The page was also
    opened in a browser and the tabs switched by clicking, which works with no script. The earlier file type, viewer,
    new-file, scope, logging, Administration and 36-check runs pass; the real app starts with the new plugin folder and
    closes cleanly. Not seen: the page drawn by Jot's own web view in the running window (clicking a tab there). Not
    done: the plugin installed in the real notes folder still is the old one with no viewer, so workbooks there show the
    no-viewer message until it is rebuilt there (step 24). `Levels` and `SampleTest` harnesses already predated the
    constructor change in step 16 and don't compile; they weren't touched.
24. **Done.** Administration shows the viewer line: "File viewer: .xlsx, .xlsm" (`PluginRow.Viewer`, a new line in the
    row under hooks and file types), "Views no file types." for a viewer plugin that kept no extension, and nothing for
    a plugin that failed; a viewer plugin no longer says "Doesn't override any hooks." The whole set was run together
    against the finished build: viewers in the catalog (scope, nearest wins, ties, bad extensions, throw, hang, no page,
    oversize), the view model and view for viewers (loading, cache, errors, moving on, reload, buttons, no-viewer
    message), the Excel viewer against workbooks of many kinds, Administration (events, file types, viewers, a failed
    one), file types and the new-file menu, the Excel plugin's file creation, scope, logging, and the 36-check run
    through the real view models. All pass. The Excel viewer run used the plugin as installed in the notes folder.
    The Excel plugin was rebuilt into `C:\Users\nrspring\OneDrive\Secure\Jot\projects\plugins\Jot.Plugins.Excel`
    with its dependencies (11 files, about 10 MB; version 2.0.0), at the user's request. The real app, started with that
    folder copied into a project and with no plugins at all, ran and closed cleanly, loading one plugin in the first
    case. Not done: seeing a workbook drawn by Jot's own web view in the running window, and clicking a sheet tab there,
    which the headless view and the browser check stood in for; the old `Levels` and `SampleTest` harnesses still don't
    compile (they predate the step 16 constructor change).

All of the viewer steps (20 to 24) are done.
