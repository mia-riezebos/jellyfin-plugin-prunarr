using System;
using Jellyfin.Plugin.Prunarr.Shelf;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ShelfDurationTests
{
    private static readonly ShelfDurationOptions Options = new();

    [Fact]
    public void Scores_below_the_floor_receive_the_maximum_duration()
        => Assert.Equal(TimeSpan.FromDays(21), ShelfDuration.For(25, Options));

    [Fact]
    public void Scores_between_the_bounds_receive_a_linearly_scaled_duration()
        => Assert.Equal(TimeSpan.FromDays(14), ShelfDuration.For(75, Options));

    [Fact]
    public void Scores_above_one_hundred_receive_the_minimum_duration()
        => Assert.Equal(TimeSpan.FromDays(7), ShelfDuration.For(125, Options));
}
