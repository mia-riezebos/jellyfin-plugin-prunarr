namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>
/// The scoring parameters the pipeline consumes, sourced from plugin configuration
/// by the caller so the pipeline itself stays pure.
/// </summary>
public sealed record PipelineOptions
{
    /// <summary>Gets the frecency half-life in days (issue #5).</summary>
    public double FrecencyHalfLifeDays { get; init; } = 365;

    /// <summary>Gets the film abandonment window in days (issue #5).</summary>
    public int FilmStaleDays { get; init; } = 30;

    /// <summary>Gets the series staleness window in days; defines the active viewer (issue #5).</summary>
    public int SeriesStaleDays { get; init; } = 90;

    /// <summary>Gets the frontier-distance step per season boundary (issue #13).</summary>
    public double FrontierSeasonStep { get; init; } = 3;

    /// <summary>Gets the frontier distance at which the signal saturates (issue #13).</summary>
    public double FrontierDistanceFullScale { get; init; } = 30;
}
