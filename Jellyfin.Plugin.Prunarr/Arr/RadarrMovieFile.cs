namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>The file behind a Radarr movie. The id survives unmonitoring (issue #9).</summary>
public sealed record RadarrMovieFile
{
    /// <summary>Gets the file id, the target of DELETE /api/v3/moviefile/{id}.</summary>
    public int Id { get; init; }

    /// <summary>Gets the size in bytes.</summary>
    public long Size { get; init; }
}
