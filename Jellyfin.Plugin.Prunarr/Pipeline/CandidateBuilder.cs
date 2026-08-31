using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Scoring;

namespace Jellyfin.Plugin.Prunarr.Pipeline;

/// <summary>
/// Turns snapshots plus *arr matches into ranked candidates. Pure: time arrives as
/// <c>asOf</c>, every tunable arrives in <see cref="PipelineOptions"/>, and the only
/// types consumed are this assembly's own records. Ports the model validated against
/// the real library (issues #21, #22); the frozen reference is prototype/score.py.
/// </summary>
public class CandidateBuilder
{
    private readonly PipelineOptions _options;
    private readonly DateTimeOffset _asOf;
    private readonly ArrMatcher _matcher;

    /// <summary>
    /// Initializes a new instance of the <see cref="CandidateBuilder"/> class.
    /// </summary>
    /// <param name="options">Scoring parameters.</param>
    /// <param name="asOf">The scan moment; the pipeline never reads a clock.</param>
    /// <param name="matcher">The provider-id matcher, already fed every instance's lists.</param>
    public CandidateBuilder(PipelineOptions options, DateTimeOffset asOf, ArrMatcher matcher)
    {
        _options = options;
        _asOf = asOf;
        _matcher = matcher;
    }

    /// <summary>Builds and ranks every candidate.</summary>
    /// <param name="movies">All movie snapshots.</param>
    /// <param name="series">All series snapshots.</param>
    /// <param name="seasonBytes">Bytes per (Sonarr series id, season number), from episode files.</param>
    /// <param name="episodes">Episodes per Sonarr series id.</param>
    /// <returns>Candidates, highest score first.</returns>
    public IReadOnlyList<Candidate> Build(
        IReadOnlyList<MovieSnapshot> movies,
        IReadOnlyList<SeriesSnapshot> series,
        IReadOnlyDictionary<(int SeriesId, int SeasonNumber), long> seasonBytes,
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> episodes)
    {
        var historyDepth = HistoryDepth(movies, series);
        var finishRates = FinishRates(movies, series);
        var candidates = new List<Candidate>();

        // Movies: one candidate per *arr record, so merged Jellyfin versions of one
        // title cannot appear twice (issues #2, #21).
        var seenMovieRecords = new HashSet<(string Instance, int Id)>();
        var movieSizes = new List<long>();
        var matchedMovies = new List<(MovieSnapshot Snapshot, ArrMatch Match)>();
        foreach (var movie in movies)
        {
            var match = _matcher.MatchMovie(movie.TmdbId, movie.ImdbId);
            if (!match.Unmanaged && !seenMovieRecords.Add((match.Movies[0].Instance.Name, match.Movies[0].Movie.Id)))
            {
                continue;
            }

            matchedMovies.Add((movie, match));
            if (!match.Unmanaged)
            {
                movieSizes.Add(match.Movies.Sum(c => c.Movie.SizeOnDisk));
            }
        }

        movieSizes.Sort();
        var movieMedian = movieSizes.Count > 0 ? movieSizes[movieSizes.Count / 2] : 0;

        foreach (var (movie, match) in matchedMovies)
        {
            candidates.Add(BuildMovie(movie, match, movieMedian, historyDepth, finishRates));
        }

        var seasonSizes = seasonBytes.Values.Where(b => b > 0).Order().ToList();
        var seasonMedian = seasonSizes.Count > 0 ? seasonSizes[seasonSizes.Count / 2] : 0;
        foreach (var show in series)
        {
            candidates.AddRange(BuildSeries(show, seasonBytes, episodes, seasonMedian, historyDepth, finishRates));
        }

        return candidates.OrderByDescending(c => c.Scored.Score).ToList();
    }

    /// <summary>
    /// How far back observable history reaches, as a ramp in [0, 1] (issue #11).
    /// Derived from the oldest last-played date, so it grows with the server.
    /// </summary>
    private double HistoryDepth(IReadOnlyList<MovieSnapshot> movies, IReadOnlyList<SeriesSnapshot> series)
    {
        var oldest = AllWatches(movies, series)
            .Select(w => w.LastPlayed)
            .Where(d => d is not null)
            .DefaultIfEmpty(null)
            .Min();
        if (oldest is null)
        {
            return 0;
        }

        var days = (_asOf - oldest.Value).TotalDays;
        return Math.Clamp(days / 365.0, 0, 1);
    }

