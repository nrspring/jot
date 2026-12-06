namespace Jot.Services.Plugins.Models;

/// <summary>Something that went wrong in a plugin while Jot was calling it.</summary>
/// <param name="FolderPath">The plugin's folder, which matches <see cref="PluginInfo.FolderPath"/>.</param>
/// <param name="PluginName">The plugin's name.</param>
/// <param name="Hook">The hook that was being called, such as <c>NoteSavingAsync</c>.</param>
/// <param name="Message">What happened, in a line.</param>
/// <param name="When">When it happened, in local time.</param>
public sealed record PluginProblem(string FolderPath, string PluginName, string Hook, string Message, DateTime When);
