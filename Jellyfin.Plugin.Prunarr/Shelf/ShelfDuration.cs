using System;

namespace Jellyfin.Plugin.Prunarr.Shelf;

/// <summary>
/// Calculates the grace period from a frozen candidate score.
/// </summary>
public static class ShelfDuration
{
    private const double MaximumScore = 100;

    /// <summary>
    /// Calculates a linearly scaled grace period with both ends clamped.
    /// </summary>
    /// <param name="score">The frozen candidate score.</param>
    /// <param name="options">The duration options.</param>
    /// <returns>The grace period for the score.</returns>
    public static TimeSpan For(double score, ShelfDurationOptions options)
    {
        if (score <= options.FloorScore)
        {
            return TimeSpan.FromDays(options.MaxDays);
        }

        if (score >= MaximumScore || options.FloorScore >= MaximumScore)
        {
            return TimeSpan.FromDays(options.MinDays);
        }

        var progress = (score - options.FloorScore) / (MaximumScore - options.FloorScore);
        var days = options.MaxDays + ((options.MinDays - options.MaxDays) * progress);
        return TimeSpan.FromDays(days);
    }
}
