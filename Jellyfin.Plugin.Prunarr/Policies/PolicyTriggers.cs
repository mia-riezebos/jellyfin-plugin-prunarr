using System;
using System.Collections.Generic;
using System.Globalization;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Evaluates policy triggers without changing engine state.
/// </summary>
public static class PolicyTriggers
{
    /// <summary>
    /// How long a free space trigger waits after any fire. Without this the standing
    /// trigger matches every minute while space stays low and floods the activity feed.
    /// </summary>
    public static readonly TimeSpan SpaceTriggerCooldown = TimeSpan.FromHours(6);

    /// <summary>
    /// Decides whether an enabled policy should run during the current minute.
    /// </summary>
    /// <param name="policy">The policy to evaluate.</param>
    /// <param name="lastFires">The most recent fire time for each policy.</param>
    /// <param name="now">The current local time.</param>
    /// <param name="freeSpaceBytes">The current free space, when available.</param>
    /// <returns><see langword="true"/> when a configured trigger is active.</returns>
    public static bool ShouldFire(
        PrunePolicy policy,
        IReadOnlyDictionary<Guid, DateTimeOffset> lastFires,
        DateTimeOffset now,
        long? freeSpaceBytes)
    {
        if (!policy.Enabled)
        {
            return false;
        }

        var minute = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Offset);
        if (lastFires.TryGetValue(policy.Id, out var lastFire)
            && lastFire.Year == minute.Year
            && lastFire.DayOfYear == minute.DayOfYear
            && lastFire.Hour == minute.Hour
            && lastFire.Minute == minute.Minute)
        {
            return false;
        }

        var dailyTrigger = policy.DailyRunTimes.Exists(runTime =>
            TimeOnly.TryParseExact(runTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            && parsed.Hour == minute.Hour
            && parsed.Minute == minute.Minute);
        var spaceCooldownOver = !lastFires.TryGetValue(policy.Id, out var previousFire)
            || now - previousFire >= SpaceTriggerCooldown;
        var spaceTrigger = policy.FreeSpaceBelowBytes is { } threshold
            && freeSpaceBytes is { } freeSpace
            && freeSpace < threshold
            && spaceCooldownOver;
        return dailyTrigger || spaceTrigger;
    }
}
