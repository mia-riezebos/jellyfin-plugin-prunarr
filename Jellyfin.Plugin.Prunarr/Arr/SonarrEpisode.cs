namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>A Sonarr episode used to map ranked ranges to episode files.</summary>
public sealed record SonarrEpisode
{
    /// <summary>Gets the episode id.</summary>
    public int Id { get; init; }

    /// <summary>Gets the owning series id.</summary>
    public int SeriesId { get; init; }

    /// <summary>Gets the season number.</summary>
    public int SeasonNumber { get; init; }

    /// <summary>Gets the episode number within its season.</summary>
    public int EpisodeNumber { get; init; }

    /// <summary>Gets a value indicating whether this episode has a file.</summary>
    public bool HasFile { get; init; }

    /// <summary>Gets the episode file id, when a file exists.</summary>
    public int EpisodeFileId { get; init; }
}
