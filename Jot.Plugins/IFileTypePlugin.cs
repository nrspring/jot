namespace Jot.Plugins;

/// <summary>
/// A plugin that adds kinds of file the user can make in the Files panel, besides notes. Jot finds every public,
/// non-abstract class with a public parameterless constructor that implements this, in the DLL
/// <c>plugins\Name\Name.dll</c>, the same way it finds <see cref="IJotPlugin"/>s. A class can implement both.
/// <para>
/// It is offered only in its place and below: a plugin in the notes folder's <c>plugins</c> folder is offered in
/// every project, one in a project's, in that project, and one in a folder's, in that folder and the folders inside it.
/// </para>
/// <para>
/// Like the hooks of <see cref="IJotPlugin"/>, these are called on a background thread, never the UI thread, so don't
/// touch Avalonia types, and honour the <see cref="CancellationToken"/>.
/// </para>
/// </summary>
public interface IFileTypePlugin
{
    /// <summary>Shown in Administration, and next to a file type in the menu when two plugins offer one of the same name.</summary>
    string Name { get; }

    /// <summary>
    /// Called once, right after the plugin is made. Keep it short. If the class is also an <see cref="IJotPlugin"/>
    /// it is called once, not twice.
    /// </summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>
    /// The kinds of file this plugin can make. Jot reads it once, after <see cref="InitializeAsync"/>. A type with a
    /// blank id or name, or an extension that isn't a dot and one to ten letters or digits, or is a note's (".md"), or
    /// that repeats an id, is dropped and logged.
    /// </summary>
    IReadOnlyList<NewFileType> FileTypes { get; }

    /// <summary>
    /// The bytes of a new, empty file of the type. Jot writes them, so the plugin never touches the user's folders.
    /// It has 5 seconds. A throw or a timeout means no file is made, and the user is told why.
    /// </summary>
    ValueTask<byte[]> CreateFileAsync(CreateFileArgs e, CancellationToken ct);
}

/// <summary>One kind of file a plugin can make, such as "Excel workbook" and ".xlsx".</summary>
/// <param name="Id">Tells the plugin's own types apart. Keep it the same between releases of the plugin.</param>
/// <param name="Name">Shown in the menu, as the heading of the dialog and on its button.</param>
/// <param name="Extension">With the dot. Jot adds it to the name, and takes it off a name that already ends in it.</param>
public sealed record NewFileType(string Id, string Name, string Extension);

/// <summary>What <see cref="IFileTypePlugin.CreateFileAsync"/> is told about the file being made.</summary>
/// <param name="TypeId">The <see cref="NewFileType.Id"/> that was chosen.</param>
/// <param name="Title">What the user typed, before it was made into a file name. A plugin may use it, such as for a document's title.</param>
/// <param name="ProjectName">The open project's name.</param>
/// <param name="ProjectPath">The project's folder, as a full path.</param>
/// <param name="FolderPath">The folder the file will go in, relative to the project folder. Empty for the top.</param>
public sealed record CreateFileArgs(string TypeId, string Title, string ProjectName, string ProjectPath, string FolderPath);
