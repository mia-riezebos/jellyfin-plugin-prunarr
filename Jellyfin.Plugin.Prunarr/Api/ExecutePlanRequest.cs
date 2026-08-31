using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>Requests plan execution in an explicit mode.</summary>
public sealed record ExecutePlanRequest
{
    /// <summary>Gets a value indicating whether execution only returns rendered calls.</summary>
    [JsonRequired]
    public required bool DryRun { get; init; }
}
