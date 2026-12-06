using System.Collections.Concurrent;
using System.Text;
using Jot.Plugins;

namespace Jot.Plugins.Sample;

/// <summary>
/// Keeps a note called Activity at the top of the open project, with a line for each note made or saved.
/// <para>
/// It shows the intended way to write a plugin: it does its own file work, and uses the host only to ask Jot to
/// look at the folder again. It overrides just the hooks it needs.
/// </para>
/// </summary>
public sealed class ActivityPlugin : IJotPlugin
{
    private const string ActivityFile = "Activity.md";

    private IJotHost? _host;

    // Saves Jot is about to make, by full path, remembered from NoteSaving until NoteUpdated says the save happened.
    private readonly ConcurrentDictionary<string, bool> _autosaves = new(StringComparer.OrdinalIgnoreCase);

    public string Name => "Activity log";

    public ValueTask InitializeAsync(IJotHost host, CancellationToken ct)
    {
        _host = host;
        return ValueTask.CompletedTask;
    }

    // Jot has finished starting. Notify shows a toast and is safe to call from this background thread.
    public ValueTask JotStartedAsync(JotStartedArgs e, CancellationToken ct)
    {
        _host?.Notify("Hello From Sample Plugin");
        return ValueTask.CompletedTask;
    }

    // A "before" hook sees whether the save is Jot's autosave. The "after" hook doesn't say, so it is passed along here.
    // Returning null lets the save go ahead; this plugin never objects.
    public ValueTask<Veto?> NoteSavingAsync(NoteSavingArgs e, CancellationToken ct)
    {
        _autosaves[e.FullPath] = e.IsAutosave;
        return ValueTask.FromResult<Veto?>(null);
    }

    public ValueTask NoteCreatedAsync(NoteArgs e, CancellationToken ct) => Record(e, "Created", ct);

    public ValueTask NoteUpdatedAsync(NoteArgs e, CancellationToken ct)
    {
        // Autosave writes every few seconds while someone types. One line per keystroke burst would drown the log.
        if (_autosaves.TryRemove(e.FullPath, out var autosave) && autosave)
            return ValueTask.CompletedTask;

        return Record(e, "Saved", ct);
    }

    public ValueTask NoteRenamedAsync(NoteRenamedArgs e, CancellationToken ct) =>
        Record(e, $"Renamed \"{e.OldTitle}\" to \"{e.NewTitle}\"", ct);

    private async ValueTask Record(NoteArgs note, string what, CancellationToken ct)
    {
        // Writing the Activity note is this plugin's own doing, so Jot raises nothing for it. A person saving it
        // in Jot does raise NoteUpdated, and that mustn't add a line about the log itself.
        var relative = note.RelativePath.Replace(Path.DirectorySeparatorChar, '/');
        if (string.Equals(relative, ActivityFile, StringComparison.OrdinalIgnoreCase))
            return;

        var file = Path.Combine(note.ProjectPath, ActivityFile);
        var line = $"- {DateTime.Now:yyyy-MM-dd HH:mm}: {what}: {relative}{Environment.NewLine}";

        // Jot calls this plugin's hooks one at a time, but the same plugin can be put in more than one place (the
        // notes folder, a project, a folder), and each copy is told about what is in its own place, so several can
        // write this file at once. Opening it for appending without sharing it makes the others wait their turn, and
        // doing that is also what decides, safely, whether the heading is needed. If it stays busy (a person has it
        // open in another program) the line is skipped rather than failing.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using (var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    if (stream.Length == 0)
                        writer.Write("# Activity" + Environment.NewLine + Environment.NewLine);
                    writer.Write(line);
                }

                // The note now exists or has changed on disk; ask Jot to show it. Safe from this background thread.
                _host?.RefreshFolder(note.ProjectPath);
                return;
            }
            catch (IOException)
            {
                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }
    }
}
