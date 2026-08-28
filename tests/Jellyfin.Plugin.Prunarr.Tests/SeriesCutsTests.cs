using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Scoring;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class SeriesCutsTests
{
    /// <summary>Ten episodes across three seasons: S1 e0–e3, S2 e4–e6, S3 e7–e9.</summary>
    private static readonly IReadOnlyList<int> Seasons =
        new[] { 1, 1, 1, 1, 2, 2, 2, 3, 3, 3 };

    [Fact]
    public void Never_started_series_collapses_to_a_whole_series_cut()
    {
        var plan = SeriesCuts.Plan(Seasons, new List<ViewerPosition>());
        Assert.True(plan.WholeSeries);
    }

    [Fact]
    public void Abandoned_series_with_no_active_viewer_goes_whole()
    {
        // Issue #13: the season-boundary buffer is a courtesy to active viewers only.
        var viewers = new[] { new ViewerPosition(FurthestEpisodeIndex: 2, Active: false) };
        var plan = SeriesCuts.Plan(Seasons, viewers);
        Assert.True(plan.WholeSeries);
    }

    [Fact]
    public void Leading_cut_spares_the_frontier_season_when_a_viewer_is_active()
    {
        // Active viewer furthest at S1E3 (index 2): S1 survives, S2 and S3 are candidates.
        var viewers = new[] { new ViewerPosition(2, Active: true) };
        var plan = SeriesCuts.Plan(Seasons, viewers);
        Assert.False(plan.WholeSeries);
        Assert.Equal(new[] { 2, 3 }, plan.LeadingSeasons);
    }

    [Fact]
    public void Frontier_is_the_furthest_viewer_not_the_typical_one()
    {
        var viewers = new[] { new ViewerPosition(2, true), new ViewerPosition(8, true) };
        var plan = SeriesCuts.Plan(Seasons, viewers);
        Assert.Empty(plan.LeadingSeasons); // frontier in S3, nothing past it
    }

    [Fact]
    public void Trailing_cut_stops_behind_the_least_advanced_active_viewer()
    {
        // A at index 8 (active), E at index 4 (active), B bailed at index 1 long ago.
        var viewers = new[]
        {
            new ViewerPosition(8, Active: true),
            new ViewerPosition(4, Active: true),
            new ViewerPosition(1, Active: false),
        };
        var plan = SeriesCuts.Plan(Seasons, viewers);
        // Abandoner B does not hold the line (issue #2): range is [0, 4).
        Assert.Equal(4, plan.TrailingEndExclusive);
    }

    [Fact]
    public void No_trailing_cut_when_the_least_advanced_active_viewer_is_at_the_start()
    {
        var viewers = new[] { new ViewerPosition(0, Active: true) };
        Assert.Null(SeriesCuts.Plan(Seasons, viewers).TrailingEndExclusive);
    }

    [Fact]
    public void Frontier_distance_staircases_at_season_boundaries()
    {
        // Episode 3 ahead within the same season vs. 3 ahead across one boundary.
        var within = SeriesCuts.FrontierDistance(episodesPast: 3, seasonsPast: 0, seasonStep: 3);
        var across = SeriesCuts.FrontierDistance(episodesPast: 3, seasonsPast: 1, seasonStep: 3);
        Assert.Equal(3, within);
        Assert.Equal(6, across);
    }
}
