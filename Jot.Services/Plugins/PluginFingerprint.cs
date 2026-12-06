using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Jot.Services.Plugins;

/// <summary>
/// A short name for what is in a plugin's folder, so that a plugin the user allowed can be told from the same folder
/// with something else in it. The user is asked again when it changes.
/// </summary>
public static class PluginFingerprint
{
    /// <summary>What a fingerprint was made from: the hash, how many files went into it, and their size together.</summary>
    public sealed record Contents(string Fingerprint, int FileCount, long TotalBytes);

    /// <summary>
    /// More files than this in a plugin folder and its subfolders is not a plugin Jot will vouch for: the fingerprint
    /// is null. A real plugin is a handful of DLLs; this only stops a loop of links or a folder of something else.
    /// </summary>
    public const int MaxFiles = 2000;

    /// <summary>Changes only if how the fingerprint is made changes, which is then the user's cue to be asked again.</summary>
    private const string Version = "jot-plugin-fingerprint-1\n";

    private static readonly EnumerationOptions Everything = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// SHA-256, in lower-case hex, over every file in the folder and the folders inside it except <c>.pdb</c> files (a
    /// symbols file can't run), in order of their paths. Each file contributes its path from the folder, its length
    /// and its bytes, so changing, adding, removing, renaming or moving a file changes it. Null if the folder isn't
    /// there, can't be read in full, or holds more than <see cref="MaxFiles"/> files. Never throws.
    /// </summary>
    public static string? Of(string folderPath) => Measure(folderPath)?.Fingerprint;

    /// <summary>The same as <see cref="Of"/>, with how many files and bytes it covers, for showing to the user. Null in the same cases.</summary>
    public static Contents? Measure(string folderPath)
    {
        try
        {
            if (!Directory.Exists(folderPath))
                return null;

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
            var files = new List<(string Full, string Relative)>();
            foreach (var file in Directory.EnumerateFiles(root, "*", Everything))
            {
                if (file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (files.Count >= MaxFiles)
                    return null;

                files.Add((file, Path.GetRelativePath(root, file).Replace('\\', '/')));
            }

            files.Sort((a, b) => string.CompareOrdinal(a.Relative, b.Relative));

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Encoding.UTF8.GetBytes(Version));

            long total = 0;
            var number = new byte[8];
            var buffer = new byte[81920];
            foreach (var (full, relative) in files)
            {
                hash.AppendData(Encoding.UTF8.GetBytes(relative));
                hash.AppendData([0]);

                using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                BinaryPrimitives.WriteInt64LittleEndian(number, stream.Length);
                hash.AppendData(number);
                total += stream.Length;

                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    hash.AppendData(buffer, 0, read);
            }

            return new Contents(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), files.Count, total);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
