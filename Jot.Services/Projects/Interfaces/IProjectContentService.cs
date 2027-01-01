using Jot.Services.Projects.Models;
using Jot.Services.Support;

namespace Jot.Services.Projects.Interfaces;

/// <summary>Reads what is inside a project's folder.</summary>
public interface IProjectContentService
{
    /// <summary>
    /// Lists what is directly inside a folder of the project: folders first, then files, each by name. A Markdown
    /// note is listed by its title (its first heading) when it has one.
    /// Hidden and system items, anything starting with a dot, and Jot's own settings files are left out.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder to list, relative to the project folder. Empty for the project folder itself.</param>
    FolderListing List(string projectPath, string relativePath);

    /// <summary>
    /// How <see cref="List"/> shows one file or folder, without reading the rest of the folder it is in: for finding out a
    /// note's title after it is saved. Null when it isn't there, or isn't something a listing shows.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file or folder, relative to the project folder.</param>
    ProjectEntry? Describe(string projectPath, string relativePath);

    /// <summary>
    /// A summary of what <see cref="List"/> would show for a folder, made without opening any file, so it is cheap enough
    /// to ask for again and again to notice changes made by other programs. It differs once something in the folder has been
    /// added, removed or renamed, a note has been written to, a folder has got a new name or its first item, or the
    /// project's stars may have changed. Null when the folder can't be read.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder, relative to the project folder. Empty for the project folder itself.</param>
    string? Stamp(string projectPath, string relativePath);

    /// <summary>
    /// Makes a folder inside a folder of the project. The folder is named by normalizing <paramref name="displayName"/>,
    /// and gets a settings file holding the name as the user wrote it.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="parentRelativePath">The folder to make it in, relative to the project folder. Empty for the project folder itself.</param>
    /// <param name="displayName">The name the user typed.</param>
    OperationResult CreateFolder(string projectPath, string parentRelativePath, string displayName);

    /// <summary>
    /// Reads a file of the project as text. Files that are too large, or that aren't text, are refused with a reason
    /// rather than read.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file, relative to the project folder.</param>
    FileContent ReadFile(string projectPath, string relativePath);

    /// <summary>
    /// Reads a file of the project as it is, for pictures, PDFs and workbooks. A file another program has open can still be read. Files over <see cref="Implementations.ProjectContentService.MaxMediaBytes"/>
    /// are refused rather than read.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file, relative to the project folder.</param>
    FileBytes ReadBytes(string projectPath, string relativePath);

    /// <summary>
    /// Copies a file of the project into a folder outside it, such as Downloads. Nothing there is replaced: if the name
    /// is taken the copy gets a number, "report (1).pdf".
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file, relative to the project folder.</param>
    /// <param name="destinationFolder">The folder to put the copy in. It is made if it isn't there.</param>
    FileCopyResult CopyOut(string projectPath, string relativePath, string destinationFolder);

    /// <summary>Copies a file into a new folder beside it, named after the file without its extension.</summary>
    FileCopyResult CopyIntoNewFolder(string projectPath, string relativePath);

    /// <summary>
    /// Adds a file from outside the project to one of its folders, as a copy: the original is left where it is. Only notes
    /// (.md), PDFs, Excel workbooks and PNG or JPG pictures are taken, up to a size limit. Nothing is replaced: if the name is taken the copy
    /// gets a number, "report (1).pdf".
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="targetFolderRelativePath">The folder to add it to, relative to the project folder. Empty for the project folder itself.</param>
    /// <param name="sourcePath">The file to copy in.</param>
    FileCopyResult Import(string projectPath, string targetFolderRelativePath, string sourcePath);

    /// <summary>
    /// Saves text to a file that is already in the project, keeping its line endings and byte-order mark as they were.
    /// The file is replaced in one step, so a failure part-way leaves the old file as it was.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file, relative to the project folder.</param>
    /// <param name="text">The new text.</param>
    /// <param name="expectedLastWriteUtc">
    /// When the file was last changed as far as the caller knows (<see cref="FileContent.LastWriteUtc"/>). If the file
    /// has changed since, nothing is written and the result says so. Null writes regardless.
    /// </param>
    FileSaveResult WriteFile(string projectPath, string relativePath, string text, DateTime? expectedLastWriteUtc);

    /// <summary>
    /// Saves a picture put into a note (pasted, dragged in or chosen) in a folder named for the note, next to it: "plan.md"
    /// keeps its pictures in "plan.assets". The folder is the note's own, so listings and the review of folders made outside
    /// Jot leave it out.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="documentRelativePath">The note the picture is for, relative to the project folder.</param>
    /// <param name="picture">The picture file's bytes: a PNG, JPG, GIF, WebP or BMP.</param>
    /// <param name="name">The name of the file it came from, to name it after. Without one it is named for the time.</param>
    ImageSaveResult SaveImage(string projectPath, string documentRelativePath, byte[] picture, string? name = null);

    /// <summary>Copies a file into the note's assets folder and returns the path of the copy.</summary>
    FileCopyResult SaveAttachment(string projectPath, string documentRelativePath, string sourcePath);

    /// <summary>
    /// Makes a Markdown note in a folder of the project. The file is named by normalizing <paramref name="title"/>
    /// and adding <c>.md</c>, and starts with the title as a heading, so the title is what the list shows.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="parentRelativePath">The folder to make it in, relative to the project folder. Empty for the project folder itself.</param>
    /// <param name="title">The title the user typed.</param>
    OperationResult CreateNote(string projectPath, string parentRelativePath, string title);