    /// <summary>Each user's own finish rate, feeding the symmetric critic weight (issue #5).</summary>
    private static Dictionary<string, double> FinishRates(
        IReadOnlyList<MovieSnapshot> movies, IReadOnlyList<SeriesSnapshot> series)
    {
        var started = new Dictionary<string, int>();
        var finished = new Dictionary<string, int>();
        foreach (var watch in AllWatches(movies, series))
        {
            started[watch.UserId] = started.GetValueOrDefault(watch.UserId) + 1;
            if (watch.Played)
            {
                finished[watch.UserId] = finished.GetValueOrDefault(watch.UserId) + 1;
            }
        }

        return started.ToDictionary(kv => kv.Key, kv => (double)finished.GetValueOrDefault(kv.Key) / kv.Value);
    }

    private static IEnumerable<UserWatch> AllWatches(
        IReadOnlyList<MovieSnapshot> movies, IReadOnlyList<SeriesSnapshot> series)
        => movies.SelectMany(m => m.Watches)
            .Concat(series.SelectMany(s => s.Episodes).SelectMany(e => e.Watches));

    private Candidate BuildMovie(
        MovieSnapshot movie,
        ArrMatch match,
        long movieMedian,
        double historyDepth,
        IReadOnlyDictionary<string, double> finishRates)
    {
        var bytes = match.Movies.Sum(c => c.Movie.SizeOnDisk);
        var audience = Audience(movie.Watches, _options.FilmStaleDays, historyDepth, finishRates);
        var signals = new SignalValues
        {
            Size = match.Unmanaged ? null : Evidence.RelativeSize(bytes, movieMedian),
            NeverWatched = audience.Starters == 0 ? historyDepth : 0.0,
            Staleness = audience.Starters > 0 ? 1 - Frecency(audience.LastPlayed) : null,
            Abandonment = audience.AbandonmentSignal,
            ShallowDropoff = audience.DropoffSignal,
        };
        var favourited = movie.Watches.Any(w => w.Favourite);
        var scored = Scorer.Score(signals, new KeepSignals(favourited), audience.Facts(_asOf));
        var actions = match.Movies
            .Where(copy => copy.Movie.MovieFile is not null)
            .Select(copy => (ArrAction)new DeleteMovieAction(
                copy.Instance,
                copy.Movie.Id,
                copy.Movie.MovieFile!.Id))
            .ToList();
        return new Candidate(
            CandidateKind.Movie,
            CandidateKey(CandidateKind.Movie, movie.JellyfinId),
            movie.JellyfinId,
            movie.Name,
            bytes,
            match.Unmanaged,
            scored,
            actions);
    }

