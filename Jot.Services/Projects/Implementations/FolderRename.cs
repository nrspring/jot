using Jot.Services.Support;

namespace Jot.Services.Projects.Implementations;

internal static class FolderRename
{
    /// <summary>Renames a folder, refusing if something is already there. <paramref name="where"/> finishes "...already exists in ...".</summary>
    public static OperationResult Move(string from, string to, string where)
    {
        // "Recipes" to "recipes" is the same path to Windows, which Directory.Move refuses,
        // so a change of case only goes by way of a temporary name.
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            var temp = $"{from}.jot-rename-{Guid.NewGuid():N}";
            Directory.Move(from, temp);
            Directory.Move(temp, to);
            return OperationResult.Success();
        }

        if (Directory.Exists(to) || File.Exists(to))
            return OperationResult.Refused($"A folder named \"{Path.GetFileName(to)}\" already exists in {where}.");

        Directory.Move(from, to);
        return OperationResult.Success();
    }
}
