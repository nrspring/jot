namespace Jot.Plugins;

/// <summary>
/// A plugin's refusal of an action Jot is about to take. Returned from one of the "before" hooks (the ones named
/// like <see cref="IJotPlugin.NoteSavingAsync"/>); returning null instead means no objection.
/// </summary>
/// <param name="Reason">Shown to the user as "plugin name: reason", so write it for them.</param>
public sealed record Veto(string Reason);