    private IEnumerable<Candidate> BuildSeries(
        SeriesSnapshot show,
        IReadOnlyDictionary<(int SeriesId, int SeasonNumber), long> seasonBytes,
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> episodes,
        long seasonMedian,
        double historyDepth,
        IReadOnlyDictionary<string, double> finishRates)
    {
        var match = _matcher.MatchSeries(show.TvdbId);
        var sonarr = match.Series.Count > 0 ? match.Series[0].Series : null;
        var totalBytes = match.Series.Sum(c => c.Series.Statistics?.SizeOnDisk ?? 0);

        var viewers = Viewers(show);
        var plan = SeriesCuts.Plan(show.Episodes.Select(e => e.SeasonNumber).ToList(), viewers);

        var allWatches = show.Episodes.SelectMany(e => e.Watches).ToList();
        var audience = Audience(allWatches, _options.SeriesStaleDays, historyDepth, finishRates);
        var survival = show.Episodes.Count > 0 && viewers.Count > 0
            ? (viewers.Max(v => v.FurthestEpisodeIndex) + 1.0) / show.Episodes.Count
            : 0.0;
        var baseSignals = new SignalValues
        {
            NeverWatched = audience.Starters == 0 ? historyDepth : 0.0,
            Staleness = audience.Starters > 0 ? 1 - Frecency(audience.LastPlayed) : null,
            Abandonment = audience.AbandonmentSignal,
            ShallowDropoff = audience.DropoffSignal,
            LowSurvival = audience.Starters > 0 ? (1 - survival) * historyDepth : null,
        };
        var keep = new KeepSignals(show.Favourited || allWatches.Any(w => w.Favourite));
        var facts = audience.Facts(_asOf);

        if (plan.WholeSeries)
        {
            var signals = baseSignals with
            {
                Size = sonarr is null ? null : Evidence.RelativeSize(totalBytes, seasonMedian * 3),
            };
            yield return new Candidate(
                CandidateKind.Series,
                CandidateKey(CandidateKind.Series, show.JellyfinId),
                show.JellyfinId,
                show.Name,
                totalBytes,
                match.Unmanaged,
                Scorer.Score(signals, keep, facts),
                SeriesActions(match, episodes));
            yield break;
        }

        // Leading cut: one Season candidate per season past the frontier (issue #2).
        var frontier = viewers.Count > 0 ? viewers.Max(v => v.FurthestEpisodeIndex) : 0;
        var frontierClamped = Math.Clamp(frontier, 0, Math.Max(show.Episodes.Count - 1, 0));
        var frontierSeason = show.Episodes.Count > 0 ? show.Episodes[frontierClamped].SeasonNumber : 0;
        foreach (var seasonNumber in plan.LeadingSeasons)
        {
            var bytes = sonarr is null ? 0 : seasonBytes.GetValueOrDefault((sonarr.Id, seasonNumber));
            var episodesPast = show.Episodes.TakeWhile(e => e.SeasonNumber < seasonNumber).Count() - frontierClamped;
            var signals = baseSignals with
            {
                Size = sonarr is null ? null : Evidence.RelativeSize(bytes, seasonMedian),
                FrontierDistance = SeriesCuts.FrontierDistance(
                    Math.Max(episodesPast, 0),
                    seasonNumber - frontierSeason,
                    _options.FrontierSeasonStep,
                    _options.FrontierDistanceFullScale),
            };
            yield return new Candidate(
                CandidateKind.Season,
                CandidateKey(CandidateKind.Season, show.JellyfinId, seasonNumber),
                show.JellyfinId,
                string.Create(CultureInfo.InvariantCulture, $"{show.Name} — S{seasonNumber}"),
                bytes,
                match.Unmanaged,
                Scorer.Score(signals, keep, facts),
                SeasonActions(match, seasonNumber, episodes));
        }

        // Trailing cut: the watched range behind the least-advanced active viewer.
        if (plan.TrailingEndExclusive is { } trailingEnd && totalBytes > 0 && show.Episodes.Count > 0)
        {
            var bytes = (long)(totalBytes * (trailingEnd / (double)show.Episodes.Count));
            var signals = baseSignals with
            {
                Size = sonarr is null ? null : Evidence.RelativeSize(bytes, seasonMedian),
            };
            yield return new Candidate(
                CandidateKind.EpisodeRange,
                CandidateKey(CandidateKind.EpisodeRange, show.JellyfinId, trailingEnd),
                show.JellyfinId,
                string.Create(CultureInfo.InvariantCulture, $"{show.Name} — first {trailingEnd} episodes"),
                bytes,
                match.Unmanaged,
                Scorer.Score(signals, keep, facts),
                EpisodeRangeActions(match, trailingEnd, episodes));
        }
    }

    private static string CandidateKey(CandidateKind kind, Guid jellyfinId, int? suffix = null)
        => suffix is { } value
            ? string.Create(CultureInfo.InvariantCulture, $"{kind}:{jellyfinId:N}:{value}")
            : string.Create(CultureInfo.InvariantCulture, $"{kind}:{jellyfinId:N}");

    private static List<ArrAction> SeasonActions(
        ArrMatch match,
        int seasonNumber,
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> episodes)
        => match.Series.Select(copy => (ArrAction)new DeleteSeasonsAction(
            copy.Instance,
            copy.Series.Id,
            [seasonNumber],
            OrderedEpisodes(episodes.GetValueOrDefault(copy.Series.Id))
                .Where(episode => episode.SeasonNumber == seasonNumber && episode.HasFile)
                .Select(episode => episode.EpisodeFileId)
                .ToList()))
            .ToList();

