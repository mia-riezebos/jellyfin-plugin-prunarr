using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// Combines signals into a score: delete pressure × keep multipliers (issue #10),
/// normalised per candidate by the weights that actually apply, explained by
/// templated clauses from the top contributors (issue #12). Pure.
/// </summary>
public static class Scorer
{
    private const double FavouriteMultiplier = 0.30;

    private static readonly IReadOnlyList<(string Name, double Weight, Func<SignalValues, double?> Get)> Signals =
    [
        ("size", 30, s => s.Size),
        ("staleness", 20, s => s.Staleness),
        ("frontier_distance", 12, s => s.FrontierDistance),
        ("abandonment", 12, s => s.Abandonment),
        ("never_watched", 10, s => s.NeverWatched),
        ("shallow_dropoff", 8, s => s.ShallowDropoff),
        ("low_survival", 8, s => s.LowSurvival),
        ("reacquirable", 5, s => s.Reacquirable),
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
        foreach (var (name, weight, get) in Signals)
        {
            if (get(signals) is not { } value)
            {
                continue;
            }

            maxPoints += weight;
            var earned = weight * value;
            points += earned;
            contributions.Add(new Contribution(name, earned));
        }

        contributions.Sort((a, b) => b.Points.CompareTo(a.Points));
        var pressure = maxPoints > 0 ? points / maxPoints * 100 : 0;
        var score = keep.Favourited ? pressure * FavouriteMultiplier : pressure;
        return new ScoredCandidate(pressure, score, Explain(contributions, facts), contributions);
    }

    private static string Explain(IReadOnlyList<Contribution> contributions, ExplanationFacts facts)
        => string.Join(", and ", contributions.Take(2).Select(c => Clause(c.Signal, facts)));

    private static string Clause(string signal, ExplanationFacts facts) => signal switch
    {
        "size" => "large for this library",
        "never_watched" => "never watched here — server is young",
        "staleness" => facts.IdleFor is { } idle
            ? string.Create(CultureInfo.InvariantCulture, $"untouched {(int)idle.TotalDays}d")
            : "untouched",
        "frontier_distance" => "nobody reached it",
        "abandonment" => string.Create(CultureInfo.InvariantCulture, $"{facts.Abandoners} of {facts.Starters} gave up"),
        "shallow_dropoff" => "viewers bailed early",
        "low_survival" => "nobody got far into it",
        "reacquirable" => "easy to re-download",
        _ => signal,
    };
}
