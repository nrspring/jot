# Jot plugins: design spec

> **Security: plugins are not sandboxed.** A plugin is ordinary program code. It runs inside Jot with the same access
> to your files and your computer that you have, and it can read, change or delete anything you can and use the
> network. A plugin can arrive with a project you copied, cloned or were sent. **When Jot starts it asks you about every
> plugin it hasn't been told about, and again about any that has changed since you allowed it, before any of that
> plugin's code runs**; once you allow one, nothing limits it. Only use plugins you really, really trust, and only put
> code you wrote or have read in a `plugins` folder. Jot says this in the popup, in Administration (always) and in
> `plugins.log` (each time plugins are loaded); it cannot make a plugin safe.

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
way to tell Jot to refresh what it shows, and a way to show a message in the footer.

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
  folder. **Jot asks at launch before it loads a plugin it hasn't been told about (see "Approving plugins").** Anyone who
  can put a DLL in a notes folder, for instance through a sync service, a shared drive or a copied or cloned project,
  can get a question shown, and can run code inside Jot if the user says yes. Administration lists where each plugin
  was found so it can be seen.
  Jot says so too: a warning banner at the top of the Plugins section of Administration, always shown whether or not
  any plugin is installed, and a warning line in `plugins.log` each time plugins were loaded (the text is
  `PluginCatalog.UntrustedNotice`). The contract's `IJotPlugin` documentation says the same to people writing plugins.

### Contract versioning

`Jot.Plugins` has an assembly version. Its **major** number is the contract version.

- A plugin built against a newer major than Jot has is refused ("needs a newer Jot").
- A plugin built against the same major always loads. Within a major, changes are additive only: new events
  arrive as new default interface methods, so an old DLL keeps working and simply never overrides them.
