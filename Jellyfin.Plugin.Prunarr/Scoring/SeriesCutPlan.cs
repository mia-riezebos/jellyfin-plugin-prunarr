using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// What may be cut from a series: the whole thing, whole seasons past the frontier
/// (the leading cut), and the episode range behind the least-advanced active viewer
/// (the trailing cut). Decisions: issues #2, #13, #18.
/// </summary>
/// <param name="WholeSeries">The cut covers everything and collapses to one Series candidate (issue #2).</param>
/// <param name="LeadingSeasons">Season numbers strictly past the frontier's season, each its own candidate.</param>
/// <param name="TrailingEndExclusive">End (exclusive) of the watched episode range deletable behind active viewers, or <c>null</c>.</param>
public sealed record SeriesCutPlan(
    bool WholeSeries,
    IReadOnlyList<int> LeadingSeasons,
    int? TrailingEndExclusive);
