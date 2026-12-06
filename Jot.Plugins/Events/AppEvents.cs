namespace Jot.Plugins;

/// <summary>Jot has finished starting.</summary>
/// <param name="JotVersion">The version of Jot.</param>
/// <param name="NotesRoot">The folder holding the projects.</param>
public sealed record JotStartedArgs(Version JotVersion, string NotesRoot);

/// <summary>Jot is shutting down.</summary>
/// <param name="NotesRoot">The folder holding the projects.</param>
public sealed record JotClosingArgs(string NotesRoot);
