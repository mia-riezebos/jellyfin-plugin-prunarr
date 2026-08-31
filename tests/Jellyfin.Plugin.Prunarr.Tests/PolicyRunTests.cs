using System;
using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Pipeline;
using Jellyfin.Plugin.Prunarr.Policies;
using Jellyfin.Plugin.Prunarr.Scoring;
using Jellyfin.Plugin.Prunarr.Shelf;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class PolicyRunTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    private static readonly ArrInstance Instance = new()
    {
        Name = "radarr",
        BaseUrl = "http://arr.local",
    };

    [Fact]
    public void Threshold_under_delivers_instead_of_lowering_the_bar()
    {
        var policy = Policy(quotaBytes: 500, scoreThreshold: 70);
        var selection = Select(policy, [Candidate("eligible", 200, 70), Candidate("below", 400, 69)]);

        Assert.Equal("eligible", Assert.Single(selection.Candidates).Key);
        Assert.Equal(300, selection.ShortfallBytes);
        Assert.Equal(1, selection.ExcludedBelowThreshold);
    }

    [Fact]
    public void Trailing_cuts_are_excluded_by_default()
    {
        var trailing = Candidate("trailing", 100, 90) with { Kind = CandidateKind.EpisodeRange };

        var selection = Select(Policy(quotaBytes: 100), [trailing]);

        Assert.Empty(selection.Candidates);
        Assert.Equal(1, selection.ExcludedTrailingCuts);
    }

    [Fact]
    public void An_existing_shelf_claim_wins()
    {
        var selection = Select(
            Policy(quotaBytes: 100),
            [Candidate("claimed", 100, 90)],
            new HashSet<string>(StringComparer.Ordinal) { "claimed" });

        Assert.Empty(selection.Candidates);
        Assert.Equal(1, selection.ExcludedAlreadyShelved);
    }

    [Fact]
    public void Whole_candidates_may_overshoot_the_quota()
    {
        var selection = Select(
            Policy(quotaBytes: 500),
            [Candidate("large", 751, 90), Candidate("small", 100, 80)]);

        Assert.Equal("large", Assert.Single(selection.Candidates).Key);
        Assert.Equal(751, selection.PlannedBytes);
        Assert.Equal(0, selection.ShortfallBytes);
    }

    [Fact]
    public void Renaming_and_disabling_do_not_change_the_settings_hash()
    {
        var policy = Policy(quotaBytes: 500);
        var original = PolicySettingsHash.Compute(policy);

        policy.Name = "Renamed";
        policy.Enabled = false;

        Assert.Equal(original, PolicySettingsHash.Compute(policy));
    }

    [Fact]
    public void Changed_terms_void_owned_entries()
    {
        var policy = Policy(quotaBytes: 500);
        var entry = Entry(policy, PolicySettingsHash.Compute(policy));
        policy.ScoreThreshold++;

        var voided = PolicyRun.FindVoidedEntries(policy, [entry]);

        Assert.Equal(entry, Assert.Single(voided));
    }

    private static PolicySelection Select(
        PrunePolicy policy,
        IReadOnlyList<Candidate> candidates,
        IReadOnlySet<string>? shelvedKeys = null)
        => PolicyRun.SelectForShelving(
            policy,
            candidates,
            new HashSet<Guid>(),
            shelvedKeys ?? new HashSet<string>(StringComparer.Ordinal),
            AsOf);

    private static PrunePolicy Policy(long quotaBytes, double scoreThreshold = 70)
        => new()
        {
            Id = Guid.NewGuid(),
            Name = "Policy",
            Enabled = true,
            QuotaBytes = quotaBytes,
            ScoreThreshold = scoreThreshold,
        };

    private static Candidate Candidate(string key, long bytes, double score)
        => new(
            CandidateKind.Movie,
            key,
            Guid.NewGuid(),
            key,
            bytes,
            false,
            new ScoredCandidate(score, 1, string.Empty, []),
            [new DeleteMovieAction(Instance, 5, 808)]);

    private static ShelfEntry Entry(PrunePolicy policy, string settingsHash)
        => new(
            "candidate",
            Guid.NewGuid(),
            "Candidate",
            100,
            80,
            "Explanation.",
            AsOf,
            AsOf.AddDays(7),
            policy.Id.ToString("D"),
            settingsHash);
}
