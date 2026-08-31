namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>A Radarr movie record, reduced to the fields scans and matching need (issue #9).</summary>
public sealed record RadarrMovie
{
    /// <summary>Gets the Radarr id.</summary>
    public int Id { get; init; }

    /// <summary>Gets the TMDb id, the primary match key.</summary>
    public int TmdbId { get; init; }

    /// <summary>Gets the IMDb id, the secondary match key.</summary>
    public string? ImdbId { get; init; }

    /// <summary>Gets a value indicating whether Radarr monitors this movie.</summary>
    public bool Monitored { get; init; }

    /// <summary>Gets a value indicating whether a file exists on disk.</summary>
    public bool HasFile { get; init; }

    /// <summary>Gets the size on disk in bytes; identical to the movie file's size.</summary>
    public long SizeOnDisk { get; init; }

    /// <summary>Gets the movie file, when one exists. Its id is the delete target.</summary>
    public RadarrMovieFile? MovieFile { get; init; }
}
