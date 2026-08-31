using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>
/// Joins Jellyfin items to *arr records by provider id only: TMDb/IMDb to Radarr,
/// TVDb to Sonarr. Never paths; Jellyfin and *arr see different mount points and
/// path mapping is a permanent tax (decided while charting the map). Pure: built
/// from fetched lists, then queried in memory.
/// </summary>
public class ArrMatcher
{
    private readonly Dictionary<int, List<MovieCopy>> _byTmdb = [];
    private readonly Dictionary<string, List<MovieCopy>> _byImdb = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, List<SeriesCopy>> _byTvdb = [];

    /// <summary>Indexes one Radarr instance's movie list.</summary>
    /// <param name="instance">The owning instance.</param>
    /// <param name="movies">Its full movie list.</param>
    public void AddMovies(ArrInstance instance, IEnumerable<RadarrMovie> movies)
    {
        foreach (var movie in movies)
        {
            if (!movie.HasFile)
            {
                continue;
            }

            if (movie.TmdbId > 0)
            {
                Append(_byTmdb, movie.TmdbId, new MovieCopy(instance, movie));
            }

            if (!string.IsNullOrEmpty(movie.ImdbId))
            {
                Append(_byImdb, movie.ImdbId, new MovieCopy(instance, movie));
            }
        }
    }

    /// <summary>Indexes one Sonarr instance's series list.</summary>
    /// <param name="instance">The owning instance.</param>
    /// <param name="series">Its full series list.</param>
    public void AddSeries(ArrInstance instance, IEnumerable<SonarrSeries> series)
    {
        foreach (var show in series)
        {
            if (show.TvdbId > 0)
            {
                Append(_byTvdb, show.TvdbId, new SeriesCopy(instance, show));
            }
        }
    }

    /// <summary>
    /// Matches a movie by its provider ids. TMDb wins over IMDb when both are present
    /// so the two keys cannot produce a double match on one instance.
    /// </summary>
    /// <param name="tmdbId">The TMDb id, when Jellyfin has one.</param>
    /// <param name="imdbId">The IMDb id, when Jellyfin has one.</param>
    /// <returns>The match; unmanaged when no instance knows the title.</returns>
    public ArrMatch MatchMovie(int? tmdbId, string? imdbId)
    {
        if (tmdbId is { } tmdb && _byTmdb.TryGetValue(tmdb, out var byTmdb))
        {
            return new ArrMatch(byTmdb, []);
        }

        if (imdbId is not null && _byImdb.TryGetValue(imdbId, out var byImdb))
        {
            return new ArrMatch(byImdb, []);
        }

        return new ArrMatch([], []);
    }

    /// <summary>Matches a series by its TVDb id.</summary>
    /// <param name="tvdbId">The TVDb id, when Jellyfin has one.</param>
    /// <returns>The match; unmanaged when no instance knows the show.</returns>
    public ArrMatch MatchSeries(int? tvdbId)
        => tvdbId is { } tvdb && _byTvdb.TryGetValue(tvdb, out var found)
            ? new ArrMatch([], found)
            : new ArrMatch([], []);

    private static void Append<TKey>(
        Dictionary<TKey, List<MovieCopy>> index,
        TKey key,
        MovieCopy value)
        where TKey : notnull
    {
        if (!index.TryGetValue(key, out var list))
        {
            index[key] = list = [];
        }

        list.Add(value);
    }

    private static void Append(
        Dictionary<int, List<SeriesCopy>> index,
        int key,
        SeriesCopy value)
    {
        if (!index.TryGetValue(key, out var list))
        {
            index[key] = list = [];
        }

        list.Add(value);
    }
}
