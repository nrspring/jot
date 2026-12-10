namespace Jot.Plugins;

/// <summary>
/// A plugin that tells Jot some kinds of file are text. Jot itself knows only Markdown notes and <c>.txt</c> files as text;
/// for any other file it says it can't show it, and offers to open it in the program the computer uses for it. A file of
/// an extension listed here is shown and edited in Jot's own text editor instead, searched with the notes, and
/// saved the way any text file is. Jot finds every public, non-abstract class with a public parameterless constructor that
/// implements this, in the DLL <c>plugins\Name\Name.dll</c>, the same way it finds the other kinds of plugin. A class can
/// implement any of them.
/// <para>
/// It reaches only its place and below: a plugin in the notes folder's <c>plugins</c> folder makes its extensions text in
/// every project, one in a project's, in that project, and one in a folder's, in that folder and the folders inside it.
/// An <see cref="IFileViewerPlugin"/> that claims the same extension in the same file's reach wins: the file is shown as
/// its page, not edited as text.
/// </para>
/// <para>Like the other plugin kinds, this is called on a background thread, never the UI thread.</para>
/// </summary>
public interface ITextFormatPlugin
{
    /// <summary>Shown in Administration.</summary>
    string Name { get; }

    /// <summary>
    /// Called once, right after the plugin is made. Keep it short. If the class is also another kind of plugin it is
    /// called once, not once for each.
    /// </summary>
    ValueTask InitializeAsync(IJotHost host, CancellationToken ct) => ValueTask.CompletedTask;

    /// <summary>
    /// The extensions of the files that are text, each with its dot: ".json", ".csv". Jot reads it once, after
    /// <see cref="InitializeAsync"/>. An extension that isn't a dot and one to ten letters or digits, or that is one Jot
    /// shows itself (".md", ".txt", ".png", ".jpg", ".jpeg", ".pdf"), is dropped and logged.
    /// </summary>
    IReadOnlyList<string> Extensions { get; }

    /// <summary>
    /// The text to show in place of the file's own when the file is read rather than edited, such as JSON laid out with
    /// indentation, or null to show it as it is (the default). It is for reading only: the editor and the file keep the
    /// text as written, and Jot never saves what this returns. It has 3 seconds, and the answer may be up to 4 MB; a
    /// throw, a timeout or too long an answer shows the file as it is and is written to <c>plugins.log</c>.
    /// </summary>
    /// <param name="extension">The file's extension in lower case, with its dot.</param>
    /// <param name="text">What the file holds.</param>
    string? FormatForReading(string extension, string text) => null;

    /// <summary>
    /// The extensions, from <see cref="Extensions"/>, whose files are tables of cells, such as ".csv". For a file of one of
    /// these Jot offers to show it as a table, like a table in a note, as well as the text as written, and to edit it in the
    /// grid that notes' tables are edited in. It needs <see cref="ReadTable"/> and <see cref="WriteTable"/>. Read once, with
    /// <see cref="Extensions"/>. The default is none.
    /// </summary>
    IReadOnlyList<string> TableExtensions => [];

    /// <summary>
    /// The extensions, from <see cref="Extensions"/>, whose files are laid out with indentation that shows how things are
    /// grouped, such as ".json", ".xml" and ".yaml" (use <see cref="FormatForReading"/> to lay a file out if it isn't already).
    /// For a file of one of these, Jot gives each level of indentation its own light colour behind the text when it is read, so
    /// where a group starts and ends can be seen. Read once, with <see cref="Extensions"/>. The default is none.
    /// </summary>
    IReadOnlyList<string> LevelExtensions => [];

    /// <summary>
    /// The file's cells, one list per row, the first row being the headings, or null if the text can't be read as a table
    /// (it is then shown as written). Rows may have different lengths. It has 3 seconds.
    /// </summary>
    IReadOnlyList<IReadOnlyList<string>>? ReadTable(string extension, string text) => null;

    /// <summary>
    /// The file's text for these cells, or null if it can't be made. <paramref name="original"/> is the text the cells came
    /// from, so the new text can keep its line endings and the like. It has 3 seconds. What it gives becomes the text of the
    /// file, saved like anything typed.
    /// </summary>
    string? WriteTable(string extension, IReadOnlyList<IReadOnlyList<string>> rows, string original) => null;
}
