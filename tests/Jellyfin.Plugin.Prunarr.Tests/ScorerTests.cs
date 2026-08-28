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
    public void Partial_signals_score_their_share_of_the_applicable_weights()
    {
        // size 0.8 × 30 + staleness 0.5 × 20 = 34 points over 50 applicable → 68.
        var signals = new SignalValues { Size = 0.8, Staleness = 0.5 };
        var scored = Scorer.Score(signals, new KeepSignals(false), NoFacts);
        Assert.Equal(68, scored.Score, 3);
    }

    [Fact]
    public void A_favourite_multiplies_pressure_down_instead_of_subtracting()
    {
        // Issue #10: size is unbounded, so no fixed penalty could hold; a multiplier scales.
        var signals = new SignalValues { Size = 1.0, Staleness = 1.0 };
        var plain = Scorer.Score(signals, new KeepSignals(Favourited: false), NoFacts);
        var kept = Scorer.Score(signals, new KeepSignals(Favourited: true), NoFacts);
        Assert.Equal(plain.Score * 0.30, kept.Score, 3);
        Assert.Equal(0.30, kept.KeepMultiplier, 3);
    }

    [Fact]
    public void Out_of_range_signal_values_are_clamped_so_pressure_stays_under_100()
    {
        // An unnormalised producer (e.g. a raw frontier distance of 6) must saturate,
        // not blow the 0–100 contract and outvote the keep multipliers.
        var signals = new SignalValues { FrontierDistance = 6.0, Size = 0.5 };
        var scored = Scorer.Score(signals, new KeepSignals(false), NoFacts);
        Assert.True(scored.Pressure <= 100, $"pressure was {scored.Pressure}");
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
    public void Zero_point_signals_never_render_as_claims()
    {
        // A clause is a factual claim; a signal that earned nothing has none to make.
        // Without the filter this small, fresh file reads "large for this library".
        var signals = new SignalValues { Size = 0.0, Staleness = 0.4 };
        var facts = new ExplanationFacts(0, 1, TimeSpan.FromDays(200));
        var scored = Scorer.Score(signals, new KeepSignals(false), facts);
        Assert.Equal("untouched 200d", scored.Explanation);
    }

    [Fact]
    public void All_zero_signals_explain_as_no_delete_pressure()
    {
        var signals = new SignalValues { Size = 0.0, Reacquirable = 0.0 };
        var scored = Scorer.Score(signals, new KeepSignals(false), NoFacts);
        Assert.Equal(0, scored.Score, 3);
        Assert.Equal("no delete pressure", scored.Explanation);
    }

    [Fact]
    public void Equal_point_ties_keep_the_declared_signal_order()
    {
        // size 0.4 → 12 points ties frontier_distance 1.0 → 12 points; the stable
        // ordering keeps table order so explanations are deterministic across runs.
        var signals = new SignalValues { Size = 0.4, FrontierDistance = 1.0 };
        var scored = Scorer.Score(signals, new KeepSignals(false), NoFacts);
        Assert.Equal("large for this library, and nobody reached it", scored.Explanation);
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
