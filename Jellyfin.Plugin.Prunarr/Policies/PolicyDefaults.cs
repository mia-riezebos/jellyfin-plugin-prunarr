using System;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Applies server owned defaults to newly created policies.
/// </summary>
public static class PolicyDefaults
{
    /// <summary>
    /// Creates a detached policy that is disabled and report only.
    /// </summary>
    /// <param name="request">The requested policy values.</param>
    /// <param name="id">The server assigned identifier.</param>
    /// <returns>The safely initialized policy.</returns>
    public static PrunePolicy ForCreate(PrunePolicy request, Guid id)
        => Copy(request, id, enabled: false, reportOnly: true);

    /// <summary>
    /// Creates a detached policy update with the route identifier.
    /// </summary>
    /// <param name="request">The requested policy values.</param>
    /// <param name="id">The route identifier.</param>
    /// <returns>The policy update.</returns>
    public static PrunePolicy ForUpdate(PrunePolicy request, Guid id)
        => Copy(request, id, request.Enabled, request.ReportOnly);

    private static PrunePolicy Copy(PrunePolicy request, Guid id, bool enabled, bool reportOnly)
        => new()
        {
            Id = id,
            Name = request.Name,
            Enabled = enabled,
            ReportOnly = reportOnly,
            ScoreThreshold = request.ScoreThreshold,
            QuotaBytes = request.QuotaBytes,
            TrailingCuts = request.TrailingCuts,
            DailyRunTimes = [.. request.DailyRunTimes],
            FreeSpaceBelowBytes = request.FreeSpaceBelowBytes,
        };
}
