using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>
/// What may be cut from a series: the whole thing, whole seasons past the frontier
/// (the leading cut), and the episode range behind the least-advanced active viewer
/// (the trailing cut). Decisions: issues #2, #13, #18. Construct via <see cref="Whole"/>
/// or <see cref="Partial"/> so a whole-series plan cannot also carry partial cuts.
/// </summary>
public sealed record SeriesCutPlan
{
    private SeriesCutPlan(bool wholeSeries, IReadOnlyList<int> leadingSeasons, int? trailingEndExclusive)
    {
        WholeSeries = wholeSeries;
        LeadingSeasons = leadingSeasons;
        TrailingEndExclusive = trailingEndExclusive;
    }

    /// <summary>Gets the plan whose cut covers everything, collapsing to one Series candidate (issue #2).</summary>
    public static SeriesCutPlan Whole { get; } = new(true, [], null);

    /// <summary>Gets a value indicating whether the cut covers the entire series.</summary>
    public bool WholeSeries { get; }

    /// <summary>Gets season numbers strictly past the frontier's season, each its own candidate.</summary>
    public IReadOnlyList<int> LeadingSeasons { get; }

    /// <summary>Gets the end (exclusive) of the watched range deletable behind active viewers, or <c>null</c>.</summary>
    public int? TrailingEndExclusive { get; }

    /// <summary>Creates a partial plan of leading seasons and an optional trailing range.</summary>
    /// <param name="leadingSeasons">Season numbers past the frontier.</param>
    /// <param name="trailingEndExclusive">Trailing range end, or <c>null</c> for none.</param>
    /// <returns>The plan.</returns>
    public static SeriesCutPlan Partial(IReadOnlyList<int> leadingSeasons, int? trailingEndExclusive)
        => new(false, leadingSeasons, trailingEndExclusive);
}
