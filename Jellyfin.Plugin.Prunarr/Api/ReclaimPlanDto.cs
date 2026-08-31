using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Planning;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>A reclaim plan safe to serialize.</summary>
/// <param name="Id">The plan id.</param>
/// <param name="BuiltAt">The plan creation time.</param>
/// <param name="Items">The selected plan items.</param>
/// <param name="TargetBytes">The requested reclaim target.</param>
/// <param name="PlannedBytes">The planned reclaim bytes.</param>
/// <param name="ShortfallBytes">The target shortfall.</param>
/// <param name="ExcludedKept">The kept candidate count.</param>
/// <param name="ExcludedUnmanaged">The unmanaged candidate count.</param>
public sealed record ReclaimPlanDto(
    Guid Id,
    DateTimeOffset BuiltAt,
    IReadOnlyList<PlanItemDto> Items,
    long TargetBytes,
    long PlannedBytes,
    long ShortfallBytes,
    int ExcludedKept,
    int ExcludedUnmanaged)
{
    /// <summary>Maps a reclaim plan to its safe wire shape.</summary>
    /// <param name="plan">The reclaim plan.</param>
    /// <returns>The plan DTO.</returns>
    public static ReclaimPlanDto From(ReclaimPlan plan)
        => new(
            plan.Id,
            plan.BuiltAt,
            plan.Items.Select(PlanItemDto.From).ToList(),
            plan.TargetBytes,
            plan.PlannedBytes,
            plan.ShortfallBytes,
            plan.ExcludedKept,
            plan.ExcludedUnmanaged);
}
