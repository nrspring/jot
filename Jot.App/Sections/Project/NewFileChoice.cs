using Jot.Services.Plugins.Models;

namespace Jot.App.Sections.Project;

/// <summary>One entry of the new-file menu: a note, or a kind of file a plugin offers in the open folder.</summary>
/// <param name="Label">What the menu shows. A plugin's name is added when two plugins offer a type with the same name.</param>
/// <param name="Type">The plugin's file type, or null for a note.</param>
public sealed record NewFileChoice(string Label, OfferedFileType? Type);
