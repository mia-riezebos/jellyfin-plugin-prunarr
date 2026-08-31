namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Configures how candidate score controls the grace period.
/// </summary>
/// <param name="MinDays">The minimum grace period in days.</param>
/// <param name="MaxDays">The maximum grace period in days.</param>
/// <param name="FloorScore">The score that receives the maximum grace period.</param>
public sealed record ShelfDurationOptions(
    double MinDays = 7,
    double MaxDays = 21,
    double FloorScore = 50);
