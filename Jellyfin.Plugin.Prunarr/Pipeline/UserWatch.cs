using System;

namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>
/// One user's Jellyfin state for one item, reduced to what scoring reads.
/// Absence of a record means the user never touched the item, which is itself
/// the signal (issue #4).
/// </summary>
/// <param name="UserId">Stable user id; departed users' history persists as anonymous ids (issue #4).</param>
/// <param name="Played">Jellyfin's Played flag. Finished is the flag, full stop (issue #5).</param>
/// <param name="PositionFraction">Resume position over runtime in [0, 1], or <c>null</c> when unknown.</param>
/// <param name="LastPlayed">When the user last played the item, or <c>null</c>.</param>
/// <param name="Favourite">Whether the user favourited the item.</param>
public sealed record UserWatch(
    string UserId,
    bool Played,
    double? PositionFraction,
    DateTimeOffset? LastPlayed,
    bool Favourite);
