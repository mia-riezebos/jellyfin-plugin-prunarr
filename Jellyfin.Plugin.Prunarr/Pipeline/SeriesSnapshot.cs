using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>A series as the collector hands it to the pure pipeline. Zero Jellyfin types.</summary>
/// <param name="JellyfinId">The Jellyfin item id.</param>
/// <param name="Name">Display title.</param>
/// <param name="TvdbId">TVDb id when present; the *arr match key.</param>
/// <param name="Episodes">Episodes in aired order, specials excluded (issue #2).</param>
/// <param name="Favourited">Whether any user favourited the series itself.</param>
public sealed record SeriesSnapshot(
    Guid JellyfinId,
    string Name,
    int? TvdbId,
    IReadOnlyList<EpisodeSnapshot> Episodes,
    bool Favourited);
