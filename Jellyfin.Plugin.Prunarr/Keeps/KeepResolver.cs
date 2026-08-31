using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Keeps;

/// <summary>
/// Resolves direct and inherited keep markers in caller supplied precedence order.
/// </summary>
public sealed class KeepResolver
{
    private readonly Dictionary<Guid, KeepMarker> _markers;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeepResolver"/> class.
    /// </summary>
    /// <param name="markers">The markers available for resolution.</param>
    public KeepResolver(IReadOnlyList<KeepMarker> markers)
    {
        var markersByTarget = new Dictionary<Guid, KeepMarker>();
        foreach (var marker in markers)
        {
            markersByTarget[marker.TargetId] = marker;
        }

        _markers = markersByTarget;
    }

    /// <summary>
    /// Finds the first live marker on the item or its ordered ancestors.
    /// </summary>
    /// <param name="itemId">The item identifier.</param>
    /// <param name="ancestorIds">The ancestor identifiers, nearest first.</param>
    /// <param name="asOf">The time used to evaluate snooze expiry.</param>
    /// <returns>The effective marker, or <see langword="null"/> when none applies.</returns>
    public KeepMarker? Resolve(Guid itemId, IReadOnlyList<Guid> ancestorIds, DateTimeOffset asOf)
    {
        if (LiveMarker(itemId, asOf) is { } directMarker)
        {
            return directMarker;
        }

        foreach (var ancestorId in ancestorIds)
        {
            if (LiveMarker(ancestorId, asOf) is { } inheritedMarker)
            {
                return inheritedMarker;
            }
        }

        return null;
    }

    private KeepMarker? LiveMarker(Guid targetId, DateTimeOffset asOf)
        => _markers.TryGetValue(targetId, out var marker)
            && (marker.ExpiresAt is null || marker.ExpiresAt > asOf)
                ? marker
                : null;
}
