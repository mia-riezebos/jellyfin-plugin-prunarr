using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>Requests a target based or exact selection plan.</summary>
public sealed record BuildPlanRequest
{
    /// <summary>Gets the optional reclaim target.</summary>
    public long? TargetBytes { get; init; }

    /// <summary>Gets the optional exact candidate keys.</summary>
    public IReadOnlyList<string>? CandidateKeys { get; init; }
}