- A plugin built against an older major is refused unless that major is still supported. **Contract 2 is the first
  one Jot supports with reports, and it dropped 1:** a notification or "after" hook now returns
  `ValueTask<Report?>`, not `ValueTask`, so a plugin built against 1.x is refused ("no longer supports… needs updating")
  until it is changed and built again. The change in each hook is only its return type: `return Report.Nothing;` where
  it used to return `ValueTask.CompletedTask`, and a `Report` where the plugin did something. "Before" hooks, file
  type plugins and file viewer plugins are unchanged.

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
    ValueTask<Report?> JotStartedAsync(JotStartedArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> JotClosingAsync(JotClosingArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> ProjectOpenedAsync(ProjectArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> ProjectClosedAsync(ProjectArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> FolderOpenedAsync(FolderArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> NoteOpenedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> NoteClosedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;

    // "Before" hooks: return null to allow, or a Veto to stop the action.
    ValueTask<Veto?> NoteCreatingAsync(NoteCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> NoteSavingAsync(NoteSavingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> NoteRenamingAsync(NoteRenamingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> NoteMovingAsync(NoteMovingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> FolderCreatingAsync(FolderCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> ProjectCreatingAsync(ProjectCreatingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);
    ValueTask<Veto?> ProjectRenamingAsync(ProjectRenamingArgs e, CancellationToken ct) => ValueTask.FromResult<Veto?>(null);

    // "After" hooks: the action happened.
    ValueTask<Report?> NoteCreatedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> NoteUpdatedAsync(NoteArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> NoteRenamedAsync(NoteRenamedArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> NoteMovedAsync(NoteMovedArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> FolderCreatedAsync(FolderArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> ProjectCreatedAsync(ProjectArgs e, CancellationToken ct) => Report.Nothing;
    ValueTask<Report?> ProjectRenamedAsync(ProjectRenamedArgs e, CancellationToken ct) => Report.Nothing;
}

/// <summary>A refusal. The reason is shown to the user, so write it for them.</summary>
public sealed record Veto(string Reason);

/// <summary>What a notification or "after" hook did, told back so the user can see it. Return null for nothing.</summary>
public sealed record Report(string What)
{
    public static ValueTask<Report?> Nothing => ValueTask.FromResult<Report?>(null);   // did nothing
    public static ValueTask<Report?> Of(string what) => ValueTask.FromResult<Report?>(new Report(what));
}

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
    /// Re-reads the open projects' folder trees, so files the plugin just made or changed appear. Does nothing if
    /// no project is open. Safe to call from any thread.
    /// </summary>
    void RefreshProject();

    /// <summary>
    /// Re-reads one folder of an open project. Does nothing if the folder isn't inside an open project.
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
- `Notify` puts the message at the right of the window's footer, as `Plugin name: message`, and in the list of what
  plugins did this session. It stays until something newer comes. It is the same place as a hook's `Report`, which is
  the better way to say what a hook did; `Notify` suits something that isn't an answer to a hook. Blank messages are ignored and messages over 500 characters are cut.
- Several projects can be open at once, in tabs, and one project can have more than one tab. `RefreshProject` re-reads
  the tree in every tab, and `RefreshFolder` in the tabs of the project holding the folder; it doesn't re-read just that folder. The same folders
  stay open and the same item selected. A relative path is ignored.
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
tree. `ProjectOpened` fires when the user opens a project's first tab; `ProjectClosed` when its last one is closed.

### What counts as each event

- `NoteCreating` / `NoteCreated`: a note made with New note, or a file imported into the project (drag and drop,
  paste, import). Not an image saved from the editor into a note's assets folder.
- `NoteSaving` / `NoteUpdated`: Jot writing a note's text, whether the user saved or autosave did. Only saves made
  inside Jot count. A change made by another program, or by a plugin writing a file itself, raises nothing. This is
  also what stops a plugin that writes a file from being called back about its own write.
- `NoteRenaming` / `NoteRenamed`: giving a note a new title. The file keeps its name; the first heading changes.
- `NoteMoving` / `NoteMoved`: moving a note or folder to another folder, and renaming a folder or a file (Rename file…),
  where the target folder is the one it is already in. Changing only a folder's title raises nothing.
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
- **Say what you did.** These hooks return a `Report?`. When the plugin did something (wrote a file, changed a note),
  return `new Report("Added a line to Activity")`, or `Report.Of("...")` from a non-async method. Return null, or
  `Report.Nothing`, when it did nothing: nothing is shown. The text is for the user and is shown after the plugin's
  name, so leave the name out; it is one line, and over 200 characters is cut. The latest report is shown at the right
  of the footer. Pointing at it lists every report from the session, newest first (the last 1,000). A call that
  timed out or threw reports nothing, whatever it had decided.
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
- Plugins in scope of the action (see "Places and scope") are asked **all at once**, so the wait is the slowest
  plugin's, not the sum. The answers are read in load order, which is root first, then project, then folder. The first
  `Veto` wins and the action doesn't happen. The later plugins were asked too, since they were running already.
- Each plugin gets 5 seconds per hook. If it throws or the timeout passes, that counts as "no objection" (**fail
  open**) and the problem is logged. A broken plugin must never stop a user from working on their own notes.
- **A plugin that keeps missing is left out.** After two misses in a row (a timeout, or the user choosing **Skip**)
  its "before" hooks are not called for 5 minutes. Then it is asked again: an answer in time clears its record, and
  one more miss leaves it out for another 5 minutes. It still gets its notifications and "after" hooks, and nothing
  about it is switched off. The footer says when this happens, and Administration shows it as the plugin's latest
  problem.
- **The footer says when Jot is waiting.** If a plugin hasn't answered within about 0.4 seconds, the right of the
  footer shows a spinner and "Waiting for *Name* before saving…", with a **Skip** button. Skip stops waiting: the
  action goes ahead as though the plugin had no objection, and the plugin gets a miss. Answers that come sooner never
  show.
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
| `ProjectOpened` / `ProjectClosed` | `ProjectTabsViewModel`, when a project's first tab opens and its last one closes |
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
  raises `JotStarted`, once, to all of them. The tabs left open last time are reopened after that, which raises
  `ProjectOpened` and `NoteOpened` for them. A plugin that is slow to start holds the spinner up for at most its 5
  seconds. Walking a very large project can slow startup; the depth limit is there to bound it.
- **Closing:** the window first asks the open page to save, then raises `ProjectClosed` for each open project and waits
  for `JotClosing` (at most 3 seconds) before it closes.
- **`ProjectOpened` / `ProjectClosed`:** a project is open from when the user chooses it until they close the last tab
  on it, change the notes folder, or close Jot. Several can be open at once. Choosing an open project again, opening
  another tab on it, or switching tabs raises neither. Opening Administration closes nothing: the tabs are there on the way back. Closing a project does not raise `NoteClosed` for the note that was open in it.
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
- A viewer can claim any extension but the ones Jot shows itself: `.md`, `.txt`, `.png`, `.jpg`, `.jpeg`, `.pdf`. Others, including `.csv`, are shown by the viewer in its place instead of as text. An extension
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

## Approving plugins

Status: **built** (steps 25 to 29). **Jot asks, at launch, about every plugin it hasn't been told about, before any of
that plugin's code runs.** An earlier version of Jot loaded every plugin in a notes, project or folder `plugins` folder
without asking; the warnings no longer say so.

### What counts as "been told about"

A plugin is the folder `<place>\plugins\Name`. It is **approved** when the user has said yes to this folder with these
contents. Jot keeps the list in `<data folder>\approved-plugins.json`: per user, on this computer, never in the notes
folder, which gets synced, shared and cloned. An entry is the folder's full path (compared as places are), a
fingerprint, the name, and when it was allowed. Nothing in a project or folder can mark a plugin approved.

- **The fingerprint** is a SHA-256 over every file in the plugin folder and its subfolders except `.pdb` files, taken in
  path order and covering each file's relative path and bytes. A changed DLL, a swapped or added dependency, a changed
  `deps.json` or a native library gives a new fingerprint and the user is asked again, shown as **Changed since you
  last allowed it**. A moved folder (a different path), a copy on another computer, or a notes folder that was changed
  all count as new. A rebuilt `.pdb` alone doesn't.
- Folders that Jot already turns away without running anything are not asked about, and are listed as before: no
  `Name.dll`, not a .NET assembly, or built for a contract version that isn't supported (Failed or Refused).

### The popup

Shown over the main window while Jot starts, before the first page and before any plugin is made, only when at least
one plugin needs an answer. It cannot be skipped by clicking outside it.

- Heading "New plugins found", the not-sandboxed warning in full ("Plugins are not sandboxed. … Only use plugins you
  really, really trust.") and one line saying that a plugin which arrived inside a project or folder someone sent
  runs with your access as soon as you allow it.
- One card for each plugin that needs an answer, in call order: its folder name, where it is (Notes folder, Project:
  work, Folder: work\meetings), its version, its full path, how many files and how big, and either **New** or **Changed
  since you last allowed it**. The plugin's own name and what it does are not known until it runs, so they aren't shown.
- A choice on each card, **one choice for each plugin** (decided): **Allow** (load it now, and remember), **Not now**
  (the default: don't load it this time; ask again next launch), **Remove** (delete its folder). Remove is never the
  default and isn't carried out until the user confirms on a second step that lists the folders, with Delete and Back
  buttons. The folder goes to the Recycle Bin on Windows (and, elsewhere where the system can't, is deleted outright,
  which the confirmation says). If it can't be removed the user is told and the plugin is treated as Not now.
- One button, **Continue**, carries out all the choices. Closing the window, Escape and the title bar's close button
  all mean Not now for every plugin.
- Allowed fingerprints are written when Continue is pressed. If the file can't be written, the plugins still load this
  time, the user is told once that Jot couldn't remember the choice, and it asks again next launch.
- Not now for a plugin leaves it out of this run only: it hears nothing and offers nothing. It shows in Administration
  as **Not allowed**, "You didn't allow this plugin at start-up. Jot asks again next time it starts." A removed plugin
  isn't listed.

### How it fits the loader

- Finding stays as it is. The loader's work is split into **Discover** (find folders, read their metadata without
  running anything, take fingerprints) and **Load** (make the approved plugins). `IPluginCatalog` gets
  `Discover()`, which gives each candidate's folder, place, version and state (`Approved`, `New`, `Changed`), and
  `Load(allowed)`, which makes only the folders it is given. `PluginStatus` gains `NotAllowed`.
- The default is safe: with no answer given, nothing unapproved loads. A call to `InitializeAsync()` or the old `Load()`
  without an answer only loads what is already approved. Tests that want every plugin say so by replacing the approvals
  service.
- `IPluginApprovals` (in `Jot.Services`) holds the list: `IsApproved(folder, fingerprint)`, `Approve(...)`, saving to
  the data folder. A damaged or unreadable file means nothing is approved.
- The main window's start-up does the asking: `Discover()`, then the popup for what is pending, then `Load(allowed)`,
  then plugins start as now. A first run with no notes folder yet finds nothing to ask about.

### Logging

`jot.log` records each decision by folder name and place, never contents: "Plugin Jot.Plugins.Excel (Project: work)
allowed", "… not allowed this time", "… removed". The `plugins.log` warning keeps saying plugins aren't sandboxed; its
wording stops saying they were "loaded without asking".

### Not in this step

Allowing or blocking from Administration (a plugin can only be answered at launch), remembering a No, an environment
variable or setting that skips the popup, trusting a publisher or a signature, and anything that would let a plugin
change its own approval. Plugin authors rebuilding a plugin change its DLL and so are asked at each launch; that is
the price of the design (see "Open points").

## Removing a plugin

Status: **designed, not built.** Administration gets a **Remove** button on every plugin row. It deletes the folder
that holds the plugin (`<place>\plugins\Name`) and **resets its approval**, so a plugin installed there again is a new
plugin and Jot asks about it again at launch. It is the Administration counterpart of Remove in the launch popup, and
uses the same remover.

### What Remove does

- The row's **Remove** button opens a confirmation card on that row (as the notes folder change does), never deletes
  at once. It names the plugin, shows its place and full folder path, and says what will happen:
  the folder goes to the Recycle Bin (deleted for good where Jot has no Recycle Bin, and it says so), Jot forgets that it
  was allowed, and a plugin put back in the same place is asked about again. **Cancel** leaves everything as it was.
- **A plugin that is running can't be deleted while Jot has it open** (a loaded DLL is locked until Jot closes). So for
  a plugin whose status is Loaded or Failed, the confirmation says **Jot will restart to remove it**, with the buttons
  **Restart and remove** and **Cancel** (decided). Cancel does nothing at all.
- A plugin that was never loaded (status **Not allowed** or **Refused**) has no lock on it: it is removed straight away,
  with no restart, and its row disappears. (If the folder still can't be removed, the user is told why and the row stays.)
  This split is my reading of "tell them the app will be restarted"; say so if every Remove should restart.
- **Forgetting the approval** deletes that folder's entry in `approved-plugins.json` (`IPluginApprovals.Forget`). It is
  done whether or not the folder could be deleted, since a plugin that is still there and no longer allowed is the safe
  side to err on.

### The restart

- **Restart and remove** writes the folder to a list of pending removals, `<data folder>\pending-plugin-removals.json`
  (per user, in the data folder, never in the notes folder), then closes Jot **the way closing Jot always works**: the
  open page gets its chance to save, and the plugins are told Jot is closing. If closing is held back because a page
  couldn't save, the restart is cancelled, the pending removal is dropped and nothing is deleted.
- Once the close is going ahead, Jot starts a new copy of itself with `--wait-for-exit <process id>` and exits. The new
  copy waits (up to 15 seconds) for the old one to be gone, so no DLL is locked, and **before it looks for plugins** it
  works through the pending list: deletes each folder (Recycle Bin), forgets its approval, logs it, clears the list.
  Anything it can't remove is logged and shown to the user once as a notification; the plugin then comes up in the
  normal way (and, no longer approved, in the popup).
- If the new copy can't be started, Jot still closes, and the removal happens at the next launch, because the list is
  already written. There is no single-instance lock in Jot today, so nothing else needs to change for a second copy.
- Only a folder directly inside a folder called `plugins` can be removed this way; the pending list is read as data and
  checked again, because the file is in a place a program could write to.

### Telling installations apart

The same plugin can be installed in several places (the notes folder, projects, folders inside them), and each is its
own plugin with its own approval (see "Approving plugins"), unless one place is inside another: then only the copy in the
place above is used (see "The same plugin below a place that has it", in the steps). Each Administration row shows enough
to tell them apart:

- the **place**, as now (Notes folder, Project: work, Folder: work\meetings), on the detail line;
- a new line with the **full folder path**, in the monospace path style;
- the version, as now;
- when the same plugin name appears on more than one row, the **name is followed by its place**, "Excel workbook
  (Project: work)", so the headings differ too.

The Remove confirmation repeats the place and the full path, so what is about to be deleted is never ambiguous.

### Not in this step

Allowing a plugin from Administration, removing several at once, an undo other than the Recycle Bin, removing a plugin
folder that sits outside a `plugins` folder, and restarting Jot for any other reason.

## Administration

A "Plugins" list in the Administration section (read-only apart from **Remove**, see "Removing a plugin"), under a warning that plugins are not sandboxed (see
"Discovery and loading"), which is always shown. One row per plugin folder found, at any level:

- name (the plugin's `Name`, or the folder name if it failed to load), version (from the DLL), folder
- **where it is**: its scope and place, as "Notes folder", "Project: Work" or "Folder: Work\Meetings" (the folder
  relative to the notes folder), so a plugin that came with a copied project can be seen and found
- the **full folder path**, and, if the same plugin name is on several rows, the name followed by its place (see
  "Removing a plugin")
- status: Loaded, Failed, Refused or Not allowed
- a **Remove** button
- the last error, if any (load failure, or the latest hook exception or timeout), with when it happened
- hooks it overrides, the file types it offers (see "File type plugins"), and the extensions it shows (see "File viewer plugins")

Rows are in call order, which groups them: the notes folder's first, then each project in alphabetical order with the
folders inside it. The place is the first thing on each row's detail line ("Notes folder", "Project: work", "Folder:
work\meetings", the last two as folder names relative to the notes folder). There are no group headings. The section
also shows the notes folder's `plugins` path, the plugin log path (the Storage card shows the logs folder), and a warning once the notes folder has been changed
(`IPluginCatalog.NotesFolderChanged`) that Jot must be restarted to load that folder's plugins, and that the plugins
listed hear nothing about the new folder. The list itself is read when the page is built, so it keeps showing what
was loaded at startup.

No on/off switches in v1. To disable a plugin, use **Remove** (or remove its folder yourself and restart).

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
`NoteUpdated`, which doesn't carry it, can skip autosaves). It ignores saves of `Activity.md` itself. When Jot starts it also shows "Hello From Sample Plugin" in the footer, with `host.Notify`.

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
- Delete hooks. Deleting a file or folder raises only `NoteClosed`, for one that was open; the hooks can be added later without breaking existing plugin DLLs
- Per-plugin enable/disable, or fail-closed behaviour for a plugin that wants it
- Any sandbox. Plugins are fully trusted code
- Loading plugins found after startup, such as a new project's, or the new notes folder's after it is changed
- Plugins that see across places, for example a folder plugin that also wants a sibling folder. Use a higher level
- A host API for creating or reading notes; plugins do their own file I/O

## Open points

- Whether starring a note should raise something (a `NoteStarred` hook) once someone needs it.
- Whether a plugin that keeps timing out should be skipped for the rest of the session.
- Whether `RefreshProject` should also reload the open note when its file changed on disk, or leave that to the
  existing conflict check, which already notices a note changed outside Jot when the user next saves. This spec
  reloads it only when it has no unsaved edits, the same as the window being brought back to the front.
- Plugin authors are asked again at every launch while they rebuild a plugin, because its DLL changes. A way for a
  developer to skip that (a setting, an environment variable) is a hole as well as a help, so it is left out of
  "Approving plugins" until someone needs it.
- Whether the fingerprint should also cover the plugin's `.pdb` files (it doesn't: a symbols file can't run), and
  whether a plugin's place being approved (rather than each plugin in it) would be wanted for a folder someone fills
  with many plugins.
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
    `.jpg`, `.jpeg`, `.pdf`, and `.txt` since step 35; `.html` and `.htm` were on the list until step 34); a plugin whose `Extensions` throws or hangs is switched off whole and shown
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
    package and its style includes stay, as Jot.Mvvm brings them anyway. Tested with the real plugin loaded from its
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

Approving plugins (see "Approving plugins") comes next, in this order. All of steps 25 to 29 are done:

25. **Done.** `IPluginApprovals` in `Jot.Services` and the fingerprint: SHA-256 over the plugin folder's files in
    path order, `.pdb` files left out; `approved-plugins.json` in the data folder (read, written to a temporary file and
    moved into place; unreadable or damaged means nothing approved). Tested: the same folder gives the same
    fingerprint, a changed byte, a swapped dependency, an added file, a changed `deps.json` or a renamed file gives
    another, a changed `.pdb` doesn't, a moved copy is a different entry, and a corrupt file, a missing one and an
    unwritable one behave as described.

    Built as `PluginFingerprint` (public, static; null when the folder is missing or a file can't be read, and above
    2000 files), `IPluginApprovals` with `ApprovalState` (`Approved`, `New`, `Changed`) and `PluginApproval`, and
    `PluginApprovals`, registered as a singleton. Paths are compared as `EventReach` does them (ignoring case on
    Windows only) and an entry for a folder that is Approved again replaces the old one. A list that can't be saved
    still counts for the rest of the run, and the failure goes to `jot.log`. A harness of 48 checks passes.
26. **Done.** The catalog split: `Discover()` (folders, place, version, fingerprint, state `Approved`, `New` or
    `Changed`, with nothing run) and `Load(allowed)`; `PluginStatus.NotAllowed` with its Administration wording; the old
    `Load()` and `InitializeAsync()` loading only the approved. Earlier harnesses replace the approvals service with one
    that approves everything. Tested: nothing unapproved is made (a plugin whose constructor writes a file leaves no
    file), approved ones load as before, a changed one is `Changed`, folders without a DLL or with a bad contract aren't
    asked about, scope and order are unchanged.

    Built as `IPluginCatalog.Discover()` (gives `PluginCandidate`s: folder, place, version, fingerprint, state, file
    count and size; runs once; reads DLLs as data only), `Load()` (the safe default: loads the approved) and
    `Load(allowedFolders)` (runs once; paths are compared as places are). `PluginLoader` is split into `ListFolders`,
    `Discover` and `LoadAll`, which lists a folder `NotAllowed` only after it has passed the checks that turn a folder
    away, and before any of it is loaded. `Load` hashes an allowed folder again and doesn't load it if its files are no
    longer what `Discover` saw (a plugin can't be swapped between the popup and the load), nor one whose files couldn't
    all be read. `PluginCandidate.CanBeAllowed` is false for that case, so the popup offers no Allow for it. Not-allowed
    plugins are written to `plugins.log` as information, not warnings. Administration shows the status "Not allowed" in
    the accent colour with the reason as a plain note, not red; the full row check is in step 29. (The `plugins.log`
    notice and the banner were reworded in step 28.) Harnesses (a 34-check
    `Gate` run and the earlier ones, which replace the approvals service with an approve-all one) pass.
27. **Done.** The popup: a window and view model with the cards, the three choices (Not now by default), Continue,
    close meaning Not now, and the confirmation step for Remove (Recycle Bin where the system has one). Tested headless:
    what each card shows, each choice's result, Escape and close, the confirmation's Back and Delete, a folder that can't
    be removed.

    Built in `Jot.App/Sections/PluginApproval`: `PluginApprovalWindow` (`AskAsync(viewModel, owner)` shows it over the
    main window and waits), `PluginApprovalViewModel` (steps Choose, Confirm and Report; `Result` gives the plugins
    to allow, those left for now and those removed) and `PluginApprovalCard`. `IPluginFolderRemover` does the removing,
    only inside a folder called `plugins`, never a link, to the Recycle Bin on Windows and for good elsewhere (the
    confirmation says which). Enter is Continue, so with nothing changed it means Not now; it never deletes. Closing the
    window in the middle of a removal is held off until the removal is over. Unreadable plugins have no Allow. A
    headless run of 60 checks passes, with a real mouse and keyboard, the owner-window case, the real remover (and a
    junction), and pictures of the first two steps looked at. Nothing calls the popup yet: step 28 does.
28. **Done.** Start-up: the main window runs Discover, the popup for what is pending, then Load with the answer,
    writes the approvals and logs each decision. A write that fails tells the user once. The warnings are reworded (the
    Administration banner, the `plugins.log` line, `UntrustedNotice`, the `IJotPlugin` documentation and this spec's
    callout stop saying plugins load without asking). Tested through the main window's start-up with plugins at the
    notes folder, in a project and in a folder: first launch asks, an allowed plugin loads and isn't asked again, a
    declined one is left out and asked again, a changed one is asked again, a removed one is gone.

    Built: `MainWindowViewModel.StartPluginsCoreAsync` runs `Discover()`, asks through `IPluginApprovalPrompt` (the real
    one opens `PluginApprovalWindow` over the main window, waiting for it to be on screen) for the plugins that need an
    answer, saves the allowed ones, and calls `Load(allowed)`. A popup that throws allows nothing and Jot starts anyway.
    A save that fails logs a warning and shows one toast; the plugins still load this time. `jot.log` has a line for each
    decision by folder name and place, and none of a plugin's contents. `PluginLoader` leaves out a folder that is gone
    by loading time, so a removed plugin isn't listed. Reworded: the Administration banner, `UntrustedNotice`, the
    `IJotPlugin` documentation and this spec's callouts. A headless run of 31 checks passes, through the real `MainWindowViewModel`
    with a scripted popup and the real approvals file. The real application is started in step 29.
29. **Done.** Administration shows Not allowed rows; the whole set is run together; the real app is started with
    a new plugin (the popup appears and the app waits for it) and with approved ones (no popup). The Excel and Sample
    plugins already installed are asked about once on the next launch.

    Checked: a headless Administration run with a not-allowed plugin, a changed one and a loaded one (status "Not allowed"
    in the accent colour, the reason as a plain note, no hooks or types lines, the banner's new wording; 11 checks). The
    whole set of harnesses was run together and passes (approvals 48, gate 34, file types 32, scope 10, viewers 39, logs 30,
    Administration 9 and 11, new-file 30, the 36-check view-model run, popup 60, main-window start-up 31). The real
    application was started four times against a scratch data folder and notes folder, driven through Windows UI
    Automation, with the real Excel plugin and two test plugins that leave a file behind when made:

    1. Three new plugins: the popup appeared over the main window, with the app waiting behind it; no plugin had run
       while it was up (no marker files, no `plugins.log`); Allow on two and Continue loaded those two, left the third out,
       wrote the list, and `jot.log` and `plugins.log` said what happened. The app closed with exit code 0.
    2. Next launch: only the plugin that had been left out was asked about; closing the popup with its close button
       loaded the allowed two and left that one out again.
    3. With the left-out one removed: no popup at all, the allowed ones loaded, the app was running and responding.
    4. A file added to an allowed plugin: the popup came back for it, shown as "Changed since you last allowed it",
       and declining kept it from running.

    Not tried in the real window: Remove (covered headless, with the real remover in a separate run), and the Excel
    plugin's viewer after allowing it. The Excel plugin in the user's own notes folder will be asked about once at their next
    launch; no other plugin was looked for.

Removing a plugin from Administration (see "Removing a plugin") comes next, in this order. All of these steps are done:

30. **Done.** `IPluginApprovals.Forget(folder)` (saves the same way as `Approve`), the list of pending removals in the
    data folder (read as data, damaged or missing means none, written to a temporary file and moved into place), and a
    service that removes a folder and forgets its approval, using `IPluginFolderRemover`. Tested: Forget leaves the others
    and survives a new run; Forget of an unknown folder does nothing; the pending list round-trips, and a corrupt, missing,
    unwritable or hostile one (paths outside a `plugins` folder, links, `..`, a drive root) removes nothing.

    Built: `IPluginApprovals.Forget(folder)` (false if the list couldn't be saved, though the folder is forgotten for
    the run). `IPluginRemovals` / `PluginRemovals` in `Jot.App/Support/Services`, registered as a singleton:
    `AddPending` (refuses anything but a full path to a folder directly inside a `plugins` folder, and says false if
    the list can't be saved, so no restart is ever relied on without a list), `Pending`, `DropPending`,
    `RemoveNowAsync` (removes with `IPluginFolderRemover`, forgets the approval whether or not the folder went, logs
    it to `jot.log` by full path) and `ProcessPendingAsync` (does each, gives an outcome for each, then empties the
    list even for a failure, so a folder that can't be removed isn't tried at every start). The list is checked
    entry by entry when it is read: a bad entry is ignored with a warning; a file that can't be parsed, holds numbers or
    is empty means nothing is pending. A run of 47 checks passes (with the real remover for the end-to-end case), and
    the approvals, gate, start-up, file-type and view-model runs still pass. Nothing calls any of this yet.
31. **Done.** Restart: `--wait-for-exit <pid>` in the new copy, the pending removals worked through before
    `Discover()` in `MainWindowViewModel.StartPluginsCoreAsync`, a restart request that goes through the main window's
    normal close and starts the new copy only once the close is going ahead, is cancelled if the close is held back, and
    still closes if the new copy can't start. Tested headless: the close path (a page that can't save holds it back),
    the order of events, and the start-up processing with a pending list.

    Built: `IAppRestarter` / `AppRestarter` (`Request()` closes the main window as the user would; `Cancel()` and
    `StartNewCopyIfRequested()` are called by `MainWindow`'s close path, the first when a page holds the close back, the
    second after the plugins have been told Jot is closing; `WaitForPreviousCopyAsync()` reads `--wait-for-exit <pid>` and
    waits up to 15 seconds, ignoring a missing, non-numeric or impossible id), `ISelfLauncher` / `SelfLauncher` (starts the
    same executable, or `dotnet` with the DLL, with the flag), and `IUserNotices` for a warning toast. At start-up
    `MainWindowViewModel` waits for the old copy and works through the pending removals first of all, before looking for
    plugins, so a removed plugin is never listed or asked about; a folder that can't be removed is told to the user once, logged, and
    the plugin then comes up like any new one. A pending list is also worked through at a start without the flag, which is
    what happens when the new copy couldn't be started. A run of 44 checks through the real `MainWindow` and
    `MainWindowViewModel` passes (a stand-in launcher, a real second process for the waiting), as do the earlier runs.
    The real launcher is first used in step 33.
32. **Done.** Administration: the Remove button and its confirmation card (restart wording for Loaded and Failed,
    immediate for Not allowed and Refused), Cancel, a row removed after an immediate removal, the full path line, and the
    place after the name when a name repeats. Tested headless: what each row shows with the same plugin installed in three
    places, each confirmation, Cancel, an immediate removal that works and one that can't, and a restart request.

    Built: every row has a Remove button, which opens a confirmation card on that row (never deletes at once). The card
    names the plugin and its place and full path, says the folder goes to the Recycle Bin (or is deleted for good where
    there is none), says Jot forgets that it was allowed, and, for a Loaded or Failed plugin, that Jot has to restart
    ("Restart and remove" / "Cancel"). Only one row asks at a time. For Not allowed and Refused the button says "Remove",
    the folder goes straight away, the approval is forgotten even if the folder can't be removed, and the row disappears
    with a message; if it can't be removed the row stays and says why. "Restart and remove" writes the folder to the
    pending list first, then asks Jot to close the normal way; if the list can't be saved or there is no window to close,
    nothing changes and the row says so. The full folder path is a line on every row, and when a plugin name appears on
    more than one row each heading gets its place after it ("Marker (Project: work)"). `PluginRow` gained the confirmation
    texts and commands, `IPluginRowHost` is what the page implements, and `AdministrationViewModel` takes
    `IPluginRemovals` and `IAppRestarter`. A run of 41 checks (the same plugin in three places plus a not allowed, a changed,
    a refused and a failed one, real mouse clicks, a stand-in launcher) passes, as do the approvals, gate, start-up,
    restart, popup, removals, file-type and view-model runs. The restart itself is only seen in the real application in step 33.
33. **Done.** The real application, started with the same plugin in two places and the Excel plugin: remove the
    never-loaded one (no restart, folder gone, asked about again when put back), remove a running one (the confirmation,
    Cancel, then Restart and remove: Jot closes, comes back, the folder is gone, the approval is gone, `jot.log` says so),
    and put it back to see the popup ask again; the whole set of harnesses is run together.

    Built: nothing new; this step is the check. Run with the real `Jot.App.exe`, its own data and notes folders, and
    the real Excel plugin copied from the installed one, driven through Windows UI Automation:
    - First start: one popup for the three plugins (the same plugin in the notes folder and in a project, and Excel),
      each told apart by place and full path. Two were allowed and one left as Not now: "2 loaded, 1 not allowed".
    - The not-allowed one, removed from Administration: the card gave its place and full path, said the folder goes to the Recycle Bin and
      that approval is forgotten, with a plain "Remove" button and no restart wording. Pressing it: same process still
      running, folder gone (to the Recycle Bin), row gone, "Removed Alpha. Jot no longer counts it as allowed.", its entry
      gone from `approved-plugins.json`, and a `jot.log` line.
    - The running one: the card said Jot has to restart, with "Restart and remove". Cancel changed nothing (still
      running, folder there, no pending list). "Restart and remove": the old copy exited in about a quarter of a second, the
      real launcher started a new copy, no popup, the folder gone, the pending list gone, only Excel left in
      `approved-plugins.json`, and `jot.log` reads "Restarting Jot to remove plugin folders that are in use", "Plugin
      folder removed, and its approval forgotten", "Plugins removed at start-up: 1 of 1", "Plugins: 1 loaded". Excel stayed
      allowed and loaded without being asked about again.
    - Put back in the same place and in the project: the popup asked about both again (Excel not), both were allowed,
      and Administration told them apart as "Marker (Notes folder)" and "Marker (Project: work)".

    Seen in the real app: a plugin that has never loaded is listed by its folder name (the popup and the Not allowed row
    say "Alpha") because nothing has read its name from a running copy; once it loads its own name ("Marker") is used. So
    the place and the path are what tell two not-yet-allowed copies apart.

    The whole set of harnesses was run together and passes (approvals 48, gate 34, removals 47, popup 60, start-up 31,
    restart 44, administration types 9, not allowed 11, remove 41, render, viewers, file types, scope, log levels, new file,
    Excel). The two oldest harnesses (the first loader and dispatcher runs) no longer build, since they were written before
    several constructors changed; what they covered is covered by the later runs.
34. **Done.** Web pages move out of the app, as workbooks did. `.html` and `.htm` are no longer reserved: a viewer plugin
    can claim them, and `Jot.Plugins.Html` does. Jot no longer reads a web page file straight into its web view. With no
    viewer in reach the file shows "Jot has no plugin that can show web pages here. Open it in your browser to see it."
    and an **Open in browser** button, as a workbook does with Open in Excel.

    The plugin (`HtmlFilePlugin`, with `HtmlPage` doing the work, and HtmlAgilityPack to read the file) shows a cleaned
    copy: scripts, frames, plugins, `base`, refreshes, event attributes, `srcdoc` and form targets are removed, links that
    are not web, mail or the project's own are dropped, and a content security policy
    (`default-src 'none'; img-src data:; style-src 'unsafe-inline'; font-src data:; form-action 'none'; base-uri 'none'`)
    stops anything loading from the web. Pictures, style sheets (with their pictures and fonts) from inside the same
    project are put into the page; anything outside the project, from the web, or over 5 MB (8 MB all together) is left
    out and counted. Links to other files of the project become `file:` addresses, which Jot opens itself. A bar at the
    top says what was removed and has **Page** and **Source** links; Source is a `:target` section with the file as
    written, escaped, up to 2 MB.

    Checked: 27 new checks in `Jot.Tests` (449 pass). In the real app, on throwaway data, with the plugin built into a
    scratch plugins folder and approved in the popup: the page showed its heading, table, project picture and project
    style sheet, its two scripts and two web loads reported in the bar, its tracker picture empty, and Source showing the
    original file; without the plugin, the message and button. Not checked: the page as WebView2 itself draws it (the
    pictures were drawn by headless Edge from the page the plugin made, laid over Jot's window), clicking Page/Source or a
    project link inside the live web view, and the plugin approval on a machine that already has other plugins.
35. **Done.** Text becomes a plugin matter, and any file can be added. Jot itself shows and edits only Markdown notes and
    `.txt` files as text (`FileKind.Text`); every other extension is the new `FileKind.Other`. A fourth kind of plugin,
    `ITextFormatPlugin` (`Name`, `InitializeAsync`, `Extensions`), says which extensions are text; it is read after start-up
    like a viewer's list, checked the same way (`.md`, `.txt`, `.png`, `.jpg`, `.jpeg`, `.pdf` are dropped and logged),
    reaches its place and below (`IPluginCatalog.IsTextFormat(folder, extension)`), and shows in Administration as "Text
    formats: ...". A viewer for the same extension wins. `ProjectSearch` takes an optional "is this file plugin text" check,
    so those files are searched.

    A file of another kind that no viewer shows and no text format plugin claims says "Jot can't show .json files. A plugin
    could, or you can open it in the program your computer uses for it.", with **Open** and **Download**. For a program or
    script (`.exe`, `.bat`, `.cmd`, `.ps1`, `.vbs`, `.js`, `.msi`, `.lnk`, `.reg`, `.url`, `.sh` and similar) there is no
    **Open**: it says Jot keeps the file but won't open programs or scripts. Import accepts any file but a hidden one.

    `Jot.Plugins.CommonTextFormats` lists `.json`, `.jsonl`, `.csv`, `.tsv`, `.xml`, `.yaml`, `.yml`, `.toml`, `.ini`, `.cfg`,
    `.conf`, `.properties`, `.log`, `.srt`, `.vtt`, `.ics`, `.vcf`, `.bib`, `.css`, `.svg` and `.sql`.

    Checked: 477 checks in `Jot.Tests` pass, including kinds, import, and search with and without a plugin's answer. In the
    real app, on throwaway data, with the plugin built into a scratch folder and approved in the popup: `.txt` edits; `.json`
    and `.csv` open in the editor with it and say "can't show" without it; `.zip` says so either way, with Open; `.bat`
    says Jot won't open it, with no Open. Not checked: the Open button actually launching a program, saving an edited
    `.json`, and Administration's wording for the new kind.
36. **Done.** `ITextFormatPlugin.FormatForReading(extension, text)`, optional (the default gives `null`: show the file as it
    is). Jot calls it, through `IPluginCatalog.FormatForReadingAsync`, for the nearest text format plugin in reach that lists the
    extension, when a text file is shown rather than edited and again when editing ends. It has 3 seconds and may answer with
    up to 4 million characters; a throw, a timeout or a longer answer shows the file as it is and is written to `plugins.log`.
    The editor and the file keep the text as written, and the answer is never saved. The view model keeps it in
    `PlainViewText`, which the plain view shows; the Find box searches what is shown.

    `Jot.Plugins.CommonTextFormats` uses it to lay `.json` out with indentation (two spaces, letters and `<` not escaped,
    numbers keep their digits). JSON that isn't valid, has comments, or is already laid out is shown as it is.

    Checked: 10 new checks in `Jot.Tests` (487 pass). In the real app on throwaway data: a one-line JSON file opened laid
    out, switching to editing showed the original one line and left the file unchanged, and Done laid it out again. Not
    checked: a large file near the 512 KB limit, and Find inside the laid-out text.

37. **CSV and TSV as tables.** `ITextFormatPlugin` gained `TableExtensions`, `ReadTable` and `WriteTable` (all with
    defaults). `PluginCatalog` has `IsTableFormat`, `ReadTableAsync` and `WriteTableAsync` (3 seconds each, failures logged
    through `log.Problem`); table extensions count only if the plugin also lists them as text. `Jot.Plugins.CommonTextFormats`
    implements them for `.csv` and `.tsv` in `Delimited.cs`: RFC 4180 quoting, the separator taken from the first line
    (comma, semicolon or tab), and the original's line endings and final line break kept on writing.

    In the app (`ProjectViewModel.Table.cs`, `ProjectView.TableFile.cs`): `ShowsTable` makes the document view the rendered
    one, drawing `MarkdownTable.FromCells` through `ForDisplay` (at most 300 rows). **Edit** on a table opens `TableEditor`
    with the file's cells, `ForFile` set (no Align, Picture, Link or Export, since a file's cells are plain text, and a hint
    without pictures or exporting) and no picture or link inserts; each `Changed` calls `WriteTable` and puts the answer in
    `DocumentText` (latest answer wins), then restarts autosave, since autosave otherwise runs only while editing.
    **Cancel** restores the text from when the grid opened. The grid is not closed by the document text changing, nor by the
    text editor not being shown, as it is for a note.

    Checked: 17 new checks in `Jot.Tests` (504 pass). In the real app on throwaway data: a CSV with a quoted comma and
    doubled quotes opened as a table; Text showed the raw file; the grid edited a number and a quoted cell, and after Done the
    file on disk had the new values with its CRLF line endings and quoting. Not checked: Cancel, a file over 300 rows,
    semicolon files in the app, pasting from a spreadsheet into the grid, undo and redo in the grid on a file, and Find in a
    table.

38. **XML and YAML laid out for reading.** `Jot.Plugins.CommonTextFormats.Layouts` adds to `FormatForReading`. XML is read
    with `XmlReader` (no DTD, nothing fetched) and written with two-space indentation; its declaration is the file's own,
    and comments, CDATA and entities stay. Text between tags stays on the line it was on. YAML goes through YamlDotNet's
    parser and emitter with every mapping and sequence changed to block style, so comments, anchors, tags, quoting and `|`
    text stay (a blank line between entries is lost). The plugin now has a dependency, `YamlDotNet.dll`, which is built
    beside it and loaded in its own context, like the Web pages plugin's. Text that isn't valid, or is laid out already, is
    shown as it is.

    Checked: 13 new checks in `Jot.Tests` (517 pass). In the real app on throwaway data: a one-line XML file and a flow
    style YAML file opened laid out, and so did the larger sample of each, with the plugin loading its dependency. Not
    checked: a very large file, Find inside the laid-out text, and YAML with several documents in the app.

39. **The same plugin below a place that has it.** A plugin heard in a place is heard in everything below it, so a second
    copy below is only a way to be asked twice and run twice. `PluginDuplicates.Find` (in `Discover`) takes the candidates
    that have the same folder name (the DLL's name, compared without regard to case) and, for each one that has another
    in a place above it (a strictly longer path inside the other's), pairs it with the copy in the widest such place, as a
    `PluginDuplicate(Kept, NotUsed)`. `IPluginCatalog.Duplicates` lists them. Copies in places that don't contain each other
    (two projects) are not duplicates.

    The copy that isn't used is taken out of `Discover()`, so the approval popup never asks about it, and `LoadAll` gives
    it `PluginStatus.NotUsed` before anything of it is read as code, with a reason that names the place that is used and,
    if the versions differ, both versions. Administration shows it as "Not used" (a note, not a fault) with that reason,
    and it can be removed like any other. Nothing is deleted by Jot. The kept copy is used whether or not it is allowed:
    if you say "Not now" to it, neither copy runs that time, and Jot asks about it again at the next start.

    At start-up, after the approval popup so the popup doesn't cover it, `MainWindowViewModel` shows one notification, "A
    plugin is installed twice" (or "N plugins are installed twice"), a line for each saying which place is used and which
    isn't, and that the other can be removed in Administration. It is shown at every start while the second copy is there,
    and the log has a line for each. `PluginPlace.Describe` (which `PluginRow.DescribePlace` now calls) words the places.

    Checked: 10 new checks in `Jot.Tests` (527 pass), on real plugins copied into a temporary notes folder with nothing
    allowed, so none ran: the notes folder over a project, a folder in it and another project; a project over its folder
    with another project keeping its own; two different plugins that have nothing to do with each other. In the real app on
    throwaway data: with the plugin in the notes folder and in a project, the popup asked about one plugin, the
    notification appeared after it, and Administration showed the notes folder's copy as Loaded and the project's as Not
    used, with the reason. Not checked: three levels in the real app, or removing the unused copy from its row.

40. **A colour for each level of indentation.** `ITextFormatPlugin.LevelExtensions` (default none) names the extensions whose
    layout shows grouping by indentation; `PluginCatalog` keeps those that are also text extensions, as for tables, and
    `IPluginCatalog.IsLevelFormat` answers for a folder. `Jot.Plugins.CommonTextFormats` lists `.json`, `.xml`, `.yaml` and
    `.yml`.

    `Jot.Services.Text.IndentLevels.Of` gives each line a level: its leading spaces (a tab is four) divided by the smallest
    indent in the text, at most 24. A blank line takes the shallower of the lines around it, so a group goes on through it.
    Nothing is returned for a text with no indentation or over 30,000 lines. `ProjectViewModel.PlainViewLevels` holds it for
    the text the plain view shows (the laid-out text, as it arrives) when the file is one of these and isn't being edited.

    `LevelBands` (Jot.App) is a control under the plain view's text block, in the same grid so the zoom applies to both. It
    draws from the text block's own `TextLayout`, so wrapped lines are coloured with their line. For a line at level d it
    fills, for each level k up to d, the width of one indent from where level k's group begins, in a stronger tint (the spine);
    for the line's own level it then goes on to the right edge in a lighter one. So a group is a stripe that starts at its
    first line and stops after its last, and the line that opens or closes it is the colour of the level outside. Every level
    is a shade of one blue (hue 215), the darkest for the level nearest the outside and a little lighter for each level in,
    through eight shades, the last used for every level deeper; the spine is the same blue a little brighter. They are solid,
    and the lightest is still dark enough for light text, because the app only has a dark theme. The editor isn't coloured.

    Checked: 10 new checks in `Jot.Tests` (537 pass). In the real app on throwaway data: the sample JSON, XML and YAML each
    opened with levels coloured, a YAML list's items each starting a stripe, and the text still selectable. Not checked: a
    light background, zoomed text, a long line that wraps, Find highlighting over the colours, and a file near 30,000 lines.
