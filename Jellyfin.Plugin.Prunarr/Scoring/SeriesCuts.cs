using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Scoring;

/// <summary>Pure cut generation for series. See <see cref="SeriesCutPlan"/>.</summary>
public static class SeriesCuts
{
    /// <summary>
    /// Plans the cuts for one series. Viewer indices are clamped into the episode list,
    /// because watch history can outlive episodes: a previous trailing cut, missing files,
    /// or a mid-import scan all shrink the list while user data still points past its end.
    /// </summary>
    /// <param name="episodeSeasons">Season number of each episode, in aired order, specials excluded.</param>
    /// <param name="viewers">Every viewer who ever started the series.</param>
    /// <returns>The cut plan.</returns>
    public static SeriesCutPlan Plan(IReadOnlyList<int> episodeSeasons, IReadOnlyList<ViewerPosition> viewers)
    {
        // One pass, because the asymmetry is the point: the frontier is the furthest
        // *any* viewer reached, while the trailing bound listens to active viewers only.
        // Abandoners never hold the line (issue #2).
        var frontier = -1;
        var activeMin = int.MaxValue;
        foreach (var viewer in viewers)
        {
            frontier = Math.Max(frontier, viewer.FurthestEpisodeIndex);
            if (viewer.Active)
            {
                activeMin = Math.Min(activeMin, viewer.FurthestEpisodeIndex);
            }
        }

        // No active viewer means nobody to be courteous to: never started, finished, or
        // abandoned, the whole show is one candidate either way (issues #2, #13).
        if (activeMin == int.MaxValue)
        {
            return SeriesCutPlan.Whole;
        }

        if (episodeSeasons.Count == 0)
        {
            return SeriesCutPlan.Partial([], null);
        }

        frontier = Math.Clamp(frontier, 0, episodeSeasons.Count - 1);
        var frontierSeason = episodeSeasons[frontier];

        // Aired order makes the leading seasons a contiguous suffix past the frontier.
        var leading = new List<int>();
        for (var i = frontier + 1; i < episodeSeasons.Count; i++)
        {
            var season = episodeSeasons[i];
            if (season > frontierSeason && (leading.Count == 0 || leading[^1] != season))
            {
                leading.Add(season);
            }
        }

        var bound = Math.Min(activeMin, episodeSeasons.Count);
        return SeriesCutPlan.Partial(leading, bound > 0 ? bound : null);
    }

    /// <summary>
    /// Frontier distance, staircased and normalised: episodes past the frontier plus a step
    /// per season boundary crossed, so the signal and the season-boundary cut rule agree
    /// (issue #13), scaled into [0, 1] for the scorer.
    /// </summary>
    /// <param name="episodesPast">Episodes past the frontier.</param>
    /// <param name="seasonsPast">Season boundaries crossed.</param>
    /// <param name="seasonStep">Extra distance per boundary.</param>
    /// <param name="fullScale">Distance at which the signal saturates to 1.</param>
    /// <returns>The normalised staircased distance in [0, 1].</returns>
    public static double FrontierDistance(int episodesPast, int seasonsPast, double seasonStep, double fullScale)
        => fullScale <= 0 ? 1.0 : Math.Min(1.0, (episodesPast + (seasonsPast * seasonStep)) / fullScale);
}
