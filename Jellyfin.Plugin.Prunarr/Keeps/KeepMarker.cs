using System;

namespace Jellyfin.Plugin.Prunarr.Keeps;

/// <summary>
/// Records a human decision to protect an item or container from pruning.
/// </summary>
/// <param name="TargetId">The protected item or container identifier.</param>
/// <param name="SetBy">The username that set the marker.</param>
/// <param name="SetAt">The time when the marker was set.</param>
/// <param name="Reason">The optional reason for the marker.</param>
/// <param name="ExpiresAt">The optional snooze expiry time.</param>
public sealed record KeepMarker(
    Guid TargetId,
    string SetBy,
    DateTimeOffset SetAt,
    string? Reason,
    DateTimeOffset? ExpiresAt);
