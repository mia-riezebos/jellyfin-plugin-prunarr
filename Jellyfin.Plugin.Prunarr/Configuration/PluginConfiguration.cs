using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Prunarr.Configuration;

/// <summary>
/// Prunarr configuration. Scoring parameters as decided on the v1 decision map
/// (issues #5, #11, #16, #22 on the tracker); the *arr instance list and prune
/// policies land with their own slices.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the frecency half-life in days: a watch this old counts half (issue #5).
    /// </summary>
    public double FrecencyHalfLifeDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets how long a partially watched film may sit untouched before it counts as abandoned (issue #5).
    /// </summary>
    public int FilmStaleDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets how long a series may sit untouched before its viewer stops being "active" (issue #5).
    /// This same window bounds trailing cuts.
    /// </summary>
    public int SeriesStaleDays { get; set; } = 90;

    /// <summary>
    /// Gets or sets the shrinkage prior strength k in (n·observed + k·prior) / (n + k) (issue #11).
    /// </summary>
    public double ShrinkagePriorStrength { get; set; } = 3;

    /// <summary>
    /// Gets or sets the extra frontier-distance step added per season boundary crossed (issue #13).
    /// </summary>
    public double FrontierSeasonStep { get; set; } = 3;

    /// <summary>
    /// Gets or sets the minimum meaningful watch fraction of runtime for a shelf veto (issue #16).
    /// </summary>
    public double VetoWatchFraction { get; set; } = 0.05;
}
