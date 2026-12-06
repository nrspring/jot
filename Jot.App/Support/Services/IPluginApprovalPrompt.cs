using Jot.App.Sections.PluginApproval;
using Jot.Services.Plugins.Models;

namespace Jot.App.Support.Services;

/// <summary>How the main window asks the user about plugins nobody has said yes to, so a test can answer instead of a person.</summary>
public interface IPluginApprovalPrompt
{
    /// <summary>
    /// Shows the plugins that need an answer and waits for the decision. Closing the popup any other way than Continue
    /// gives Not now for all of them. Call on the UI thread.
    /// </summary>
    /// <param name="pending">The plugins to ask about, in call order.</param>
    /// <param name="notesFolder">The notes folder, so places can be shown relative to it.</param>
    Task<PluginApprovalResult> AskAsync(IReadOnlyList<PluginCandidate> pending, string? notesFolder);

    /// <summary>Tells the user that their choices couldn't be saved, so Jot will ask again next launch. Call on the UI thread.</summary>
    void TellNotSaved();
}
