using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Policies;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class PolicyTriggersTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 31, 12, 30, 45, TimeSpan.FromHours(2));

    [Fact]
    public void Matching_daily_time_fires_once_in_its_minute()
    {
        var policy = Policy("12:30");

        Assert.True(PolicyTriggers.ShouldFire(policy, new Dictionary<Guid, DateTimeOffset>(), Now, null));
        Assert.False(PolicyTriggers.ShouldFire(
            policy,
            new Dictionary<Guid, DateTimeOffset> { [policy.Id] = Now.AddSeconds(-30) },
            Now,
            null));
    }

    [Fact]
    public void Each_of_multiple_daily_times_can_fire()
    {
        var policy = Policy("08:15", "12:30", "23:45");
        var lastFires = new Dictionary<Guid, DateTimeOffset>();

        Assert.True(PolicyTriggers.ShouldFire(policy, lastFires, Now, null));
        Assert.True(PolicyTriggers.ShouldFire(policy, lastFires, Now.AddHours(11).AddMinutes(15), null));
    }

    [Fact]
    public void Low_free_space_fires_the_standing_trigger()
    {
        var policy = Policy();
        policy.FreeSpaceBelowBytes = 100;

        Assert.True(PolicyTriggers.ShouldFire(
            policy,
            new Dictionary<Guid, DateTimeOffset>(),
            Now,
            freeSpaceBytes: 99));
        Assert.False(PolicyTriggers.ShouldFire(
            policy,
            new Dictionary<Guid, DateTimeOffset>(),
            Now,
            freeSpaceBytes: null));
    }

    [Fact]
    public void Disabled_policy_never_fires()
    {
        var policy = Policy("12:30");
        policy.Enabled = false;
        policy.FreeSpaceBelowBytes = 100;

        Assert.False(PolicyTriggers.ShouldFire(
            policy,
            new Dictionary<Guid, DateTimeOffset>(),
            Now,
            freeSpaceBytes: 0));
    }

    private static PrunePolicy Policy(params string[] dailyRunTimes)
        => new()
        {
            Id = Guid.NewGuid(),
            Enabled = true,
            DailyRunTimes = [.. dailyRunTimes],
        };

    [Fact]
    public void Space_trigger_respects_the_cooldown_instead_of_firing_every_minute()
    {
        var policy = new PrunePolicy { Id = Guid.NewGuid(), Enabled = true, FreeSpaceBelowBytes = 100 };
        var now = new DateTimeOffset(2026, 8, 14, 12, 0, 0, TimeSpan.Zero);
        var recentFire = new Dictionary<Guid, DateTimeOffset> { [policy.Id] = now.AddMinutes(-5) };
        var oldFire = new Dictionary<Guid, DateTimeOffset> { [policy.Id] = now - PolicyTriggers.SpaceTriggerCooldown };

        Assert.False(PolicyTriggers.ShouldFire(policy, recentFire, now, freeSpaceBytes: 50));
        Assert.True(PolicyTriggers.ShouldFire(policy, oldFire, now, freeSpaceBytes: 50));
    }
}
