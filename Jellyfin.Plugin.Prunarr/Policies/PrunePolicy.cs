using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Defines one unattended pruning policy.
/// </summary>
public class PrunePolicy
{
    /// <summary>
    /// Gets or sets the policy identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the policy name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the policy can run.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the policy only reports proposed work.
    /// </summary>
    public bool ReportOnly { get; set; } = true;

    /// <summary>
    /// Gets or sets the minimum candidate score.
    /// </summary>
    public double ScoreThreshold { get; set; } = 70;

    /// <summary>
    /// Gets or sets the maximum target bytes for one run.
    /// </summary>
    public long QuotaBytes { get; set; } = 200L * 1024 * 1024 * 1024;

    /// <summary>
    /// Gets or sets a value indicating whether trailing episode cuts are eligible.
    /// </summary>
    public bool TrailingCuts { get; set; }

    /// <summary>
    /// Gets or sets the daily run times in twenty four hour notation.
    /// </summary>
    [SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "The XML configuration contract requires List properties.")]
    [SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The XML configuration serializer requires a setter.")]
    public List<string> DailyRunTimes { get; set; } = [];

    /// <summary>
    /// Gets or sets the free space threshold that triggers a run.
    /// </summary>
    public long? FreeSpaceBelowBytes { get; set; }
}
