using System.Collections.ObjectModel;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Policies;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Prunarr.Configuration;

/// <summary>
/// Prunarr configuration. The three staleness/decay parameters the scan pipeline
/// will consume; each further knob ships in the slice that first reads it.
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
    /// Gets or sets the minimum shelf duration in days.
    /// </summary>
    public double ShelfMinDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets the maximum shelf duration in days.
    /// </summary>
    public double ShelfMaxDays { get; set; } = 21;

    /// <summary>
    /// Gets or sets the watched runtime fraction that vetoes deletion.
    /// </summary>
    public double VetoWatchFraction { get; set; } = 0.05;

    /// <summary>
    /// Gets or sets a value indicating whether Prunarr publishes the Leaving Soon collection.
    /// </summary>
    public bool PublishLeavingSoonCollection { get; set; } = true;

    /// <summary>
    /// Gets the configured *arr instances. A list, because multi-instance is
    /// the supported shape (issue #2); one Jellyfin title may match several.
    /// </summary>
    public Collection<ArrInstance> ArrInstances { get; } = [];

    /// <summary>
    /// Gets the configured prune policies.
    /// </summary>
    public Collection<PrunePolicy> Policies { get; } = [];

    /// <summary>
    /// Gets or sets the policy report webhook URL.
    /// </summary>
    public string WebhookUrl { get; set; } = string.Empty;
}
