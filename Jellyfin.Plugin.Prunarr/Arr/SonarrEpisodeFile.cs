namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>An episode file; ids feed DELETE /api/v3/episodefile/bulk (issue #9).</summary>
public sealed record SonarrEpisodeFile
{
    /// <summary>Gets the file id.</summary>
    public int Id { get; init; }

    /// <summary>Gets the owning series id.</summary>
    public int SeriesId { get; init; }

    /// <summary>Gets the season number.</summary>
    public int SeasonNumber { get; init; }

    /// <summary>Gets the size in bytes.</summary>
    public long Size { get; init; }
}
