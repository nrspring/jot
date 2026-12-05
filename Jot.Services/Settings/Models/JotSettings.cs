namespace Jot.Services.Settings.Models;

public class JotSettings
{
    /// <summary>The parent folder. Each subfolder of it is a project. Null until the user has chosen one.</summary>
    public string? NotesRoot { get; set; }
}
