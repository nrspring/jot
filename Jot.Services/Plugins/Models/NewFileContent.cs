namespace Jot.Services.Plugins.Models;

/// <summary>What a file type plugin gave for a new file: the bytes, or why there are none.</summary>
/// <param name="Bytes">What the new file holds. Null when <paramref name="Error"/> is set.</param>
/// <param name="Error">Worded for the user, such as "Excel couldn't make the file: …". Null when there are bytes.</param>
public sealed record NewFileContent(byte[]? Bytes, string? Error)
{
    public bool Succeeded => Bytes is not null;
}
