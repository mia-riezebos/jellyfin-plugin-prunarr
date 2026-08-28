using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>Pure cut-generation for series. See <see cref="SeriesCutPlan"/>.</summary>
public static class SeriesCuts
{
    /// <summary>
    /// Plans the cuts for one series.
    /// </summary>
    /// <param name="episodeSeasons">Season number of each episode, in aired order, specials excluded.</param>
    /// <param name="viewers">Every viewer who ever started the series.</param>
    /// <returns>The cut plan.</returns>
    public static SeriesCutPlan Plan(IReadOnlyList<int> episodeSeasons, IReadOnlyList<ViewerPosition> viewers)
    {
        // No active viewer means nobody to be courteous to: never started, finished, or
        // abandoned — the whole show is one candidate either way (issues #2, #13).
        if (!viewers.Any(v => v.Active))
        {
            return new SeriesCutPlan(true, [], null);
        }

        var frontier = viewers.Max(v => v.FurthestEpisodeIndex);
        var frontierSeason = episodeSeasons[frontier];
        var leading = episodeSeasons
            .Where(s => s > frontierSeason)
            .Distinct()
            .Order()
            .ToList();

        // Trailing bound: the least-advanced *active* viewer. Abandoners don't hold the
        // line (issue #2). No range when that viewer is still at the start.
        var bound = viewers.Where(v => v.Active).Min(v => v.FurthestEpisodeIndex);
        int? trailing = bound > 0 ? bound : null;

        return new SeriesCutPlan(false, leading, trailing);
    }

    /// <summary>
    /// Frontier distance, staircased: episodes past the frontier plus a step per season
    /// boundary crossed, so the signal and the season-boundary cut rule agree (issue #13).
    /// </summary>
    /// <param name="episodesPast">Episodes past the frontier.</param>
    /// <param name="seasonsPast">Season boundaries crossed.</param>
    /// <param name="seasonStep">Extra distance per boundary.</param>
    /// <returns>The staircased distance.</returns>
    public static double FrontierDistance(int episodesPast, int seasonsPast, double seasonStep)
        => episodesPast + (seasonsPast * seasonStep);
}
