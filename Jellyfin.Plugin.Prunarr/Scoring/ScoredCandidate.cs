using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>The scored candidate: pressure, keep multiplier and the one-line explanation.</summary>
/// <param name="Pressure">Delete pressure 0–100, normalised over the applicable weights.</param>
/// <param name="KeepMultiplier">Product of the applied keep multipliers, 1 when none apply (issue #10).</param>
/// <param name="Explanation">Top-contributor clauses joined into a sentence (issue #12).</param>
/// <param name="Contributions">Per-signal weighted points, descending; ties keep table order.</param>
public sealed record ScoredCandidate(
    double Pressure,
    double KeepMultiplier,
    string Explanation,
    IReadOnlyList<Contribution> Contributions)
{
    /// <summary>Gets the final score: pressure scaled down by the keep multipliers.</summary>
    public double Score => Pressure * KeepMultiplier;
}