    /// <summary>
    /// Makes a new file that isn't a note, such as a workbook a plugin supplied the empty form of. The name is made from the
    /// title the same way a note's is (lowercase letters, digits and hyphens), with <paramref name="extension"/> added, or
    /// taken off the title first if the user typed it. Nothing is replaced: a name already in use is refused. The content is
    /// written to a temporary file beside it and moved into place, so a half-written file is never left.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="parentRelativePath">The folder to make it in, relative to the project folder. Empty for the project folder itself.</param>
    /// <param name="title">The name the user typed.</param>
    /// <param name="extension">With the dot, such as ".xlsx". A dot and one to ten letters or digits, and not ".md".</param>
    /// <param name="content">What the file holds.</param>
    OperationResult CreateFile(string projectPath, string parentRelativePath, string title, string extension, byte[] content);

    /// <summary>
    /// Gives a note a new title: its first line becomes <c>#</c> and the title (added if the note has no such line). The file
    /// keeps its name. Links to the note by its old title (<c>[[Old title]]</c>) in the project's other notes are changed to
    /// the new one, unless another note has the old title too, since then they could mean either.
    /// On success <see cref="OperationResult.Reason"/> says what was done to links, when something was.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The note, relative to the project folder.</param>
    /// <param name="newTitle">The title the user typed.</param>
    OperationResult RenameNote(string projectPath, string relativePath, string newTitle);

    /// <summary>
    /// Stars or unstars a file or folder. What is starred is listed first in the folder it is in
    /// (<see cref="ProjectEntry.IsStarred"/>). Stars are kept in the project's settings file, by path, and follow what
    /// they are on when it is moved.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file or folder, relative to the project folder.</param>
    /// <param name="starred">True to star it, false to remove its star.</param>
    OperationResult SetStarred(string projectPath, string relativePath, bool starred);

    /// <summary>
    /// The files of the project that are starred, wherever they are in it, by path. A star on a folder, or on something
    /// that has gone, isn't listed.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    IReadOnlyList<ProjectEntry> StarredFiles(string projectPath);

    /// <summary>
    /// Gives a folder a new name. The folder is renamed to the normalized form of <paramref name="newName"/>, and its
    /// settings file holds the name as the user wrote it. Stars on the folder and on what is in it follow, and links in
    /// notes that the rename would break are rewritten. Nothing is replaced: a name already in use is refused.
    /// On success <see cref="OperationResult.Reason"/> says if links were changed, or the title couldn't be saved.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder, relative to the project folder. The project folder itself is refused.</param>
    /// <param name="newName">The name the user typed.</param>
    OperationResult RenameFolder(string projectPath, string relativePath, string newName);

    /// <summary>
    /// Moves a folder or a file into another folder of the project, keeping its name. A note takes its picture folder
    /// ("plan.assets") with it. Nothing is replaced: if the destination already has something of that name, or a
    /// folder would go inside itself, the move is refused. Moving something to the folder it is already in does nothing.
    /// Links in notes that the move would break are rewritten, and <see cref="OperationResult.Reason"/> says so.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder or file to move, relative to the project folder.</param>
    /// <param name="targetFolderRelativePath">The folder to move it into, relative to the project folder. Empty for the project folder itself.</param>
    OperationResult Move(string projectPath, string relativePath, string targetFolderRelativePath);

    /// <summary>
    /// Gives a file a new name, in the folder it is in. What is typed is made into a file name the way a new note's is
    /// (<see cref="ProjectNaming.Normalize"/>), and the file keeps its ending (".md", ".xlsx"): one typed on the end is not
    /// counted twice. A note takes its picture folder ("plan.assets") with it, its star stays on it, and links in notes that
    /// the rename would break are rewritten (<see cref="OperationResult.Reason"/> says so). Nothing is replaced: a name
    /// already in use is refused. A new name that is the file's name already does nothing.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The file, relative to the project folder. A folder is refused: see <see cref="RenameFolder"/>.</param>
    /// <param name="newName">The name the user typed.</param>
    OperationResult RenameFile(string projectPath, string relativePath, string newName);

    /// <summary>
    /// Says what <see cref="Delete"/> would take away, to ask the user about it first. Changes nothing.
    /// <see cref="DeletePreview.Problem"/> says why it can't be deleted, when it can't.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder or file, relative to the project folder.</param>
    DeletePreview PreviewDelete(string projectPath, string relativePath);

    /// <summary>
    /// Deletes a file, or a folder and everything in it. A note takes its picture folder ("plan.assets") with it. On
    /// Windows they go to the Recycle Bin; elsewhere they are deleted for good. Jot's settings files, links to somewhere
    /// else and the project's own folder are refused. Pictures already moved to the project's trash stay there until the
    /// clean-up deletes them. On success <see cref="OperationResult.Reason"/> says what was left behind, if anything.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder or file, relative to the project folder.</param>
    OperationResult Delete(string projectPath, string relativePath);

    /// <summary>
    /// Finds every folder in the project, however deep, that has no settings file: ones made outside Jot.
    /// Each comes before the folders inside it. Hidden, system and dot-prefixed folders, and folders that are
    /// links to somewhere else, are left out, along with everything inside them.
    /// </summary>
    IReadOnlyList<ProjectEntry> FindUnregisteredFolders(string projectPath);

    /// <summary>
    /// Gives a folder made outside Jot its settings file, holding the name it has now as its display name.
    /// Optionally renames it first. Does nothing if it already has one.
    /// </summary>
    /// <param name="projectPath">The project's folder.</param>
    /// <param name="relativePath">The folder, relative to the project folder.</param>
    /// <param name="newFolderName">What to rename it to (normalized before use), or null to leave its name alone.</param>
    OperationResult AdoptFolder(string projectPath, string relativePath, string? newFolderName);
}
