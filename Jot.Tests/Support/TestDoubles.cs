using Jot.Plugins;
using Jot.Services.Interfaces;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Tests;

public sealed class TestConfig(string folder) : IAppConfig
{
    public string DataLocation => folder;

    public string SettingsFilePath => Path.Combine(folder, "settings.json");

    public string SuggestedNotesRoot => Path.Combine(folder, "suggested");

    public Version Version => new(1, 0);
}

public sealed class TestPlugin(string name, TimeSpan delay, string? veto = null) : IJotPlugin
{
    public int Asked;

    public TimeSpan Delay { get; set; } = delay;

    public string Name => name;

    public async ValueTask<Veto?> NoteSavingAsync(NoteSavingArgs e, CancellationToken ct)
    {
        Interlocked.Increment(ref Asked);
        await Task.Delay(Delay, ct);
        return veto is null ? null : new Veto(veto);
    }
}

public sealed class NoPluginUi : IPluginUi
{
    public void ShowMessage(string pluginName, string message) { }

    public void RefreshProject() { }

    public void RefreshFolder(string fullPath) { }
}

public sealed class NoApprovals : IPluginApprovals
{
    public string FilePath => string.Empty;

    public ApprovalState StateOf(string folderPath, string? fingerprint) => ApprovalState.Approved;

    public bool IsApproved(string folderPath, string? fingerprint) => true;

    public bool Approve(IEnumerable<PluginApproval> approvals) => true;

    public bool Forget(string folderPath) => true;
}

public sealed class ReportingPlugin(string name) : IJotPlugin
{
    public int Called;

    public string? Says { get; set; }

    public string Name => name;

    public ValueTask<Report?> NoteUpdatedAsync(NoteArgs e, CancellationToken ct)
    {
        var says = Says;
        Interlocked.Increment(ref Called);
        return ValueTask.FromResult(says is null ? null : new Report(says));
    }
}

/// <summary>A log that keeps what it is told, to check what was said.</summary>
public sealed class RecordingLog : IAppLog
{
    public List<string> Infos { get; } = [];

    public List<string> Warnings { get; } = [];

    public List<string> Errors { get; } = [];

    public string FilePath => string.Empty;

    public void Info(string message) => Infos.Add(message);

    public void Warning(string message) => Warnings.Add(message);

    public void Error(string message, Exception? exception = null) => Errors.Add(message);
}
