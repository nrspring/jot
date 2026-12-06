using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Interfaces;

/// <summary>What Jot has noted about plugins misbehaving. The same lines are appended to <see cref="FilePath"/>.</summary>
public interface IPluginLog
{
    /// <summary>The log file: load results, hook exceptions, timeouts and dropped events. Rolled to <c>plugins.log.1</c> at 1 MB.</summary>
    string FilePath { get; }

    /// <summary>The latest problem for each plugin that has had one this session, newest first.</summary>
    IReadOnlyList<PluginProblem> LastProblems { get; }
}
