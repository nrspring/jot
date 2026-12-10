using Jot.Plugins;

namespace Jot.Plugins.Html;

/// <summary>
/// Shows web pages (.html, .htm) in Jot's viewer. A page in a notes folder may have come from anywhere, so this shows a
/// cleaned copy of it (see <see cref="HtmlPage"/>): its scripts are gone, nothing is loaded from the web, and a bar at the
/// top says so and switches to the page's source. Jot reads the file and gives the bytes; this never touches the user's
/// files except to read the pictures and styles that the page names inside the same project.
/// </summary>
public sealed class HtmlFilePlugin : IFileViewerPlugin
{
    public string Name => "Web pages";

    public IReadOnlyList<string> Extensions { get; } = [".html", ".htm"];

    public ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct) =>
        ValueTask.FromResult(HtmlPage.Render(e));
}
