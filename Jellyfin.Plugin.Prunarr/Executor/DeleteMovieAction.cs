using Jellyfin.Plugin.Prunarr.Arr;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Describes unmonitoring a movie and deleting its file.</summary>
/// <param name="Instance">The target Radarr instance.</param>
/// <param name="MovieId">The movie id.</param>
/// <param name="MovieFileId">The movie file id.</param>
public sealed record DeleteMovieAction(
    ArrInstance Instance,
    int MovieId,
    int MovieFileId) : ArrAction(Instance);
