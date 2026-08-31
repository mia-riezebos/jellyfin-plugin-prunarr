using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>The combined outcome for one plan item.</summary>
/// <param name="Key">The stable candidate key.</param>
/// <param name="Outcome">The combined action outcome.</param>
/// <param name="Actions">The individual action outcomes.</param>
public sealed record PlanItemOutcomeDto(
    string Key,
    string Outcome,
    IReadOnlyList<ActionOutcomeDto> Actions)
{
    /// <summary>Creates one item outcome from its action outcomes.</summary>
    /// <param name="key">The stable candidate key.</param>
    /// <param name="actions">The action outcomes.</param>
    /// <returns>The combined item outcome.</returns>
    public static PlanItemOutcomeDto From(string key, IReadOnlyList<ActionOutcomeDto> actions)
    {
        var outcome = actions.Any(action => action.Outcome == "Failed")
            ? "Failed"
            : actions.Any(action => action.Outcome == "PartiallyApplied")
                ? "PartiallyApplied"
                : "Succeeded";
        return new PlanItemOutcomeDto(key, outcome, actions);
    }
}
