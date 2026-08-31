using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Pipeline;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Prunarr.Scan;

/// <summary>
/// The nightly scan: collect snapshots, fetch every enabled *arr instance's lists,
/// match, build candidates, publish the result. Read-only end to end; nothing here
/// can delete or unmonitor anything.
/// </summary>
public class PruneScanTask : IScheduledTask
{
    private readonly ILibraryManager _library;
    private readonly IUserManager _users;
    private readonly IUserDataManager _userData;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<PruneScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PruneScanTask"/> class.
    /// </summary>
    /// <param name="library">The library manager.</param>
    /// <param name="users">The user manager.</param>
    /// <param name="userData">The per-user item data manager.</param>
    /// <param name="httpClientFactory">Factory for the *arr HTTP clients.</param>
    /// <param name="logger">The logger.</param>
    public PruneScanTask(
        ILibraryManager library,
        IUserManager users,
        IUserDataManager userData,
        IHttpClientFactory httpClientFactory,
        ILogger<PruneScanTask> logger)
    {
        _library = library;
        _users = users;
        _userData = userData;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Scan for prune candidates";

    /// <inheritdoc />
    public string Key => "PrunarrScan";

    /// <inheritdoc />
    public string Description => "Ranks every movie, season and series as a deletion candidate. Read-only.";

    /// <inheritdoc />
    public string Category => "Prunarr";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var config = Plugin.Instance!.Configuration;
        var collector = new SnapshotCollector(_library, _users, _userData);

        progress.Report(5);
        var movies = collector.CollectMovies();
        var series = collector.CollectSeries();
        progress.Report(35);

        var matcher = new ArrMatcher();
        var seasonBytes = new Dictionary<(int SeriesId, int SeasonNumber), long>();
        var episodes = new Dictionary<int, IReadOnlyList<SonarrEpisode>>();
        var http = _httpClientFactory.CreateClient(nameof(PruneScanTask));
        foreach (var instance in config.ArrInstances.Where(i => i.Enabled))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var client = new ArrClient(http, instance);
            if (instance.Kind == ArrKind.Radarr)
            {
                matcher.AddMovies(instance, await client.GetMoviesAsync(cancellationToken).ConfigureAwait(false));
            }
            else
            {
                var shows = await client.GetSeriesAsync(cancellationToken).ConfigureAwait(false);
                matcher.AddSeries(instance, shows);
                foreach (var show in shows)
                {
                    var filesTask = client.GetEpisodeFilesAsync(show.Id, cancellationToken);
                    var episodesTask = client.GetEpisodesAsync(show.Id, cancellationToken);
                    await Task.WhenAll(filesTask, episodesTask).ConfigureAwait(false);
                    var files = await filesTask.ConfigureAwait(false);
                    episodes[show.Id] = await episodesTask.ConfigureAwait(false);
                    foreach (var file in files)
                    {
                        var key = (file.SeriesId, file.SeasonNumber);
                        seasonBytes[key] = seasonBytes.GetValueOrDefault(key) + file.Size;
                    }
                }
            }
        }

        progress.Report(70);
        var options = new PipelineOptions
        {
            FrecencyHalfLifeDays = config.FrecencyHalfLifeDays,
            FilmStaleDays = config.FilmStaleDays,
            SeriesStaleDays = config.SeriesStaleDays,
        };
        var builder = new CandidateBuilder(options, startedAt, matcher);
        var candidates = builder.Build(movies, series, seasonBytes, episodes);

        ScanStore.Latest = new ScanResult(startedAt, DateTimeOffset.UtcNow, candidates);
        progress.Report(100);
        _logger.LogInformation(
            "Prunarr scan ranked {Count} candidates from {Movies} movies and {Series} series",
            candidates.Count,
            movies.Count,
            series.Count);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // No prune policies ship (issue #3), but a read-only ranking refresh is not a
        // policy: nightly at 04:00, so the dashboard always has a current list.
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(4).Ticks,
        };
    }
}
