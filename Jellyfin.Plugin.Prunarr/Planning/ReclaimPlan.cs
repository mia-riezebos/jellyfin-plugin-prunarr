using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Planning;

/// <summary>A short lived proposal for reclaiming storage.</summary>
/// <param name="Id">The plan identifier.</param>
/// <param name="BuiltAt">The plan creation time.</param>
/// <param name="Items">The candidates included in the plan.</param>
/// <param name="TargetBytes">The requested reclaim target.</param>
/// <param name="PlannedBytes">The bytes covered by selected candidates.</param>
/// <param name="ShortfallBytes">The target bytes that eligible candidates could not cover.</param>
/// <param name="ExcludedKept">The number of kept candidates excluded.</param>
/// <param name="ExcludedUnmanaged">The number of unmanaged candidates excluded.</param>
public sealed record ReclaimPlan(
    Guid Id,
    DateTimeOffset BuiltAt,
    IReadOnlyList<PlanItem> Items,
    long TargetBytes,
    long PlannedBytes,
    long ShortfallBytes,
    int ExcludedKept,
    int ExcludedUnmanaged);
