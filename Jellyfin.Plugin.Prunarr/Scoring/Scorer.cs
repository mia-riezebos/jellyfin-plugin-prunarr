using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// Combines signals into a score: delete pressure × keep multipliers (issue #10),
/// normalised per candidate by the weights that actually apply, explained through
/// templated clauses from the top contributors (issue #12). Pure.
/// </summary>
public static class Scorer
{
    private const double FavouriteMultiplier = 0.30;

    // One row per signal: its weight, where its value lives, and the clause that
    // explains it, declared together so a signal cannot exist without a sentence.
    private static readonly IReadOnlyList<SignalDescriptor> Signals =
    [
        new("size", 30, s => s.Size, _ => "large for this library"),
        new("staleness", 20, s => s.Staleness, f => f.IdleFor is { } idle
            ? string.Create(CultureInfo.InvariantCulture, $"untouched {idle.Days}d")
            : "untouched"),
        new("frontier_distance", 12, s => s.FrontierDistance, _ => "nobody reached it"),
        new("abandonment", 12, s => s.Abandonment, f =>
            string.Create(CultureInfo.InvariantCulture, $"{f.Abandoners} of {f.Starters} gave up")),
        new("never_watched", 10, s => s.NeverWatched, _ => "never watched here"),
        new("shallow_dropoff", 8, s => s.ShallowDropoff, _ => "viewers bailed early"),
        new("low_survival", 8, s => s.LowSurvival, _ => "nobody got far into it"),
        new("reacquirable", 5, s => s.Reacquirable, _ => "easy to re-download"),
    ];

    /// <summary>Scores one candidate.</summary>
    /// <param name="signals">Delete-direction signal values; <c>null</c> means not applicable.</param>
    /// <param name="keep">Keep signals.</param>
    /// <param name="facts">Numbers for the explanation clauses.</param>
    /// <returns>The scored candidate.</returns>
    public static ScoredCandidate Score(SignalValues signals, KeepSignals keep, ExplanationFacts facts)
    {
        var contributions = new List<Contribution>();
        double points = 0;
        double maxPoints = 0;
        foreach (var signal in Signals)
        {
            if (signal.Get(signals) is not { } raw)
            {
                continue;
            }

            var value = Math.Clamp(raw, 0.0, 1.0);
            maxPoints += signal.Weight;
            var earned = signal.Weight * value;
            points += earned;
            contributions.Add(new Contribution(signal.Name, earned));
        }

        // OrderBy is stable, so equal-point ties keep the declared table order and the
        // explanation is deterministic across runs.
        var ordered = contributions.OrderByDescending(c => c.Points).ToList();
        var pressure = maxPoints > 0 ? points / maxPoints * 100 : 0;
        var multiplier = keep.Favourited ? FavouriteMultiplier : 1.0;
        return new ScoredCandidate(pressure, multiplier, Explain(ordered, facts), ordered);
    }

    private static string Explain(IReadOnlyList<Contribution> ordered, ExplanationFacts facts)
    {
        // A clause is a factual claim about the item; a signal that earned nothing has
        // no claim to make, so zero-point contributions never render (SPEC §6).
        var clauses = ordered
            .Where(c => c.Points > 0)
            .Take(2)
            .Select(c => Signals.First(s => s.Name == c.Signal).Clause(facts));
        var sentence = string.Join(", and ", clauses);
        return sentence.Length > 0 ? sentence : "no delete pressure";
    }

    private sealed record SignalDescriptor(
        string Name,
        double Weight,
        Func<SignalValues, double?> Get,
        Func<ExplanationFacts, string> Clause);
}