    private static List<ArrAction> SeriesActions(
        ArrMatch match,
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> episodes)
        => match.Series.Select(copy =>
        {
            var withFiles = OrderedEpisodes(episodes.GetValueOrDefault(copy.Series.Id))
                .Where(episode => episode.HasFile)
                .ToList();
            return (ArrAction)new DeleteSeasonsAction(
                copy.Instance,
                copy.Series.Id,
                withFiles.Select(episode => episode.SeasonNumber).Distinct().ToList(),
                withFiles.Select(episode => episode.EpisodeFileId).ToList());
        }).ToList();

    private static List<ArrAction> EpisodeRangeActions(
        ArrMatch match,
        int trailingEnd,
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> episodes)
        => match.Series.Select(copy => (ArrAction)new DeleteSeasonsAction(
            copy.Instance,
            copy.Series.Id,
            [],
            OrderedEpisodes(episodes.GetValueOrDefault(copy.Series.Id))

                // The trailing index counts aired-order episodes with specials excluded,
                // matching the Jellyfin snapshot; Sonarr's list includes season 0, so
                // dropping it here keeps the two orderings aligned (issue #2).
                .Where(episode => episode.SeasonNumber > 0)
                .Take(trailingEnd)
                .Where(episode => episode.HasFile)
                .Select(episode => episode.EpisodeFileId)
                .ToList()))
            .ToList();

    private static IOrderedEnumerable<SonarrEpisode> OrderedEpisodes(
        IReadOnlyList<SonarrEpisode>? episodes)
        => (episodes ?? []).OrderBy(episode => episode.SeasonNumber).ThenBy(episode => episode.EpisodeNumber);

    private List<ViewerPosition> Viewers(SeriesSnapshot show)
    {
        var furthest = new Dictionary<string, int>();
        var latest = new Dictionary<string, DateTimeOffset>();
        for (var i = 0; i < show.Episodes.Count; i++)
        {
            foreach (var watch in show.Episodes[i].Watches)
            {
                if (!watch.Played && watch.PositionFraction is not > 0)
                {
                    continue;
                }

                furthest[watch.UserId] = i;
                if (watch.LastPlayed is { } played
                    && (!latest.TryGetValue(watch.UserId, out var seen) || played > seen))
                {
                    latest[watch.UserId] = played;
                }
            }
        }

        return furthest
            .Select(kv => new ViewerPosition(
                kv.Value,
                latest.TryGetValue(kv.Key, out var last)
                    && (_asOf - last).TotalDays <= _options.SeriesStaleDays))
            .ToList();
    }

    private double Frecency(DateTimeOffset? lastPlayed)
        => Evidence.Frecency(lastPlayed is { } played ? _asOf - played : null, _options.FrecencyHalfLifeDays);

    private AudienceRollup Audience(
        IReadOnlyList<UserWatch> watches,
        int staleDays,
        double historyDepth,
        IReadOnlyDictionary<string, double> finishRates)
    {
        var starters = new HashSet<string>();
        var abandoners = new HashSet<string>();
        DateTimeOffset? last = null;
        double abandonWeight = 0;
        var depths = new List<double>();
        foreach (var watch in watches)
        {
            if (!watch.Played && watch.PositionFraction is not > 0)
            {
                continue;
            }

            starters.Add(watch.UserId);
            if (watch.LastPlayed is { } played && (last is null || played > last))
            {
                last = played;
            }

            if (!watch.Played && watch.LastPlayed is { } lp && (_asOf - lp).TotalDays > staleDays)
            {
                abandoners.Add(watch.UserId);

                // Symmetric critic weight: an out-of-character bail is the information
                // (issue #4). A reliable finisher abandoning counts double a sampler.
                var critic = finishRates.GetValueOrDefault(watch.UserId, 0.5) * 2;
                abandonWeight += Frecency(lp) * critic;
                if (watch.PositionFraction is { } fraction)
                {
                    depths.Add(fraction);
                }
            }
        }

        depths.Sort();
        return new AudienceRollup(
            starters.Count,
            abandoners.Count,
            last,
            Math.Clamp(abandonWeight, 0, 1) * historyDepth,
            depths.Count > 0 ? (1 - depths[depths.Count / 2]) * historyDepth : null);
    }

    private sealed record AudienceRollup(
        int Starters,
        int Abandoners,
        DateTimeOffset? LastPlayed,
        double AbandonmentSignal,
        double? DropoffSignal)
    {
        public ExplanationFacts Facts(DateTimeOffset asOf)
            => new(Abandoners, Starters, LastPlayed is { } last ? asOf - last : null);
    }
}
