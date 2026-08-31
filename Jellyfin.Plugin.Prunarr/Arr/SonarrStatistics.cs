namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>Size and count statistics as Sonarr reports them.</summary>
public sealed record SonarrStatistics
{
    /// <summary>Gets the size on disk in bytes.</summary>
    public long SizeOnDisk { get; init; }

    /// <summary>Gets the number of episode files present.</summary>
    public int EpisodeFileCount { get; init; }
}
