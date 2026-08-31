using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Pipeline;
using Jellyfin.Plugin.Prunarr.Shelf;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Applies pure policy decisions to ranked candidates and shelf entries.
/// </summary>
public static class PolicyRun
{
    /// <summary>
    /// Selects whole candidates without lowering the policy threshold.
    /// </summary>
    /// <param name="policy">The policy terms.</param>
    /// <param name="candidates">The available candidates.</param>
    /// <param name="keptIds">The Jellyfin item identifiers blocked by keep markers.</param>
    /// <param name="alreadyShelvedKeys">The candidate keys already claimed by any shelf entry.</param>
    /// <param name="asOf">The time represented by the selection.</param>
    /// <returns>The selection and exclusion counts.</returns>
    public static PolicySelection SelectForShelving(
        PrunePolicy policy,
        IReadOnlyList<Candidate> candidates,
        IReadOnlySet<Guid> keptIds,
        IReadOnlySet<string> alreadyShelvedKeys,
        DateTimeOffset asOf)
    {
        var eligible = new List<Candidate>();
        var belowThreshold = 0;
        var kept = 0;
        var unmanaged = 0;
        var withoutActions = 0;
        var trailingCuts = 0;
        var alreadyShelved = 0;

        foreach (var candidate in candidates.OrderByDescending(candidate => candidate.Scored.Score))
        {
            if (candidate.Scored.Score < policy.ScoreThreshold)
            {
                belowThreshold++;
            }
            else if (keptIds.Contains(candidate.JellyfinId))
            {
                kept++;
            }
            else if (candidate.Unmanaged)
            {
                unmanaged++;
            }
            else if (candidate.Actions.Count == 0)
            {
                withoutActions++;
            }
            else if (!policy.TrailingCuts && candidate.Kind == CandidateKind.EpisodeRange)
            {
                trailingCuts++;
            }
            else if (alreadyShelvedKeys.Contains(candidate.Key))
            {
                alreadyShelved++;
            }
            else
            {
                eligible.Add(candidate);
            }
        }

        var selected = new List<Candidate>();
        long plannedBytes = 0;
        foreach (var candidate in eligible)
        {
            if (plannedBytes >= policy.QuotaBytes)
            {
                break;
            }

            selected.Add(candidate);
            plannedBytes += candidate.Bytes;
        }

        return new PolicySelection(
            selected,
            plannedBytes,
            Math.Max(policy.QuotaBytes - plannedBytes, 0),
            belowThreshold,
            kept,
            unmanaged,
            withoutActions,
            trailingCuts,
            alreadyShelved,
            asOf);
    }

    /// <summary>
    /// Finds owned shelf entries whose consent hash no longer matches the policy.
    /// </summary>
    /// <param name="policy">The current policy.</param>
    /// <param name="entries">The entries owned by the policy.</param>
    /// <returns>The entries whose consent is void.</returns>
    public static IReadOnlyList<ShelfEntry> FindVoidedEntries(
        PrunePolicy policy,
        IReadOnlyList<ShelfEntry> entries)
    {
        var settingsHash = PolicySettingsHash.Compute(policy);
        return entries
            .Where(entry => !string.Equals(entry.OwnerSettingsHash, settingsHash, StringComparison.Ordinal))
            .ToList();
    }
}
