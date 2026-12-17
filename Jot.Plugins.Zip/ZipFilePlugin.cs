using Jot.Plugins;

namespace Jot.Plugins.Zip;

/// <summary>
/// Shows zip archives (.zip) in Jot's viewer: what is inside, as a tree of folders and files with their sizes and
/// dates (see <see cref="ZipPage"/>). The files inside are listed, never opened or unpacked. Jot reads the file and
/// gives the bytes; this never touches the user's files.
/// </summary>
public sealed class ZipFilePlugin : IFileViewerPlugin
{
    public string Name => "Zip archives";

    public IReadOnlyList<string> Extensions { get; } = [".zip"];

    public ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct) =>
        ValueTask.FromResult(ZipPage.Render(e.Content, e.FileName));
}
