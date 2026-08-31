using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>A Sonarr series record, reduced to the fields scans and matching need (issue #9).</summary>
public sealed record SonarrSeries
{
    /// <summary>Gets the Sonarr id.</summary>
    public int Id { get; init; }

    /// <summary>Gets the TVDb id, the match key.</summary>
    public int TvdbId { get; init; }

    /// <summary>Gets a value indicating whether Sonarr monitors the series. Independent of per-season monitoring.</summary>
    public bool Monitored { get; init; }

    /// <summary>Gets the status: continuing, ended or upcoming. Continuing series stay eligible (issue #13).</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>Gets per-series statistics.</summary>
    public SonarrStatistics? Statistics { get; init; }

    /// <summary>Gets the seasons, each carrying its own size on disk.</summary>
    public IReadOnlyList<SonarrSeason> Seasons { get; init; } = [];
}
