namespace Jot.Services.Support;

/// <summary>
/// The outcome of a save or delete that is allowed to refuse. A refusal is an expected answer rather
/// than a fault, and the caller needs the reason to show it. A success may carry a note in
/// <see cref="Reason"/> when something was done differently from what was asked.
/// </summary>
public record OperationResult(bool Succeeded, string? Reason = null)
{
    public static OperationResult Success() => new(true);
    public static OperationResult Success(string? note) => new(true, note);
    public static OperationResult Refused(string reason) => new(false, reason);
}
