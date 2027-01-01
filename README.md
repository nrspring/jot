# Jot

Jot is a desktop notes app. Your notes are plain Markdown files in ordinary folders on your own disk, so you can
back them up, sync them or open them in any other program. Next to notes, Jot shows pictures and PDFs, and
**plugins** add more: web pages, spreadsheets, JSON, CSV and other text files, new kinds of file, and code that reacts to what you do.

![Jot with two projects open in tabs, showing a note with a table and a checklist](docs/images/note.png)

**New to Jot?** Watch the [complete tutorial on YouTube](https://youtu.be/IZ2qXpGDdFc) (about 10 minutes). It covers
setting up, writing, folders and tabs, links, tables, sharing and search. Plugins have their own
[plugin tutorial on YouTube](https://youtu.be/OmXpptxQl8s) (about 7 minutes): installing, using and removing them, and
writing your own.

- **Notes are files.** One Markdown file per note, in folders you can see. Nothing is locked in a database.
- **Projects** are folders of notes. Make as many as you like.
- **Tabs** keep several projects and files open, and Jot reopens them next time.
- **Room for your notes.** A compact layout gives most of the window to what you are reading or writing.
- **Links between notes** with `[[Title]]`, and notes shown inside other notes with `![[Title]]`.
- **Search** every project at once, by name or by what is written in your notes.
- **Pick up where you left off.** Starred and recently opened notes are one click away on the empty screens, and `Ctrl+P` finds any file in a project by name.
- **Keyboard shortcuts** for tabs, files and writing, listed behind the **?** button in the footer.
- **Checklists** you can tick, **pictures, stars** and drag and drop.
- **Tables** edited in the preview or as a grid, or pasted straight from a spreadsheet.
- **Paste from web pages** and documents, keeping headings, lists, tables and links.
- **Export** a note, a selection or a table to PDF, a picture or HTML.
- **Any file** can be added to a project. Plugins add file types (such as Excel workbooks), viewers (web pages, workbooks), text formats (JSON, CSV, XML, YAML) and hooks into what Jot does.

Contents: [Getting started](#getting-started) · [User guide](#user-guide) · [Keyboard shortcuts](#keyboard-shortcuts) ·
[Plugins](#plugins) · [Installing a plugin](#installing-a-plugin) · [Writing a plugin](#writing-a-plugin) ·
[The repository](#the-repository)

---

## Getting started

Jot is built with [Avalonia](https://avaloniaui.net/) on .NET. It has been built and run on Windows 11. Avalonia runs
on macOS and Linux too, but Jot has not been tried there. It has no installer or release yet, so you build it from
source.

You need the **.NET 11 SDK** (the projects target `net11.0`). Then:

```powershell
git clone https://github.com/nrspring/jot.git
cd jot
dotnet run --project Jot.App
```

To make a copy you can keep and start without a terminal:

```powershell
dotnet publish Jot.App -c Release -o publish
```

then run `publish\Jot.App.exe`.

The first time Jot starts it asks where to keep your notes. It suggests `Documents\Jot`, which is easy to find and is
backed up or synced on many PCs. The folder is created if it doesn't exist, and you can change it later in
[Administration](#administration).

---

## User guide

The first time, Jot opens to a single tab showing your projects; after that it opens as you left it. Everything happens
in tabs. The gear button in the bottom right corner opens **Administration**; press it again, or **Back to your tabs**
at the bottom left, to return.

### Projects

![A new tab listing three projects](docs/images/projects.png)

A project is a folder of notes. The Projects screen, which every new tab starts on, shows every folder in your notes
folder as a card.

- **New project** asks for a name, such as "Home Renovation", and makes a folder for it. Folder names are lowercase
  letters, numbers and hyphens (`home-renovation`); Jot keeps what you typed as the project's title.
- Click a card to open the project in that tab.
- **Recently opened** lists the last few notes and files you opened, from any project, above the project cards. Click
  one to open it in that tab, in its project. The list is kept between runs, and leaves out files that have gone.
- The circular arrow looks for projects added outside Jot. If you drop a folder into your notes folder, press it and
  Jot asks about the folder it didn't create: rename it to a folder name Jot likes (the original name is kept as the
  project's title), keep its current name, or decide later.

### Searching

The Projects screen has a box that searches every project at once. The cursor is already in it on a new tab, and
`Ctrl+Shift+F` takes you to it from anywhere: on a project's tab it opens a new one. Results replace the project cards as
you type, and `Esc` brings the cards back. The tab is named after what you are searching for.

![A search across three projects, with the matching words highlighted](docs/images/search.png)

- **What is searched:** project names, the titles and names of all files, and the text of notes, `.txt` files and the
  files a text format plugin says are text. Everything else is found by name only, as are text files over 512 KB.
- **What matches:** every word has to be somewhere in the file, whatever the capitals. Put words in quotes to find them
  together (`"oak worktop"`).
- **Order:** projects, then files whose title or name has all the words, then files where some are in the text. The most
  recently changed come first. The list stops at 200.
- **Opening:** click a result, or choose it with the arrow keys and press `Enter`. It opens in a new tab, so the search
  stays where you left it for the next one. If a tab already shows that file, Jot switches to it instead. A note or text
  file is scrolled to the match, which is selected. Opening a project goes to a tab on it, or else shows the first file
  at its top level.
- **Files kept online** by OneDrive and the like are not downloaded to be searched: they are found by their file names,
  and the results say how many there were.

Nothing is indexed, so the first search after starting your computer can be slow with thousands of notes.

### Working in a project

A project's tab has two parts. On the left are its files and folders, under the project's name and the buttons for a
new folder, a new file and a refresh. On the right is whatever you select, under a bar with its name, its star, where it
is and what you can do with it. Drag the gap between the two to resize the list.

**The list keeps up with other programs.** Files and folders added, removed or renamed outside Jot, by a script, an AI
tool or a sync service, show up by themselves in every open project tab, usually within a few seconds (longer where the
disk is slow to read). Only the list changes: open folders, your selection and the document you are working on stay as
they are. Jot doesn't stop to ask about folders it didn't create; it lists them by their own names, and asks about any
it would rename when you press the circular arrow or next open the project.

**With nothing open,** the right-hand side lists what is **starred** in the project and what you **recently opened** in
it, so you can go straight back to your work.

![A project with no file open, listing what is starred and recently opened](docs/images/project-empty.png)

**Selecting a folder** shows the first file listed in it, and leaves the folder selected, so new notes are still made in
it. A folder with no files of its own leaves what you had open.

**Tabs** run across the top, and each keeps its own file list, open file and place while you work in the others. **+**
opens a new tab showing your projects; the one you click opens in that tab. Right-click a file and choose **Open in new
tab** for another tab on the same project with that file open. Drop a tab near the left or right edge of another tab to reorder it.
Close a tab with its **×** or a middle click; Jot saves it first, and leaves it open if it can't. Right-click a tab for
**Close all other tabs**, **Close tabs to the right** and **Close all tabs**. If any of the tabs can't be saved none of
them is closed, and that tab is shown to say why.

To see two tabs at once, drag one onto the center of another and drop it when the target tab highlights. The dragged
tab opens on the right. You can also right-click another tab and choose **Show side by side**. The right tab stays
visible while you switch tabs on the left. Drag the divider to resize the panes, and click a pane to make it active for
tab shortcuts. **Exit split** returns to a single view of the active tab.

When you close Jot it remembers the window's size and place, your tabs, the active tab and the split view if you had
one open. Each tab remembers its open file, whether you were editing it and which folders were open. The session is
kept in `session.json` beside the settings file. Tabs reopen when you use the same notes folder. Jot skips projects
and files that have gone.

| To do this | Do this |
|---|---|
| Make a note, or another kind of file | The new-file button above the file list. With no plugins it makes a note; with plugins that offer file types it opens a small menu. It is made inside the selected folder. |
| Make a folder | The new-folder button, next to it. It is made inside the selected folder. |
| Rename the project | Click its name above the file list, type, and press `Enter` (`Esc` cancels). |
| Rename a folder | Right-click it in the list and choose **Rename…**, or select it and press `F2`. What you type is the folder's title; on disk it is named in lowercase letters, numbers and hyphens. Open files, stars and links to what is in it follow. |
| Rename a note | Click its title above the note. This changes the note's title (its first heading); the file keeps its name. |
| Rename a file | Right-click it in the list and choose **Rename file…**, or select a file that isn't a note and press `F2`. This changes the file's name on disk (a new note's name is made the same way: lowercase letters, numbers and hyphens), and the file keeps its ending (`.md`, `.xlsx`). A note's pictures folder, its star, links to it from other notes and any tab it is open in follow. A name already in use is refused. |
| Star a file or folder | Right-click it in the list, or for an open file use the star beside its name. What is starred is listed first in the folder it is in. |
| Open a file in another tab | Right-click it and choose **Open in new tab**. |
| Go to a file by name | `Ctrl+P`, then type part of its name and press `Enter`. It looks through the whole project, including folders that are closed. |
| Open a folder outside Jot | Right-click it in the list and choose **Open in File Explorer** (**Open in Finder** on a Mac). |
| Move files and folders | Drag them onto another folder in the list, or onto the left margin of the list to move them to the project root. Hold the pointer near the top or bottom of the list while dragging to scroll. To move several at once, pick them with `Ctrl`+click, or `Shift`+click for a run of them, then drag any one of them. Links in notes to what you move, and from it, are updated. |
| Add files from outside Jot | Drag them onto the file list. They are copied into the project. Any file can be added except a hidden one (a name starting with a dot, such as `.env`). What Jot can then do with it depends on its kind (see [Other kinds of file](#other-kinds-of-file)). |
| Copy a full path | Right-click a file or folder and choose **Copy full path**. |
| Delete files and folders | Right-click one and choose **Delete…**, or select it and press `Delete`, then confirm. To delete several at once, select them with `Ctrl` or `Shift`+click first, then right-click any one of them. |
| Check at once for changes made by another program | The circular arrow above the file list. |

**Deleting** asks first, naming what will go. A note takes its pictures folder (`plan.assets`) with it, and a folder
takes everything in it. If any of that is open in a tab, the tab closes it. On Windows it goes to the Recycle Bin;
where there is none to use (macOS, Linux, a network or removable drive) it is deleted for good, and the question says
so. Pictures that had already been moved to `.trash` stay there until they are cleared out (see [Notes](#notes)). A
folder holding a plugin that Jot is using can't be deleted until the plugin is removed in
[Administration](#administration).

![The question Jot asks before deleting a folder](docs/images/delete.png)

### Notes

A note is a Markdown file. It is listed by its first heading, or by its file name (without `.md`) if it doesn't start
with one. Select it and you see it formatted. **Edit** switches to the Markdown source, and **Preview** switches back.

![Editing a note's Markdown](docs/images/edit.png)

- **Saving.** Jot saves as you pause typing, and the bar says "Unsaved changes" until it has. `Ctrl+S` saves straight
  away, and closing the window saves too. There is no Save button.
- **Checklists.** A list item starting `[ ]` or `[x]` (`- [ ] Order the tiles`) is shown with a box, and in the preview
  the list is [edited where it stands](#checklists). Boxes in a note shown inside another note can't be ticked there.
- **Where a note opens.** A note you open starts at its top, whatever you had scrolled to in the one before.
- **Highlighting and line breaks.** `==like this==` is shown highlighted, and `<br>` starts a new line, which is the
  way to get two lines in a table cell. Both are shown as typed inside code.
- **Spacing.** Extra blank lines are kept as space in the preview, and a `<br>` on a line of its own is an empty line.
  Many other Markdown tools show any number of blank lines as one gap.
- **Pasting formatted text.** Copy from a web page, an email or a word processor and paste (`Ctrl+V`) into a note:
  headings, bold and italic, lists, links, quotes, code and tables are written as Markdown. Colours and fonts are left
  behind, and Markdown has no merged cells, so a cell spanning several columns or rows is followed by empty ones.
  Pictures stay linked to where they are on the web rather than being copied into your notes. `Ctrl+Shift+V`, or
  **Paste as plain text** on the right-click menu, pastes just the text.
- **Insert.** While editing, **Insert** (or right-click in the text) adds a picture, a link, a checklist box, a
  highlight, today's date or a dividing line.
- **Links.** **Link** (`Ctrl+K`) asks where to: type a web address, or pick a note or file in the project. Any text
  you had selected becomes the link's words.
- **Links between notes.** You can also type them: type `[[` and Jot offers the project's notes.
  `[[Contractor contacts]]` links to the note with that title (or file name). `![[Contractor contacts]]` shows that
  note inside this one. You can add a heading (`[[Kitchen plan#Open questions]]`) or your own wording (`[[Kitchen plan|the plan]]`). If two notes have the same
  title, the one nearest the current note wins, or start the link with folders (`[[quotes/Joinery quote]]`).
- **Web addresses** in a note are clickable.
- **Pictures.** Paste a picture (`Ctrl+V`), drag picture files onto the text, or choose them with **Insert**. Jot
  copies each into a folder beside the note, named after it (`plan.md` keeps its pictures in `plan.assets`), and shows
  it there. It takes PNG, JPG, GIF, WebP and BMP. A picture is shown no wider than the page or its table column.
  Right-click a picture in the preview to copy it.
- **Unused pictures** are tidied away by themselves. A minute after Jot opens, and every hour after that, a picture in
  an `.assets` folder that no note, web page or text file in your notes folder mentions is moved to a `.trash` folder at
  the top of its project. If the link comes back (an undo, a paste, a file synced from another computer), so does the
  picture. Pictures added in the last hour are left alone, unsaved text counts, and if any note can't be read nothing is
  moved or deleted. After 30 days in `.trash` a file is **deleted for good**. Jot doesn't show `.trash`; to get
  something out of it sooner, use your file manager.
- **Code.** Put code in a fenced block (three backticks) and it is shown in its own box, with long lines wrapped. Point
  at the block and a button appears in its corner: it copies the whole block.
- **Selecting text** in the preview works, and so does copying it.
- **Zoom.** Hold `Ctrl` and turn the mouse wheel to make the text bigger or smaller, in the preview or while
  editing. `Ctrl+0` goes back to the usual size. It works for other text files too, applies to every tab, and is
  remembered next time.

If the file changes on disk while you have unsaved edits in it (a sync service, another editor), Jot asks which to
keep: **Keep my version** or **Use the file's version**.

#### Tables

In the preview, click a cell to edit the table where it stands. The note is saved as you go, and the buttons under the
table are there while you are working in it. `Esc`, **Done** or a click anywhere else shows it formatted again. Cells are
shown as written while you edit. A click on a link in a cell follows it; click beside the link to edit.

While editing the text, **Table** inserts one. With the cursor in a table the button reads **Edit table**, and opens it
as a grid in a box of its own. In the preview, right-click a table and choose **Edit table** for the same box; closing it
takes you back to the preview.

![Cells selected in the table grid, with the menu to export them](docs/images/table-editor.png)

In the grid:

- `Tab`, `Enter` and the arrow keys move between cells, and `Shift+Enter` starts a new line in a cell.
- The letter over a column and the number beside a row open menus to insert, move, duplicate and delete. A column's
  menu also aligns and sorts it.
- Cells copied from a spreadsheet can be pasted in, and the table grows to fit them.
- **Picture** and **Link** put one in the current cell. Pictures can also be pasted or dragged onto a cell, and are
  shown small beside their text.
- To export part of a table, select it: drag across cells (or `Shift`+click) for a block, `Ctrl`+click for one cell,
  or click a column's letter or a row's number, with `Ctrl` or `Shift` for more than one. Then use **Export** over the
  grid, or right-click the selection. The column headings are always included, and `Esc` clears the selection.
- In the box, **Done** keeps the changes and **Cancel** puts the table back as it was. In the preview, use **Undo**.

**Pasting from a spreadsheet.** Copy cells in Excel (or another spreadsheet) and paste them into a note: they become a
table, with the first row as its headings and columns of numbers lined up on the right. With the cursor already in a
table they fill its cells from there instead, and a single cell pastes as plain words. Use `Ctrl+Shift+V`, or **Paste
as plain text** on the right-click menu, to paste the text as it was copied. Only the cells' text comes across, not
their colours or fonts. Tab-separated text from anything but a spreadsheet becomes a table only if it has at least two
rows and two columns, all rows the same length.

Tables stay ordinary Markdown pipe tables, so you can also type in them (`Tab` moves between cells there too). A `|`
inside a cell is written `\|`. There are no merged cells or formulas, because Markdown has none.

#### Checklists

In the preview each checklist is edited where it stands: tick the boxes and type in the items, and the note is saved as
you go. The buttons under a list show while you are working in it. Items are shown as written, so a link in one isn't
clickable there.

While editing the text, **Checklist** starts one (selected lines become its items). With the cursor in a checklist the
button reads **Edit checklist**, and opens it as the same list in a box of its own.

In the list:

- `Tab` adds an item below. `Enter` does too, splitting the text at the cursor. **Delete** removes the item you are in.
- `Alt+Right` moves an item under the one above it, and `Alt+Left` (or `Shift+Tab`) moves it back out. `Alt+Up` and
  `Alt+Down` reorder. Items under
  an item go with it, as do any other indented lines under it.
- `Ctrl+Space` ticks or unticks. **Link** (`Ctrl+K`) puts a link in the item.
- Pasting several lines makes an item of each.
- In the box opened while editing, **Done** keeps the changes and **Cancel** puts the list back as it was.

You can also type in the text: `Enter` on an item starts the next one (on an empty item it moves out a level, or ends
the list), and `Tab` and `Shift+Tab` move the item in and out. Checklists inside a quote can be edited this way too.

#### Exporting

**Export** above a note, or right-click, offers three things:

| Choice | What you get |
|---|---|
| **Save as PDF…** | A PDF file. |
| **Copy as picture (JPG)** | A picture on the clipboard. |
| **Copy as HTML** | HTML on the clipboard. It pastes as formatted text into an email or document, and as the HTML itself into a text editor. |

You can export the whole note, the text you have selected, or a table: right-click it in the preview, or put the cursor
in it while editing.

![Right-clicking a table in a note offers to export it](docs/images/export-menu.png)

Exports are black on white. Links between notes become plain text, since the other notes don't go with them. PDF and
picture export need Microsoft Edge or Google Chrome, which Jot runs out of sight to draw them.

### Other kinds of file

Jot itself knows notes, text files, pictures and PDFs. Plugins add the rest, and anything nothing can show is kept, with an
offer to open it in the program your computer uses for it.

| File | What Jot does |
|---|---|
| Markdown (`.md`) | Shown formatted, edited as text. |
| Pictures (`.png`, `.jpg`, `.jpeg`) | Shown. **Download** saves a copy in your Downloads folder, and right-click copies the picture. |
| PDF (`.pdf`) | Shown a page at a time. Drag to select text on a page (double-click for a word, triple-click for a line, **Ctrl+A** for the page) and copy it with **Ctrl+C** or right-click. A scanned page is a picture and has no text to select. **Download** saves a copy, and right-click also copies the page as an image. |
| Web pages (`.html`, `.htm`) | Shown by the Web pages plugin (see [Plugins](#plugins)): scripts removed, nothing loaded from the web, and a **Source** link to read the file as it is. **Open in browser** opens it with scripts and links working. Without a plugin Jot says so and offers **Open in browser**. |
| Text (`.txt`) | Shown as text, and edited as text. |
| Other text formats (`.json`, `.csv`, `.log`, `.xml`, `.yaml` and more) | Shown and edited as text, and searched, once the Common text formats plugin is installed (see [Plugins](#plugins)). `.json`, `.xml` and `.yaml`/`.yml` are shown laid out with indentation (XML and YAML keep their comments; a blank line between YAML entries is not shown), and edited as written. When they are read, each level of indentation has its own shade of blue, darker towards the outside, so you can see where a group starts and ends. `.csv` and `.tsv` open as a table, the same look as a table in a note, and **Edit** opens the grid that notes' tables use; **Text** shows and edits the file as written. Tables over 300 rows are shown as text. Without the plugin Jot says it can't show them. |
| Excel workbooks (`.xlsx`, `.xlsm`) | Shown by the Excel plugin (see [Plugins](#plugins)), with **Open in Excel** to edit. Without a plugin Jot says so and offers **Open in Excel**. |
| Zip archives (`.zip`) | Listed by the Zip plugin (see [Plugins](#plugins)): the folders and files inside as a tree, with sizes and dates. The files inside can't be opened. Without a plugin Jot says it can't show it. |
| Anything else | Jot says it can't show it. **Open** opens it in the program your computer uses for that kind of file. Programs and scripts (`.exe`, `.bat`, `.ps1`, `.js`, `.lnk` and the like) are kept, but Jot never offers to open them. |

![An image shown in Jot](docs/images/image.png)

A JSON file, read with the Common text formats plugin: laid out with indentation, each level in its own shade of blue.

![A JSON file laid out with indentation, each level a shade of blue](docs/images/json-levels.png)

A CSV file, shown as a table. **Table** and **Text** switch between that and the file as written, and **Edit** opens the grid.

![A CSV file shown as a table](docs/images/csv-table.png)

A web page, shown by the Web pages plugin. The bar at the top says what was left out, and **Source** shows the file as written.

![A web page shown by the Web pages plugin](docs/images/web-page.png)

### Keyboard shortcuts

The **?** button in the footer, or `F1`, lists them, and `Esc` closes the list.

![The list of keyboard shortcuts](docs/images/shortcuts.png)

| Shortcut | What it does |
|---|---|
| `Ctrl+T` / `Ctrl+W` | New tab / close the tab |
| `Ctrl+Tab`, `Ctrl+Shift+Tab` | Next tab / previous tab (`Ctrl+PageDown` and `Ctrl+PageUp` also work) |
| `Ctrl+Shift+F` | Search every project |
| `Ctrl+P` | Go to a note or file in the project by name |
| `F2` / `Delete` | Rename / delete what is selected in the file list. On a note, `F2` renames its title; use **Rename file…** on its menu for the file |
| `Ctrl+E` | Switch between reading and editing |
| `Ctrl+S` | Save now |
| `Ctrl+K` | Insert a link |
| `Ctrl+Shift+V` | Paste as plain text |
| `Tab`, `Shift+Tab` | Next cell / previous cell, in a table. In the text of a checklist, move the item in / out a level |
| `Enter` | Next item, in a checklist |
| `Tab` | In a checklist's own editor, add an item |
| `Ctrl+0` | Reset the zoom |
| `F1`, `Esc` | Show or hide the list, close a box or the list |

### Administration

Application-wide settings:

- **Notes folder**: where your projects live. **Change...** points Jot at another folder; your notes are not moved.
  Plugins are looked for in the notes folder, so changing it takes effect after a restart.
- **Settings file** and **Logs folder**: where Jot keeps its settings, and its logs. `jot.log` records what Jot does,
  and `plugins.log` what plugins say. They don't hold the text of your notes.
- **Plugins**: every plugin Jot found, where it is, and whether it is running. See [Plugins](#plugins).
- **Check for outside changes every (seconds)**: how many seconds apart Jot looks for notes and folders that other programs
  have added, removed or renamed in the open projects. It is 10 unless you change it, and is kept between 2 and 600.
  A change takes effect at the next look, with no restart. Where looking is slow, as on a very large project or a
  network drive, Jot looks less often than this. It is saved as `OutsideChangeCheckSeconds` in the settings file.
- **Export settings** and **Import settings**: copy your settings to a JSON file, or replace them with those in a file.

### Where Jot keeps things

| What | Where |
|---|---|
| Your notes | The notes folder you chose, one folder per project. |
| Jot's settings | `%APPDATA%\Jot\settings.json`. Set the environment variable `JOT_DATA_DIR` to use another folder, for a test copy for instance. |
| Your open tabs and the window's size and place | `session.json`, next to the settings. |
| The notes you opened lately | `recent.json`, next to the settings. It holds paths and times, not what the notes say. |
| Which plugins you have allowed | `approved-plugins.json`, next to the settings. |
| Logs | A `logs` folder inside the notes folder. |

Two folder names are reserved and are not projects or folders you can make: `plugins` (see [Plugins](#plugins)) and,
in the notes folder, `logs`.

---

## Plugins

Prefer to watch? The [plugin tutorial on YouTube](https://youtu.be/OmXpptxQl8s) shows installing, using, removing and
writing a plugin in about 7 minutes.

A plugin is a .NET assembly (a DLL) that Jot loads when it starts. There are four kinds, and one plugin can be more
than one:

| Kind | What it does | Example |
|---|---|---|
| **Event plugin** | Reacts to what happens in Jot (a note is created, saved, renamed, a project opens), and can refuse some actions before they happen. | `Jot.Plugins.Sample` keeps an Activity note. |
| **File type plugin** | Adds kinds of file to the new-file menu. | Excel workbooks (`.xlsx`). |
| **File viewer plugin** | Shows files that Jot can't show itself. | Excel workbooks and macro workbooks (`.xlsx`, `.xlsm`); web pages (`.html`); zip archives (`.zip`). |
| **Text format plugin** | Says that some kinds of file are text, so Jot shows and edits them in its own editor and searches them. | `.json`, `.csv`, `.log`, `.xml`, `.yaml` and more. |

This repository has plugins you can use as they are, and as examples to read:

- [`Jot.Plugins.Sample`](Jot.Plugins.Sample), an event plugin. It writes an `Activity` note at the top of a project,
  adding a line each time a note is created, saved or retitled.
- [`Jot.Plugins.Excel`](Jot.Plugins.Excel), a file type plugin and a file viewer plugin. It adds **Excel workbook** to
  the new-file menu, and shows `.xlsx` and `.xlsm` files as a table per sheet.
- [`Jot.Plugins.CommonTextFormats`](Jot.Plugins.CommonTextFormats), a text format plugin. It makes `.json`, `.csv`, `.tsv`, `.xml`,
  `.yaml`, `.yml`, `.toml`, `.ini`, `.log`, `.css`, `.svg`, `.sql` and a few more open in Jot's text editor. Edit its list of
  extensions and rebuild to add your own.
- [`Jot.Plugins.Zip`](Jot.Plugins.Zip), a file viewer plugin. It lists what is inside a `.zip` file as a tree of folders
  and files, with their sizes, packed sizes and dates. It only reads the archive's list of names: nothing is unpacked,
  and the files inside can't be opened.
- [`Jot.Plugins.Html`](Jot.Plugins.Html), a file viewer plugin. It shows `.html` and `.htm` files with their scripts,
  frames and forms' targets removed and everything that would load from the web blocked (a bar at the top says what was
  left out). Pictures and style sheets from the same project are put into the page, links to other files of the project
  open in Jot, and **Source** shows the file as written.

| The new-file menu with the Excel plugin | A workbook, shown by the Excel plugin |
|---|---|
| ![The new-file menu: Note and Excel workbook](docs/images/new-file-menu.png) | ![A workbook shown in Jot](docs/images/excel-viewer.png) |

![The Activity note, written by the sample plugin](docs/images/activity-plugin.png)

### Plugins are not sandboxed

A plugin is ordinary program code. It runs inside Jot with the same access to your files and your computer that you
have: it can read, change or delete anything you can, and it can use the network. A plugin can also arrive inside a
project or folder that you copied, cloned or were sent.

So Jot never runs a plugin it hasn't asked you about. **Only use plugins you really, really trust, and only put code
you wrote or have read in a `plugins` folder.** Jot cannot make a plugin safe once you have allowed it.

### Where plugins live, and what they hear

A plugin lives in a folder called `plugins`, in one of three places. Where it lives decides what it hears about.

| Place | Folder | It hears about |
|---|---|---|
| The notes folder | `<notes folder>\plugins\Name\Name.dll` | Everything, in every project. |
| A project | `<notes folder>\home-renovation\plugins\Name\Name.dll` | That project only. |
| A folder inside a project | `<notes folder>\home-renovation\meetings\plugins\Name\Name.dll` | That folder and the folders inside it. |

The same plugin put in two places that don't contain each other (two projects) is two plugins, each with its own place.
Put it again inside a place that already has it (in the notes folder and in a project, or in a project and in a folder in
it) and the copy that reaches furthest is the one used: the other is **Not used**, isn't asked about and isn't run, and
Jot tells you at start-up which is which. Plugins are the same when their folders have the same name. Jot doesn't create
`plugins` folders: make one where you want it. They are hidden in Jot's file list, and you can't name a project or folder `plugins`.

### Allowing and removing plugins

Jot looks for plugins once, when it starts. When it finds one it hasn't been told
about, or one whose files have changed since you allowed it, it asks before any of that plugin's code runs:

![The popup that asks about new plugins](docs/images/approval-popup.png)

For each plugin you choose:

- **Allow**: Jot loads it now, and doesn't ask again until its files change.
- **Not now**: Jot doesn't load it this time and asks again next launch. This is the default.
- **Remove**: Jot moves its folder to the Recycle Bin (on Windows; elsewhere the folder is deleted), after asking you
  to confirm.

Jot recognises a plugin by its folder and the contents of every file in it, so replacing a DLL with a new build makes
it ask again.

**Administration** lists every plugin with its place, its full folder path and its status:

![The Plugins section of Administration](docs/images/administration-plugins.png)

| Status | Meaning |
|---|---|
| **Loaded** | Running. The row says which hooks, file types or viewer extensions it has. |
| **Not allowed** | You didn't allow it at start-up. Jot asks again next time. |
| **Not used** | The same plugin is installed in a place above this one, which reaches here too, so that copy is used. Remove this one if you don't need it. |
| **Refused** | It was built for a newer Jot than this one. |
| **Failed** | It couldn't be loaded, or it threw or took too long when Jot started it. The row says why. |

Here the Common text formats plugin is in the notes folder and again in a project: the copy in the notes folder is used, and the other is **Not used**.

![Administration listing a plugin twice, one copy Not used](docs/images/plugin-not-used.png)

Every row has **Remove**. It asks first, and also says whether Jot has to restart:

![The confirmation for removing a running plugin](docs/images/administration-remove.png)

A plugin that is running has its files in use, so removing it means Jot restarts, the way it does when you close the
window, and removes the folder as the new copy starts. You can cancel. A plugin that never loaded is removed at once.
Either way Jot forgets that you allowed it, so if you put a plugin back in the same place it asks again.

Plugin problems go to `plugins.log`, in the logs folder, tagged with the plugin's name and place. There is no on/off
switch: to switch a plugin off, remove it.

---

## Installing a plugin

1. **Get the plugin as a folder.** A plugin is a folder named after its DLL, holding that DLL and anything it needs:
   `Name\Name.dll`, plus other DLLs beside it. The DLL's file name has to match its folder's name, and Jot ignores
   any other DLL for finding plugins.
2. **Choose its place**: the notes folder to use it everywhere, a project, or a folder (see
   [above](#where-plugins-live-and-what-they-hear)). Make a `plugins` folder there if there isn't one.
3. **Copy the folder in**, so you have, for instance, `C:\Users\you\Documents\Jot\plugins\Jot.Plugins.Excel\Jot.Plugins.Excel.dll`.
4. **Restart Jot.** It asks about the new plugin. Choose **Allow**.
5. **Check Administration.** The plugin should be listed as **Loaded**.

To install a plugin from this repository, build it straight into a `plugins` folder. Name the folder with
`-p:JotPluginsFolder=`:

```powershell
# The Excel plugin, for every project:
dotnet build Jot.Plugins.Excel -c Release -p:JotPluginsFolder="C:\Users\you\Documents\Jot\plugins"

# The common text formats plugin, for every project:
dotnet build Jot.Plugins.CommonTextFormats -c Release -p:JotPluginsFolder="C:\Users\you\Documents\Jot\plugins"

# The web page plugin, for every project:
dotnet build Jot.Plugins.Html -c Release -p:JotPluginsFolder="C:\Users\you\Documents\Jot\plugins"

# The zip archive plugin, for every project:
dotnet build Jot.Plugins.Zip -c Release -p:JotPluginsFolder="C:\Users\you\Documents\Jot\plugins"

# The sample plugin, for one project only:
dotnet build Jot.Plugins.Sample -c Release -p:JotPluginsFolder="C:\Users\you\Documents\Jot\home-renovation\plugins"
```

Each build copies the plugin to `<that folder>\<plugin name>\`. You can set the environment variable `JOT_PLUGINS_DIR`
instead of passing the property. With neither set, nothing is copied. If Jot is running and has the plugin open, the
copy fails with a warning, so close Jot first.

To **update** a plugin, close Jot, replace its folder's contents and start Jot. It asks again, since the files changed.
To **remove** one, use **Remove** in Administration, or close Jot and delete its folder.

If a plugin doesn't appear, check that the DLL's name matches its folder's name, that the folder is directly inside a
folder called `plugins`, and read `plugins.log` and `jot.log` in the logs folder.

---

## Writing a plugin

You write a plugin in C#. A plugin references `Jot.Plugins`, a small assembly that holds the contract and nothing else
of Jot's: no packages, no UI library. Jot supplies that assembly itself when it loads your plugin.

### Set up a project

`Jot.Plugins` isn't on NuGet yet, so build it and point at the DLL:

```powershell
dotnet build Jot.Plugins -c Release
```

That makes `Jot.Plugins\bin\Release\net11.0\Jot.Plugins.dll`, with a `Jot.Plugins.xml` beside it that gives your editor
the documentation. Then a class library, `MeetingRules.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- The DLL's name has to match its folder's name: plugins\MeetingRules\MeetingRules.dll -->
    <AssemblyName>MeetingRules</AssemblyName>
    <!-- Where a build is copied for trying out: a "plugins" folder. Pass -p:JotPluginsFolder=... or set JOT_PLUGINS_DIR. -->
    <JotPluginsFolder Condition="'$(JotPluginsFolder)' == ''">$(JOT_PLUGINS_DIR)</JotPluginsFolder>
  </PropertyGroup>

  <ItemGroup>
    <!-- The contract. Jot supplies this assembly itself, so it is not copied next to your plugin. -->
    <Reference Include="Jot.Plugins">
      <HintPath>..\jot\Jot.Plugins\bin\Release\net11.0\Jot.Plugins.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>

  <Target Name="CopyToJotPlugins" AfterTargets="Build" Condition="'$(JotPluginsFolder)' != ''">
    <ItemGroup>
      <PluginFile Include="$(OutDir)$(AssemblyName).dll;$(OutDir)$(AssemblyName).pdb" />
    </ItemGroup>
    <Copy SourceFiles="@(PluginFile)" DestinationFolder="$(JotPluginsFolder)\$(AssemblyName)" ContinueOnError="WarnAndContinue" />
  </Target>

</Project>
```

If your plugin is in this repository's solution, use `<ProjectReference Include="..\Jot.Plugins\Jot.Plugins.csproj" Private="false" ExcludeAssets="runtime" />`
instead, as the sample does.

The rules Jot follows to find a plugin:

- The DLL is `<place>\plugins\Name\Name.dll`, and its name matches its folder's.
- Jot creates one instance of every **public, non-abstract class** in it that implements `IJotPlugin`,
  `IFileTypePlugin` or `IFileViewerPlugin` and has a **public parameterless constructor**. A DLL may hold several.
- Every plugin has a `Name`, shown in Administration. Keep it stable between releases.
- Each plugin DLL is loaded in its own context and finds its dependencies in its own folder, so two plugins can use
  different versions of the same library.
- A copy of `Jot.Plugins.dll` inside your plugin's folder is ignored. Jot's own is always used.
- Anything that goes wrong while loading marks that plugin **Failed**, with the reason, and Jot carries on.

Build with the folder named, restart Jot, allow the plugin, and check Administration. While you are working on a plugin
Jot asks about it after each build, because the files changed.

### Kind 1: an event plugin

An event plugin implements `IJotPlugin`. Every hook has a default (do nothing), so you override only the ones you
want. All hooks are `async` and take a `CancellationToken`.

This plugin goes in a **folder's** `plugins` folder. It holds the notes made in that folder to a rule, that the title
starts with a date, and tells the user when a note is added:

```csharp
using System.Text.RegularExpressions;
using Jot.Plugins;

namespace MeetingRules;

public sealed class RulesPlugin : IJotPlugin
{
    private IJotHost? _host;

    public string Name => "Meeting rules";

    public ValueTask InitializeAsync(IJotHost host, CancellationToken ct)
    {
        _host = host;
        return ValueTask.CompletedTask;
    }

    // A "before" hook: return null to let it happen, or a Veto with a reason the user will read.
    public ValueTask<Veto?> NoteCreatingAsync(NoteCreatingArgs e, CancellationToken ct)
    {
        // Only notes made with New note are held to the rule, not imported files or other kinds of file.
        var allowed = e.Source != NoteSource.Created || Regex.IsMatch(e.Title, @"^\d{4}-\d{2}-\d{2}\b");

        return ValueTask.FromResult<Veto?>(allowed
            ? null
            : new Veto("Start the title with the date, like \"2026-03-14 Budget review\"."));
    }

    // An "after" hook: the note exists. Tell the log, and report what was done: Jot shows it in the footer.
    public ValueTask<Report?> NoteCreatedAsync(NoteArgs e, CancellationToken ct)
    {
        _host?.Log.Info($"New meeting note: {e.RelativePath}");
        return Report.Of($"Meeting note added: {e.RelativePath}");
    }
}
```

Build it into `<notes folder>\home-renovation\meetings\plugins`. A note made in the `meetings` folder with a title that
doesn't start with a date is refused, and the user sees "Meeting rules: Start the title with the date, like
"2026-03-14 Budget review"." A dated title goes through, with a message when the note is added. Notes made anywhere
else aren't seen by the plugin at all.

**The hooks**

| Kind | Hooks |
|---|---|
| Start-up | `InitializeAsync(host, ct)`, once, right after the plugin is made. Keep it short: it has 5 seconds. |
| Notifications | `JotStartedAsync`, `JotClosingAsync`, `ProjectOpenedAsync`, `ProjectClosedAsync`, `FolderOpenedAsync`, `NoteOpenedAsync`, `NoteClosedAsync` |
| "Before" hooks, which can veto | `NoteCreatingAsync`, `NoteSavingAsync`, `NoteRenamingAsync`, `NoteMovingAsync`, `FolderCreatingAsync`, `ProjectCreatingAsync`, `ProjectRenamingAsync`. Return `null` to allow, or `new Veto("reason")`. |
| "After" hooks | `NoteCreatedAsync`, `NoteUpdatedAsync`, `NoteRenamedAsync`, `NoteMovedAsync`, `FolderCreatedAsync`, `ProjectCreatedAsync`, `ProjectRenamedAsync` |

A "note" here is any file of the project that you work with in Jot: a Markdown note, but also a picture, a PDF or a
workbook. The arguments carry names and paths, never file content. Read the file yourself if you need the text.
`NoteSavingAsync` is also raised for autosaves, so check `e.IsAutosave` if you only care about saves the user asked for.

**What a hook hears depends on where the plugin is.** A hook is called only for events at or below the plugin's own
place, so a folder plugin never hears about other folders, and a project plugin never hears about other projects. The
exceptions are `JotStartedAsync` and `JotClosingAsync`, which every plugin hears.

**The host.** `InitializeAsync` gives you an `IJotHost`:

| Member | What it is |
|---|---|
| `NotesRoot`, `DataFolder`, `PluginFolder` | Your notes folder, Jot's settings folder, and your own plugin's folder (a good place for your configuration and state). |
| `Scope`, `ScopePath` | Whether you are a root, project or folder plugin, and the folder you hear about. |
| `JotVersion` | The version of Jot you are running in. |
| `Log` | Writes to `plugins.log`, tagged with your name and place. `Info`, `Warning`, `Error`. Don't log the text of the user's notes. |
| `Notify(message)` | Shows a short message in Jot. |
| `RefreshProject()`, `RefreshFolder(path)` | Ask Jot to read the folder tree again after you changed files. |

**Rules your plugin works under**

- **You never run on the UI thread**, so file work in a hook can't freeze Jot's window. Don't use Avalonia types;
  `IJotHost` members are safe to call from any thread.
- **You do your own file work.** To make a file, write it. Jot raises nothing for what a plugin writes, so a plugin
  isn't called back about its own changes. Call `RefreshFolder` so the change shows, as the sample plugin does when it
  adds to its Activity note.
- **A veto stops the action.** Plugins are asked at the same time, and the first veto in load order (outermost first)
  wins. The user sees `Plugin name: your reason`, so write the reason for them. A "before" hook has 5 seconds. If it
  throws or times out that counts as "no objection", so a broken plugin can't stop anyone working on their own notes.
  A plugin that misses twice in a row is left out of "before" hooks for 5 minutes. While Jot waits for one, the footer
  shows a spinner and a **Skip** button.
- **Say what you did.** Notifications and "after" hooks return a `Report?`: `Report.Of("Added a line to Activity")`
  when the plugin did something, or `Report.Nothing` when it did not. The latest is shown at the right of Jot's footer,
  and pointing at it lists everything plugins did this session, newest first.
- **Notifications and "after" hooks are queued.** The user's action finishes first. Each plugin has its own queue, and
  a slow plugin delays only itself. You see events in the order they happened, and each call's `CancellationToken`
  is cancelled after 30 seconds.
- **Exceptions are caught and logged**, and affect nobody else. A plugin whose `InitializeAsync` throws or runs out of
  time is switched off until Jot restarts.

The complete list of arguments and hooks is in [docs/plugins.md](docs/plugins.md#the-contract), and
[`Jot.Plugins.Sample`](Jot.Plugins.Sample/ActivityPlugin.cs) is a longer example, including how it handles autosaves.

### Kind 2: a file type plugin

A file type plugin implements `IFileTypePlugin`. It adds one entry for each kind of file to the new-file menu. When the
user picks one, Jot asks for a name, calls your plugin for **the bytes of a new, empty file**, then writes the file,
puts it in the project and selects it. Your plugin never touches the user's folders.

This plugin adds **CSV file** to the menu, in a file that starts with a header row:

```csharp
using System.Text;
using Jot.Plugins;

namespace CsvFiles;

public sealed class CsvFilePlugin : IFileTypePlugin
{
    public string Name => "CSV files";

    public IReadOnlyList<NewFileType> FileTypes { get; } = [new("csv", "CSV file", ".csv")];

    // Return the bytes of a new file. Jot picks the name, writes the file and shows it.
    public ValueTask<byte[]> CreateFileAsync(CreateFileArgs e, CancellationToken ct) =>
        ValueTask.FromResult(Encoding.UTF8.GetBytes($"Item,Date,Notes{Environment.NewLine}"));
}
```

Build it into the notes folder's `plugins` folder and the new-file button becomes a menu. The menu changes as you move
around the project, since it lists the types offered in the open folder:

![Choosing a file type from the new-file menu](docs/images/new-file-menu.png)

Choosing a type opens a dialog headed "New CSV file" with the file name as it will be on disk. What the user typed is
passed to you as `Title`:

![Naming a new Excel workbook](docs/images/new-excel-workbook.png)

- `NewFileType(Id, Name, Extension)`: `Id` tells your types apart and should stay stable. `Name` is shown in the menu and
  the dialog. `Extension` has a dot and is added to the name.
- `CreateFileArgs` says which type was chosen (`TypeId`), what the user typed (`Title`), and where the file is going
  (`ProjectName`, `ProjectPath`, `FolderPath`, relative to the project).
- `CreateFileAsync` has 5 seconds. If it throws or times out, no file is made and the user is told why. Your plugin
  keeps offering its types.
- Jot drops a type whose extension is blank, is `.md`, has more than one segment (`.tar.gz`), or has anything but
  letters and digits after the dot, and logs it.
- Making a file raises `NoteCreatingAsync` (with `Source` set to `NoteSource.FileType`) and `NoteCreatedAsync` for event
  plugins, as any new file does.
- A type is offered in the plugin's place and below. Two plugins offering the same extension are both listed, labelled
  by plugin name.
- A file type plugin makes files; it doesn't show them. Pair it with a viewer plugin, below, or Jot shows the file as
  text if it is text.

[`Jot.Plugins.Excel`](Jot.Plugins.Excel/ExcelFilePlugin.cs) is a real one: it builds the smallest valid empty workbook in
memory.

### Kind 3: a file viewer plugin

A file viewer plugin implements `IFileViewerPlugin`. It shows files that Jot has no built-in way to show. Jot reads the
file and hands your plugin its bytes, and your plugin returns **a web page** showing it.

This plugin shows `.csv` files as a table:

```csharp
using System.Net;
using System.Text;
using Jot.Plugins;

namespace CsvViewer;

public sealed class CsvViewerPlugin : IFileViewerPlugin
{
    public string Name => "CSV viewer";

    public IReadOnlyList<string> Extensions { get; } = [".csv"];

    // Jot hands over the file's bytes and shows the HTML that comes back, with scripts off.
    public ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct)
    {
        var rows = Encoding.UTF8.GetString(e.Content)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var html = new StringBuilder();
        html.Append("""
            <!DOCTYPE html><html><head><meta charset="utf-8"><style>
            body { font-family: Segoe UI, sans-serif; margin: 24px; color: #222; }
            table { border-collapse: collapse; }
            th, td { border: 1px solid #ccc; padding: 6px 12px; text-align: left; }
            th { background: #f2f2f2; }
            </style></head><body>
            """);
        html.Append("<h2>").Append(WebUtility.HtmlEncode(e.FileName)).Append("</h2><table>");

        for (var i = 0; i < rows.Length; i++)
        {
            var tag = i == 0 ? "th" : "td";
            html.Append("<tr>");
            foreach (var cell in rows[i].Split(','))
                html.Append('<').Append(tag).Append('>').Append(WebUtility.HtmlEncode(cell)).Append("</").Append(tag).Append('>');
            html.Append("</tr>");
        }

        html.Append("</table></body></html>");
        return ValueTask.FromResult(html.ToString());
    }
}
```

This reads plain comma-separated values with no quoted fields. Use a CSV library for real data. Put it in a `plugins`
folder, and selecting a `.csv` file in that place shows the table. The Excel plugin does the same for workbooks:

![A workbook, shown by a viewer plugin](docs/images/excel-viewer.png)

- `Extensions` are the extensions you show, each with its dot (`".csv"`).
- `ViewFileArgs` carries the file's `Extension` (lowercase), `FileName`, `Content` (its bytes), and the `ProjectName`,
  `ProjectPath` and `FolderPath` it is in.
- `ViewAsync` has 10 seconds and returns the HTML of a whole page, up to 16 MB. If it throws or times out the user sees
  an error naming your plugin, in place of the file, and the failure goes to `plugins.log`.
- **The page runs with scripts off.** Links go to the real browser, and a page that sends itself elsewhere is stopped.
  So a viewer is plain HTML and CSS, with nothing it depends on fetching from elsewhere. Put what you need in the page
  (a small picture can be a `data:` URL). For several views of one file, a row of `#section` links over sections with
  the CSS `:target` rule works with scripts off, and that is how the Excel plugin shows a workbook's sheets and the
  web page plugin switches to a page's source.
- **The page is shown on a white background**, as `.html` files are, so style it for that.
- **Always HTML-encode what came from the file.** The page is shown with scripts off to keep a file's contents from
  running, and you are the one who decides what goes in it.
- A viewer can claim any extension except the ones Jot shows itself (`.md`, `.txt`, `.png`, `.jpg`, `.jpeg`, `.pdf`). Anything else, including `.csv`, is shown by the viewer in its place. If a text format plugin also calls the extension text, the viewer wins.
- Two viewers for one extension in one place: the one nearest the file wins (a folder's over a project's over the notes
  folder's).
- Viewers are read-only. Jot still offers **Open** (in the program your computer uses for the file) and **Download**, which don't need your plugin.

### Kind 4: a text format plugin

A text format plugin implements `ITextFormatPlugin`. Jot itself shows and edits only Markdown notes and `.txt` files. A file
of any other kind says "Jot can't show this" and offers **Open**. A text format plugin tells Jot that some extensions are
text, and Jot then opens those files in its own editor, saves them the way it saves any text file, and searches them.

```csharp
using Jot.Plugins;

namespace MyFormats;

public sealed class MyFormatsPlugin : ITextFormatPlugin
{
    public string Name => "My text formats";

    public IReadOnlyList<string> Extensions { get; } = [".json", ".csv", ".log"];

    // Optional: how a file is laid out when it is read. Return null to show it as it is.
    public string? FormatForReading(string extension, string text) => null;

    // Optional: extensions, from the list above, whose files are tables of cells.
    public IReadOnlyList<string> TableExtensions { get; } = [".csv"];
    public IReadOnlyList<IReadOnlyList<string>>? ReadTable(string extension, string text) => null; // first row is the headings
    public string? WriteTable(string extension, IReadOnlyList<IReadOnlyList<string>> rows, string original) => null;

    // Optional: extensions, from the list above, laid out in levels of indentation. Jot colours each level when it is read.
    public IReadOnlyList<string> LevelExtensions { get; } = [".json"];
}
```

- **`FormatForReading`** is optional. It gives the text to show when the file is read rather than edited, such as JSON with
  indentation, or `null` to show the file as it is. The editor and the file keep the text as written, and what it returns is
  never saved. It has 3 seconds and up to 4 MB.
- **`TableExtensions`, `ReadTable` and `WriteTable`** are optional. For these extensions Jot offers **Table** and **Text**
  buttons. Table shows the cells formatted like a table in a note, and **Edit** opens the grid that notes' tables use. Each
  change in the grid is given to `WriteTable`, which returns the file's text (`original` is the text before, so line endings
  and the like can be kept); Jot saves that like anything typed, and **Cancel** puts the file back as it was. Each has 3
  seconds. A file over 300 rows is shown as text only.
- **`LevelExtensions`** is optional. For these extensions, when the file is read (not while it is edited), Jot puts a
  shade of blue behind each level of indentation, darkest for the outermost level and a little lighter for each level in:
  a group is a stripe down the lines inside it, and the lines directly in it are coloured across. A level is one step of
  the smallest indent in the text, so it suits files laid out with `FormatForReading`. A file over 30,000 lines has no colours.
- It reaches the place it is in and below, like the other kinds: a plugin in the notes folder's `plugins` folder makes
  those files text in every project, one in a project's, in that project only.
- It can't claim `.md`, `.txt`, `.png`, `.jpg`, `.jpeg` or `.pdf`; those are dropped and logged, as for a viewer.
- A file over 512 KB is still too large to show, and one with zero bytes in it is still "not text".
- [`Jot.Plugins.CommonTextFormats`](Jot.Plugins.CommonTextFormats/CommonTextFormatsPlugin.cs) is a real one.

### One class, several kinds

A class can implement more than one interface. Jot makes one instance and gives it one host. `Jot.Plugins.Excel` is
both:

```csharp
public sealed class ExcelFilePlugin : IFileTypePlugin, IFileViewerPlugin
{
    private IJotHost? _host;

    public string Name => "Excel";

    // Called once, though the class is two kinds of plugin.
    public ValueTask InitializeAsync(IJotHost host, CancellationToken ct) { _host = host; return ValueTask.CompletedTask; }

    public IReadOnlyList<NewFileType> FileTypes { get; } = [new("workbook", "Excel workbook", ".xlsx")];
    public ValueTask<byte[]> CreateFileAsync(CreateFileArgs e, CancellationToken ct) { /* ... */ }

    public IReadOnlyList<string> Extensions { get; } = [".xlsx", ".xlsm"];
    public ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct) { /* ... */ }
}
```

Administration shows what a class does under its name: its hooks, its file types and its viewer extensions.

### Dependencies

Your plugin can use NuGet packages. Jot loads your DLL in its own context and looks for what it needs in your plugin's
folder, so the libraries have to be in the folder, next to your DLL. Set `<EnableDynamicLoading>true</EnableDynamicLoading>`
in the project so the build puts them in the output, then copy the whole output rather than just the DLL, but not
`Jot.Plugins.dll`. [`Jot.Plugins.Excel.csproj`](Jot.Plugins.Excel/Jot.Plugins.Excel.csproj) does this for ClosedXML:

```xml
<Target Name="CopyToJotPlugins" AfterTargets="Build" Condition="'$(JotPluginsFolder)' != ''">
  <ItemGroup>
    <PluginFile Include="$(OutDir)**\*" Exclude="$(OutDir)Jot.Plugins.dll;$(OutDir)Jot.Plugins.pdb;$(OutDir)*.runtimeconfig*.json" />
  </ItemGroup>
  <Copy SourceFiles="@(PluginFile)" DestinationFiles="@(PluginFile->'$(JotPluginsFolder)\$(AssemblyName)\%(RecursiveDir)%(Filename)%(Extension)')" ContinueOnError="WarnAndContinue" />
</Target>
```

### Versions

`Jot.Plugins` has a version, and its **major** number is the contract version (it is 2 now). A plugin built against a
newer or older major than your Jot is **Refused**. A plugin built against the same major always loads: within a major the
contract only grows, and new hooks arrive as default methods, so an old plugin keeps working and just never overrides
them. Contract 2 changed the notification and "after" hooks to return a `Report?` (see below), so plugins built for
1.x must be changed to return `Report.Nothing` and built again.

### Good plugin manners

- Keep your own configuration and state in `host.PluginFolder`, not in the user's notes.
- Don't read or write outside what your plugin needs. You have the user's full access, so the user is trusting you with
  all of it.
- Return quickly from "before" hooks, and respect the `CancellationToken`.
- Use `host.Log` for anything worth knowing, and keep the text of the user's notes out of it. The log sits in the notes
  folder.
- Ship your plugin as a folder, with a note of which place it expects.

The full design, with the reasons for each decision, is in [docs/plugins.md](docs/plugins.md).

---

## The repository

| Folder | What it is |
|---|---|
| `Jot.App` | The Avalonia application: windows, screens and view models. |
| `Jot.Services` | Everything that isn't screen: projects and files, notes, searching and exporting, settings, the plugin runtime, logging. |
| `Jot.Plugins` | The plugin contract. A plugin references this and nothing else of Jot's. |
| `Jot.Plugins.Sample` | An example event plugin. |
| `Jot.Plugins.Excel` | The Excel file type and file viewer plugin. |
| `Jot.Plugins.Html` | The web page file viewer plugin. |
| `Jot.Plugins.Zip` | The zip archive file viewer plugin. |
| `Jot.Plugins.CommonTextFormats` | The text format plugin for `.json`, `.csv`, `.log` and other common text files. |
| `Jot.Mvvm` | The small base the app's screens are built on: pages, the page factory and the loading spinner. |
| `Jot.Tests` | xUnit tests for the notes, projects, tables, links, exporting, searching, settings and logging, plus the app's recent-notes list, saved session and page factory. Run them with `dotnet test --project Jot.Tests` (`global.json` turns on the Microsoft Testing Platform runner that xUnit v3 uses). |
| `Jot.Plugins.Html.Tests`, `Jot.Plugins.CommonTextFormats.Tests`, `Jot.Plugins.Excel.Tests`, `Jot.Plugins.Zip.Tests`, `Jot.Plugins.Sample.Tests` | xUnit tests for each plugin, one project per plugin, so a plugin itself never depends on a test framework. Run one with `dotnet test --project <name>`. |
| `Jot.UiTests` | Checks that work the whole app with no screen, on notes of their own: search and its tabs, going to a match, folders in the list, links after a rename or move, copying a code block, plugin messages in the footer, keyboard shortcuts, and the starred and recent lists. Run them with `dotnet run --project Jot.UiTests`. Adding `-- tables` runs only the checks on tables edited in the preview, and `-- others` the rest, so the two can run side by side. |
| `docs` | [`plugins.md`](docs/plugins.md), the plugin design, and the screenshots used here. |

Build everything with `dotnet build Jot.sln`.

## License

Jot is released under the [MIT license](LICENSE). You can use, change and share it, including commercially, as long as
the copyright notice and license text go with every copy.
