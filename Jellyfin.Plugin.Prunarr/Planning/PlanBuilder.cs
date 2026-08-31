using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Pipeline;

namespace Jellyfin.Plugin.Prunarr.Planning;

/// <summary>Builds reclaim plans from ranked candidates and resolved keeps.</summary>
public static class PlanBuilder
{
    /// <summary>Builds one reclaim plan.</summary>
    /// <param name="candidates">The available candidates.</param>
    /// <param name="keptIds">The Jellyfin ids excluded by the keeps gate.</param>
    /// <param name="targetBytes">The optional reclaim target.</param>
    /// <param name="selectedKeys">The optional exact candidate selection.</param>
    /// <returns>The built reclaim plan.</returns>
    public static ReclaimPlan Build(
        IReadOnlyList<Candidate> candidates,
        IReadOnlySet<Guid> keptIds,
        long? targetBytes = null,
        IReadOnlySet<string>? selectedKeys = null)
    {
        var ranked = candidates.OrderByDescending(candidate => candidate.Scored.Score);
        if (selectedKeys is not null)
        {
            ranked = ranked.Where(candidate => selectedKeys.Contains(candidate.Key))
                .OrderByDescending(candidate => candidate.Scored.Score);
        }

        var considered = ranked.ToList();
        var excludedKept = considered.Count(candidate => keptIds.Contains(candidate.JellyfinId));
        var excludedUnmanaged = considered.Count(candidate => candidate.Unmanaged);
        var eligible = considered.Where(candidate =>
            !keptIds.Contains(candidate.JellyfinId)
            && !candidate.Unmanaged
            && candidate.Actions.Count > 0);

        var selected = new List<Candidate>();
        long plannedBytes = 0;
        foreach (var candidate in eligible)
        {
            if (selectedKeys is null && targetBytes is { } target && plannedBytes >= target)
            {
                break;
            }

            selected.Add(candidate);
            plannedBytes += candidate.Bytes;
        }

        var items = selected.Select(candidate => new PlanItem(
            candidate,
            candidate.Actions.SelectMany(PlanRenderer.Render).ToList()))
            .ToList();
        var targetValue = targetBytes.GetValueOrDefault();
        return new ReclaimPlan(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            items,
            targetValue,
            plannedBytes,
            Math.Max(targetValue - plannedBytes, 0),
            excludedKept,
            excludedUnmanaged);
    }
}
