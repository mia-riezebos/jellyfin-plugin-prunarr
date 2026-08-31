using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Pipeline;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Describes candidates selected by one policy run.
/// </summary>
/// <param name="Candidates">The selected candidates.</param>
/// <param name="PlannedBytes">The selected reclaimable bytes.</param>
/// <param name="ShortfallBytes">The quota bytes that eligible candidates could not fill.</param>
/// <param name="ExcludedBelowThreshold">The candidates below the score threshold.</param>
/// <param name="ExcludedKept">The candidates blocked by keep markers.</param>
/// <param name="ExcludedUnmanaged">The candidates without managed actions.</param>
/// <param name="ExcludedWithoutActions">The candidates without actions.</param>
/// <param name="ExcludedTrailingCuts">The trailing cuts disabled by the policy.</param>
/// <param name="ExcludedAlreadyShelved">The candidates already claimed by a shelf entry.</param>
/// <param name="AsOf">The time represented by this selection.</param>
public sealed record PolicySelection(
    IReadOnlyList<Candidate> Candidates,
    long PlannedBytes,
    long ShortfallBytes,
    int ExcludedBelowThreshold,
    int ExcludedKept,
    int ExcludedUnmanaged,
    int ExcludedWithoutActions,
    int ExcludedTrailingCuts,
    int ExcludedAlreadyShelved,
    DateTimeOffset AsOf);
