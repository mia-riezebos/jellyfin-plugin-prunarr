namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Pairs an action with its result.</summary>
/// <param name="Action">The executed action.</param>
/// <param name="Result">The action result.</param>
public sealed record ActionExecution(ArrAction Action, ActionResult Result);
