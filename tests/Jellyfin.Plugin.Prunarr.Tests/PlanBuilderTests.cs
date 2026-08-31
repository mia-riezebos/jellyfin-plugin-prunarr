using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Pipeline;
using Jellyfin.Plugin.Prunarr.Planning;
using Jellyfin.Plugin.Prunarr.Scoring;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class PlanBuilderTests
{
    private static readonly ArrInstance Instance = new()
    {
        Name = "radarr",
        BaseUrl = "http://arr.local",
    };

    [Fact]
    public void Target_fill_takes_whole_candidates_and_overshoots()
    {
        var candidates = new[] { Candidate("large", 751, 90), Candidate("small", 100, 80) };

        var plan = PlanBuilder.Build(candidates, new HashSet<Guid>(), targetBytes: 500);

        var item = Assert.Single(plan.Items);
        Assert.Equal("large", item.Candidate.Key);
        Assert.Equal(751, plan.PlannedBytes);
        Assert.Equal(0, plan.ShortfallBytes);
        Assert.Equal(3, item.Calls.Count);
        Assert.Equal(PlanRenderer.Render(item.Candidate.Actions[0]), item.Calls);
    }

    [Fact]
    public void Exhausted_candidates_report_the_target_shortfall()
    {
        var plan = PlanBuilder.Build(
            [Candidate("first", 200, 90), Candidate("second", 140, 80)],
            new HashSet<Guid>(),
            targetBytes: 500);

        Assert.Equal(2, plan.Items.Count);
        Assert.Equal(340, plan.PlannedBytes);
        Assert.Equal(160, plan.ShortfallBytes);
    }

    [Fact]
    public void Explicit_selection_takes_only_selected_keys_in_score_order()
    {
        var plan = PlanBuilder.Build(
            [Candidate("low", 10, 10), Candidate("high", 20, 90), Candidate("middle", 30, 50)],
            new HashSet<Guid>(),
            selectedKeys: new HashSet<string> { "low", "high" });

        Assert.Collection(
            plan.Items,
            item => Assert.Equal("high", item.Candidate.Key),
            item => Assert.Equal("low", item.Candidate.Key));
        Assert.Equal(30, plan.PlannedBytes);
    }

    [Fact]
    public void Kept_candidates_are_excluded_and_counted()
    {
        var kept = Candidate("kept", 200, 90);
        var included = Candidate("included", 100, 80);

        var plan = PlanBuilder.Build(
            [kept, included],
            new HashSet<Guid> { kept.JellyfinId },
            targetBytes: 200);

        Assert.Equal("included", Assert.Single(plan.Items).Candidate.Key);
        Assert.Equal(1, plan.ExcludedKept);
        Assert.Equal(100, plan.ShortfallBytes);
    }

    [Fact]
    public void Unmanaged_candidates_are_excluded_and_counted()
    {
        var plan = PlanBuilder.Build(
            [Candidate("unmanaged", 200, 90, unmanaged: true), Candidate("included", 100, 80)],
            new HashSet<Guid>(),
            targetBytes: 200);

        Assert.Equal("included", Assert.Single(plan.Items).Candidate.Key);
        Assert.Equal(1, plan.ExcludedUnmanaged);
    }

    [Fact]
    public void Candidates_without_actions_cannot_enter_a_plan()
    {
        var candidate = Candidate("no-actions", 200, 90) with { Actions = [] };

        var plan = PlanBuilder.Build([candidate], new HashSet<Guid>(), targetBytes: 200);

        Assert.Empty(plan.Items);
        Assert.Equal(200, plan.ShortfallBytes);
    }

    private static Candidate Candidate(string key, long bytes, double score, bool unmanaged = false)
        => new(
            CandidateKind.Movie,
            key,
            Guid.NewGuid(),
            key,
            bytes,
            unmanaged,
            new ScoredCandidate(score, 1, string.Empty, []),
            [new DeleteMovieAction(Instance, 5, 808)]);
}
