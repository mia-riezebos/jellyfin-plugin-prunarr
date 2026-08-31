using System;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>
/// Defines the caller supplied values for a keep marker.
/// </summary>
public sealed record KeepRequest
{
    /// <summary>
    /// Gets the item or container identifier to protect.
    /// </summary>
    public Guid TargetId { get; init; }

    /// <summary>
    /// Gets the optional reason for the marker.
    /// </summary>
    public string? Reason { get; init; }

    /// <summary>
    /// Gets the optional snooze expiry time.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; init; }
}
