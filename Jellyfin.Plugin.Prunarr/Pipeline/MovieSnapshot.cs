using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>A movie as the collector hands it to the pure pipeline. Zero Jellyfin types.</summary>
/// <param name="JellyfinId">The Jellyfin item id.</param>
/// <param name="Name">Display title.</param>
/// <param name="TmdbId">TMDb id when present; the primary *arr match key.</param>
/// <param name="ImdbId">IMDb id when present.</param>
/// <param name="Watches">Every user's state; users who never touched it are absent.</param>
public sealed record MovieSnapshot(
    Guid JellyfinId,
    string Name,
    int? TmdbId,
    string? ImdbId,
    IReadOnlyList<UserWatch> Watches);
