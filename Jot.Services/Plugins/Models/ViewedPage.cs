namespace Jot.Services.Plugins.Models;

/// <summary>What a viewer plugin gave for a file: the page, or why there is none.</summary>
/// <param name="Html">The page. Null when <paramref name="Error"/> is set.</param>
/// <param name="Error">Worded for the user, such as "Excel couldn't show this file: …". Null when there is a page.</param>
public sealed record ViewedPage(string? Html, string? Error)
{
    public bool Succeeded => Html is not null;
}
