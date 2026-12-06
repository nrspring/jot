namespace Jot.Plugins;

/// <summary>
/// A plugin that shows files Jot has no built-in way to show. Jot finds every public, non-abstract class with a public
/// parameterless constructor that implements this, in the DLL <c>plugins\Name\Name.dll</c>, the same way it finds
/// <see cref="IJotPlugin"/>s and <see cref="IFileTypePlugin"/>s. A class can implement any of the three.
/// <para>
/// It shows files only in its place and below: a plugin in the notes folder's <c>plugins</c> folder shows its files in
/// every project, one in a project's, in that project, and one in a folder's, in that folder and the folders inside it.
/// Where two viewers claim one extension, the one nearest the file (a folder's over a project's over the notes
/// folder's) is used; within one place, the one loaded first.
/// </para>
/// <para>
/// Like the hooks of <see cref="IJotPlugin"/>, these are called on a background thread, never the UI thread, so don't
/// touch Avalonia types, and honour the <see cref="CancellationToken"/>.
/// </para>
/// </summary>
public interface IFileViewerPlugin
{
    /// <summary>Shown in Administration, and in the message the user gets when the plugin fails to show a file.</summary>
    string Name { get; }

    /// <summary>
    /// Called once, right after the plugin is made. Keep it short. If the class is also an <see cref="IJotPlugin"/> or an
    /// <see cref="IFileTypePlugin"/> it is called once, not once for each.
    /// </summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>
    /// The extensions of the files this plugin can show, each with its dot: ".xlsx", ".xlsm". Jot reads it once, after
    /// <see cref="InitializeAsync"/>. An extension that isn't a dot and one to ten letters or digits, or that is one
    /// Jot shows itself (".md", ".png", ".jpg", ".jpeg", ".pdf", ".html", ".htm"), is dropped and logged.
    /// </summary>
    IReadOnlyList<string> Extensions { get; }

    /// <summary>
    /// A web page showing the file: a whole HTML document. Jot reads the file and hands over its bytes, so the plugin
    /// never touches the user's folders. It has 10 seconds, and the page may be up to 16 MB. A throw, a timeout or a
    /// page that is too big shows the user an error in place of the file.
    /// <para>
    /// The page is shown with scripts switched off, links sent to the user's browser, and nothing else of Jot's around
    /// it, on a white background. Write plain HTML and CSS, and put in the page anything it needs (pictures as
    /// <c>data:</c> addresses): it is shown from a file of its own, with no folder beside it.
    /// </para>
    /// </summary>
    ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct);
}

/// <summary>What <see cref="IFileViewerPlugin.ViewAsync"/> is told about the file to show.</summary>
/// <param name="Extension">The file's extension in lower case, with its dot.</param>
/// <param name="FileName">The file's name, without its folder.</param>
/// <param name="Content">What the file holds.</param>
/// <param name="ProjectName">The open project's name.</param>
/// <param name="ProjectPath">The project's folder, as a full path.</param>
/// <param name="FolderPath">The folder the file is in, relative to the project folder. Empty for the top.</param>
public sealed record ViewFileArgs(string Extension, string FileName, byte[] Content, string ProjectName, string ProjectPath, string FolderPath);
