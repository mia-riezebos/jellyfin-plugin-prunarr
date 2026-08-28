using System;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Scoring;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ScorerTests
{
    private static readonly ExplanationFacts NoFacts = new(Abandoners: 0, Starters: 0, IdleFor: null);

    [Fact]
    public void Pressure_is_normalised_by_the_applicable_weights_only()
    {
        // Only size applies and it is maxed: pressure must be 100, not 100 × (30 / total).
        var signals = new SignalValues { Size = 1.0 };
        var scored = Scorer.Score(signals, new KeepSignals(Favourited: false), NoFacts);
        Assert.Equal(100, scored.Pressure, 3);
    }

    [Fact]
    public void A_favourite_multiplies_pressure_down_instead_of_subtracting()
    {
        // Issue #10: size is unbounded, so no fixed penalty could hold; a multiplier scales.
        var signals = new SignalValues { Size = 1.0, Staleness = 1.0 };
        var plain = Scorer.Score(signals, new KeepSignals(Favourited: false), NoFacts);
        var kept = Scorer.Score(signals, new KeepSignals(Favourited: true), NoFacts);
        Assert.Equal(plain.Score * 0.30, kept.Score, 3);
    }

    [Fact]
    public void Inapplicable_signals_do_not_dilute_the_score()
    {
        // A movie has no frontier distance; a season with the same evidence must not
        // outrank it purely because more signal slots exist for its kind (issue #10).
        var movie = new SignalValues { Size = 0.8, Staleness = 0.5 };
        var season = new SignalValues { Size = 0.8, Staleness = 0.5, FrontierDistance = null };
        Assert.Equal(
            Scorer.Score(movie, new KeepSignals(false), NoFacts).Score,
            Scorer.Score(season, new KeepSignals(false), NoFacts).Score,
            3);
    }

    [Fact]
    public void Explanation_names_the_top_two_contributors()
    {
        var signals = new SignalValues { Size = 1.0, Abandonment = 0.9, Reacquirable = 0.1 };
        var facts = new ExplanationFacts(Abandoners: 4, Starters: 5, IdleFor: null);
        var scored = Scorer.Score(signals, new KeepSignals(false), facts);
        Assert.Equal("large for this library, and 4 of 5 gave up", scored.Explanation);
    }

    [Fact]
    public void Explanation_renders_idle_duration()
    {
        var signals = new SignalValues { Staleness = 1.0 };
        var facts = new ExplanationFacts(Abandoners: 0, Starters: 1, IdleFor: TimeSpan.FromDays(431));
        var scored = Scorer.Score(signals, new KeepSignals(false), facts);
        Assert.Equal("untouched 431d", scored.Explanation);
    }

    [Fact]
    public void Contributions_sum_to_the_unnormalised_pressure()
    {
        var signals = new SignalValues { Size = 0.6, Staleness = 0.4, Reacquirable = 1.0 };
        var scored = Scorer.Score(signals, new KeepSignals(false), NoFacts);
        var expected = (0.6 * 30) + (0.4 * 20) + (1.0 * 5);
        Assert.Equal(expected, scored.Contributions.Sum(c => c.Points), 3);
    }
}
