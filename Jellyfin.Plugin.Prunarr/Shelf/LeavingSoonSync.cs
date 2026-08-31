using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Calculates stable membership changes for the Leaving Soon collection.
/// </summary>
public static class LeavingSoonSync
{
    /// <summary>
    /// Calculates the items to add and remove while preserving input order.
    /// </summary>
    /// <param name="desired">The desired collection item identifiers.</param>
    /// <param name="current">The current collection item identifiers.</param>
    /// <returns>The ordered item identifiers to add and remove.</returns>
    public static (IReadOnlyList<Guid> ToAdd, IReadOnlyList<Guid> ToRemove) Diff(
        IReadOnlyCollection<Guid> desired,
        IReadOnlyCollection<Guid> current)
    {
        var desiredSet = desired.ToHashSet();
        var currentSet = current.ToHashSet();
        return (
            desired.Where(itemId => !currentSet.Contains(itemId)).Distinct().ToArray(),
            current.Where(itemId => !desiredSet.Contains(itemId)).Distinct().ToArray());
    }
}
