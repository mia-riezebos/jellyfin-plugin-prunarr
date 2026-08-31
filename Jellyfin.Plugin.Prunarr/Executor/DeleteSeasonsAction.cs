using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Arr;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Describes unmonitoring seasons and deleting their episode files.</summary>
/// <param name="Instance">The target Sonarr instance.</param>
/// <param name="SeriesId">The series id.</param>
/// <param name="SeasonNumbers">The season numbers to unmonitor.</param>
/// <param name="EpisodeFileIds">The episode file ids to delete.</param>
public sealed record DeleteSeasonsAction(
    ArrInstance Instance,
    int SeriesId,
    IReadOnlyList<int> SeasonNumbers,
    IReadOnlyList<int> EpisodeFileIds) : ArrAction(Instance);
