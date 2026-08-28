using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>The scored candidate: pressure, final score and its one-line explanation.</summary>
/// <param name="Pressure">Delete pressure 0–100, normalised over the applicable weights.</param>
/// <param name="Score">Pressure after keep multipliers.</param>
/// <param name="Explanation">Top-contributor clauses joined into a sentence (issue #12).</param>
/// <param name="Contributions">Per-signal weighted points, descending.</param>
public sealed record ScoredCandidate(
    double Pressure,
    double Score,
    string Explanation,
    IReadOnlyList<Contribution> Contributions);
