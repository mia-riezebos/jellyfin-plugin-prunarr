namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>One season of a Sonarr series.</summary>
public sealed record SonarrSeason
{
    /// <summary>Gets the season number; 0 is specials.</summary>
    public int SeasonNumber { get; init; }

    /// <summary>Gets a value indicating whether Sonarr monitors this season.</summary>
    public bool Monitored { get; init; }

    /// <summary>Gets per-season statistics. Season size arrives here for free (issue #9).</summary>
    public SonarrStatistics? Statistics { get; init; }
}
