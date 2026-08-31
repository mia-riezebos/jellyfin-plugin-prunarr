using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>One episode within a series snapshot, in aired order.</summary>
/// <param name="SeasonNumber">Season number; the collector excludes specials (issue #2).</param>
/// <param name="Watches">Every user's state for this episode.</param>
public sealed record EpisodeSnapshot(
    int SeasonNumber,
    IReadOnlyList<UserWatch> Watches);
