using System;
using Jellyfin.Plugin.Prunarr.Shelf;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class LeavingSoonSyncTests
{
    private static readonly Guid First = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Second = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Third = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Fourth = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public void Diff_returns_additions_in_desired_order()
    {
        var result = LeavingSoonSync.Diff([First, Second, Third], [Second]);

        Assert.Equal([First, Third], result.ToAdd);
        Assert.Empty(result.ToRemove);
    }

    [Fact]
    public void Diff_returns_removals_in_current_order()
    {
        var result = LeavingSoonSync.Diff([Second], [First, Second, Third]);

        Assert.Empty(result.ToAdd);
        Assert.Equal([First, Third], result.ToRemove);
    }

    [Fact]
    public void Diff_returns_both_halves_in_their_input_order()
    {
        var result = LeavingSoonSync.Diff([Third, Second, Fourth], [First, Second]);

        Assert.Equal([Third, Fourth], result.ToAdd);
        Assert.Equal([First], result.ToRemove);
    }

    [Fact]
    public void Diff_returns_empty_halves_when_membership_matches()
    {
        var result = LeavingSoonSync.Diff([First, Second], [Second, First]);

        Assert.Empty(result.ToAdd);
        Assert.Empty(result.ToRemove);
    }
}
