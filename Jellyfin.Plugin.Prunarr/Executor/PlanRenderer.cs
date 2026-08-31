using System;
using System.Collections.Generic;
using System.Text.Json;
using Jellyfin.Plugin.Prunarr.Arr;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Renders executor actions as ordered HTTP calls.</summary>
public static class PlanRenderer
{
    private const string FullMovieDocument = "<full GET response with monitored set to false>";
    private const string FullSeriesDocument = "<full GET response with selected seasons monitored set to false>";

    /// <summary>Renders the calls for one action in execution order.</summary>
    /// <param name="action">The action to render.</param>
    /// <returns>The ordered HTTP calls.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The action kind is unknown.</exception>
    public static IReadOnlyList<RenderedCall> Render(ArrAction action)
        => action switch
        {
            DeleteMovieAction movie => RenderMovie(movie),
            DeleteSeasonsAction seasons => RenderSeasons(seasons),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    private static IReadOnlyList<RenderedCall> RenderMovie(DeleteMovieAction action)
    {
        var movieUrl = ArrClient.BuildApiUrl(action.Instance, $"movie/{action.MovieId}");
        return
        [
            new("GET", movieUrl, null),
            new("PUT", movieUrl, FullMovieDocument),
            new("DELETE", ArrClient.BuildApiUrl(action.Instance, $"moviefile/{action.MovieFileId}"), null),
        ];
    }

    private static IReadOnlyList<RenderedCall> RenderSeasons(DeleteSeasonsAction action)
    {
        var seriesUrl = ArrClient.BuildApiUrl(action.Instance, $"series/{action.SeriesId}");
        if (action.EpisodeFileIds.Count == 0)
        {
            return
            [
                new("GET", seriesUrl, null),
                new("PUT", seriesUrl, FullSeriesDocument),
            ];
        }

        var deleteBody = JsonSerializer.Serialize(new { episodeFileIds = action.EpisodeFileIds });
        return
        [
            new("GET", seriesUrl, null),
            new("PUT", seriesUrl, FullSeriesDocument),
            new("DELETE", ArrClient.BuildApiUrl(action.Instance, "episodefile/bulk"), deleteBody),
        ];
    }
}
