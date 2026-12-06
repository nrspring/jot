using Microsoft.VisualBasic.FileIO;

namespace Jot.App.Support.Services;

public sealed class PluginFolderRemover : IPluginFolderRemover
{
    // The Recycle Bin is Windows' own; elsewhere the folder is deleted and the popup says so.
    public bool UsesRecycleBin => OperatingSystem.IsWindows();

    public Task<string?> RemoveAsync(string folder) => Task.Run<string?>(() =>
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var parent = Path.GetDirectoryName(full);

            // Never anything but a plugin's own folder: the path comes from outside this class.
            if (parent is null || !string.Equals(Path.GetFileName(parent), "plugins", StringComparison.OrdinalIgnoreCase))
                return "That isn't a plugin folder, so Jot left it alone.";

            if (!Directory.Exists(full))
                return null;

            // A link could lead anywhere; deleting through it isn't Jot's to do.
            if (new DirectoryInfo(full).Attributes.HasFlag(FileAttributes.ReparsePoint))
                return "The folder is a link to somewhere else, so Jot left it alone. Remove it yourself if you want it gone.";

            if (UsesRecycleBin)
                FileSystem.DeleteDirectory(full, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            else
                Directory.Delete(full, recursive: true);

            return Directory.Exists(full) ? "Some of it is still there. Another program may have it open." : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OperationCanceledException or System.Security.SecurityException)
        {
            return ex.Message;
        }
    });
}
