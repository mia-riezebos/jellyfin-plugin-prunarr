using System;
using Jellyfin.Plugin.Prunarr.Executor;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>The outcome of one arr action.</summary>
/// <param name="Instance">The arr instance name.</param>
/// <param name="Outcome">The action outcome.</param>
/// <param name="Error">The final error, when one occurred.</param>
/// <param name="Attempts">The attempt count, when execution failed.</param>
public sealed record ActionOutcomeDto(
    string Instance,
    string Outcome,
    string? Error,
    int? Attempts)
{
    /// <summary>Maps one action execution to its wire shape.</summary>
    /// <param name="execution">The action execution.</param>
    /// <returns>The action outcome DTO.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The result kind is unknown.</exception>
    public static ActionOutcomeDto From(ActionExecution execution)
        => execution.Result switch
        {
            Succeeded => new(execution.Action.Instance.Name, "Succeeded", null, null),
            Failed failed => new(execution.Action.Instance.Name, "Failed", failed.Error, failed.Attempts),
            PartiallyApplied partial => new(
                execution.Action.Instance.Name,
                "PartiallyApplied",
                partial.Error,
                partial.Attempts),
            _ => throw new ArgumentOutOfRangeException(nameof(execution)),
        };
}
