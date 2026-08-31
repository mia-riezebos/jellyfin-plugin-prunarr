using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Prunarr.Pipeline;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Prunarr.Scan;

/// <summary>
/// Reads the Jellyfin library into the pure snapshot records the pipeline consumes.
/// This is the only class that touches BaseItem; everything downstream is testable
/// without a server.
/// </summary>
public class SnapshotCollector
{
    private readonly ILibraryManager _library;
    private readonly IUserManager _users;
    private readonly IUserDataManager _userData;

    /// <summary>
    /// Initializes a new instance of the <see cref="SnapshotCollector"/> class.
    /// </summary>
    /// <param name="library">The library manager.</param>
    /// <param name="users">The user manager.</param>
    /// <param name="userData">The per-user item data manager.</param>
    public SnapshotCollector(ILibraryManager library, IUserManager users, IUserDataManager userData)
    {
        _library = library;
        _users = users;
        _userData = userData;
    }

    /// <summary>Collects every movie snapshot.</summary>
    /// <returns>The snapshots.</returns>
    public IReadOnlyList<MovieSnapshot> CollectMovies()
    {
        var users = _users.Users.ToList();
        return Query(BaseItemKind.Movie)
            .OfType<Movie>()
            .Select(movie => new MovieSnapshot(
                movie.Id,
                movie.Name,
                ParseInt(movie.GetProviderId(MetadataProvider.Tmdb)),
                movie.GetProviderId(MetadataProvider.Imdb),
                Watches(users, movie)))
            .ToList();
    }

    /// <summary>Collects every series snapshot, episodes in aired order, specials excluded.</summary>
    /// <returns>The snapshots.</returns>
    public IReadOnlyList<SeriesSnapshot> CollectSeries()
    {
        var users = _users.Users.ToList();
        var episodesBySeries = Query(BaseItemKind.Episode)
            .OfType<Episode>()
            .Where(e => e.ParentIndexNumber is > 0 && e.IndexNumber is not null)
            .GroupBy(e => e.SeriesId)
            .ToDictionary(g => g.Key, g => g
                .OrderBy(e => e.ParentIndexNumber)
                .ThenBy(e => e.IndexNumber)
                .ToList());

        return Query(BaseItemKind.Series)
            .OfType<Series>()
            .Select(series => new SeriesSnapshot(
                series.Id,
                series.Name,
                ParseInt(series.GetProviderId(MetadataProvider.Tvdb)),
                episodesBySeries.GetValueOrDefault(series.Id, [])
                    .Select(e => new EpisodeSnapshot(e.ParentIndexNumber!.Value, Watches(users, e)))
                    .ToList(),
                users.Any(u => _userData.GetUserData(u, series)?.IsFavorite == true)))
            .ToList();
    }

    private IReadOnlyList<BaseItem> Query(BaseItemKind kind)
        => _library.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [kind],
            Recursive = true,
        });

    private List<UserWatch> Watches(IReadOnlyList<User> users, BaseItem item)
    {
        var watches = new List<UserWatch>();
        foreach (var user in users)
        {
            var data = _userData.GetUserData(user, item);
            if (data is null || (!data.Played && data.PlaybackPositionTicks <= 0 && !data.IsFavorite))
            {
                continue;
            }

            double? fraction = item.RunTimeTicks is > 0 && data.PlaybackPositionTicks > 0
                ? Math.Clamp(data.PlaybackPositionTicks / (double)item.RunTimeTicks.Value, 0, 1)
                : null;
            watches.Add(new UserWatch(
                user.Id.ToString("N"),
                data.Played,
                fraction,
                data.LastPlayedDate,
                data.IsFavorite));
        }

        return watches;
    }

    private static int? ParseInt(string? value)
        => int.TryParse(value, out var parsed) ? parsed : null;
}
