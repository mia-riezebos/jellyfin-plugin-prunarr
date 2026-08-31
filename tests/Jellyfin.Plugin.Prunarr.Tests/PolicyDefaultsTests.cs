using System;
using Jellyfin.Plugin.Prunarr.Policies;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class PolicyDefaultsTests
{
    [Fact]
    public void Create_forces_a_server_id_and_safe_defaults()
    {
        var requested = new PrunePolicy
        {
            Id = Guid.NewGuid(),
            Enabled = true,
            ReportOnly = false,
            DailyRunTimes = ["03:00"],
        };
        var serverId = Guid.NewGuid();

        var created = PolicyDefaults.ForCreate(requested, serverId);

        Assert.Equal(serverId, created.Id);
        Assert.False(created.Enabled);
        Assert.True(created.ReportOnly);
        Assert.NotSame(requested.DailyRunTimes, created.DailyRunTimes);
    }
}
