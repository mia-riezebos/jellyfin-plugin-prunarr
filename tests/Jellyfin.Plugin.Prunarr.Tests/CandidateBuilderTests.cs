using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Pipeline;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class CandidateBuilderTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 8, 14, 0, 0, 0, TimeSpan.Zero);
    private static readonly ArrInstance Radarr = new() { Kind = ArrKind.Radarr, Name = "radarr" };
    private static readonly ArrInstance Sonarr = new() { Kind = ArrKind.Sonarr, Name = "sonarr" };
    private static readonly Dictionary<(int, int), long> NoSeasonBytes = [];
    private static readonly Dictionary<int, IReadOnlyList<SonarrEpisode>> NoEpisodes = [];

    private static CandidateBuilder Builder(ArrMatcher matcher)
        => new(new PipelineOptions(), AsOf, matcher);

    private static UserWatch Finished(string user, int daysAgo)
        => new(user, Played: true, PositionFraction: null, AsOf.AddDays(-daysAgo), Favourite: false);

    private static UserWatch Bailed(string user, int daysAgo, double at)
        => new(user, Played: false, PositionFraction: at, AsOf.AddDays(-daysAgo), Favourite: false);

    private static MovieSnapshot Movie(int tmdb, string name, params UserWatch[] watches)
        => new(Guid.NewGuid(), name, tmdb, null, watches);

    [Fact]
    public void Merged_jellyfin_versions_of_one_title_yield_one_candidate()
    {
        // Merge Versions gives two Jellyfin items one tmdbId; candidates key on the
        // *arr record so The Godfather cannot occupy two ranks (issues #2, #21).
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie { Id = 1, TmdbId = 238, HasFile = true, SizeOnDisk = 80 }]);
        var candidates = Builder(matcher).Build(
            [Movie(238, "The Godfather"), Movie(238, "The Godfather")],
            [],
            NoSeasonBytes,
            NoEpisodes);
        Assert.Single(candidates);
    }

    [Fact]
    public void Unmanaged_movies_are_visible_and_scored_but_flagged()
    {
        var candidates = Builder(new ArrMatcher()).Build(
            [Movie(999, "Hand Import", Bailed("mia", 200, 0.2))],
            [],
            NoSeasonBytes,
            NoEpisodes);
        var candidate = Assert.Single(candidates);
        Assert.True(candidate.Unmanaged);
        Assert.Equal(0, candidate.Bytes);
        Assert.Empty(candidate.Actions);
    }

    [Fact]
    public void Movie_actions_cover_every_matched_copy_with_a_file()
    {
        var secondRadarr = new ArrInstance { Kind = ArrKind.Radarr, Name = "radarr-4k" };
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie
        {
            Id = 5,
            TmdbId = 238,
            HasFile = true,
            SizeOnDisk = 80,
            MovieFile = new RadarrMovieFile { Id = 808, Size = 80 },
        }]);
        matcher.AddMovies(secondRadarr, [new RadarrMovie
        {
            Id = 6,
            TmdbId = 238,
            HasFile = true,
            SizeOnDisk = 120,
            MovieFile = new RadarrMovieFile { Id = 909, Size = 120 },
        }]);
        var jellyfinId = Guid.NewGuid();

        var candidate = Assert.Single(Builder(matcher).Build(
            [new MovieSnapshot(jellyfinId, "The Godfather", 238, null, [])],
            [],
            NoSeasonBytes,
            NoEpisodes));

        Assert.Equal($"Movie:{jellyfinId:N}", candidate.Key);
        Assert.Equal(
            [new DeleteMovieAction(Radarr, 5, 808), new DeleteMovieAction(secondRadarr, 6, 909)],
            candidate.Actions);
    }

    [Fact]
    public void Never_started_series_collapses_to_one_series_candidate()
    {
        var matcher = new ArrMatcher();
        matcher.AddSeries(Sonarr, [new SonarrSeries
        {
            Id = 7,
            TvdbId = 100,
            Statistics = new SonarrStatistics { SizeOnDisk = 900 },
        }]);
        var show = new SeriesSnapshot(
            Guid.NewGuid(),
            "Untouched Show",
            100,
            [new(1, []), new(1, []), new(2, [])],
            Favourited: false);
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> episodes = new Dictionary<int, IReadOnlyList<SonarrEpisode>>
        {
            [7] =
            [
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 1, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 11 },
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 21 },
            ],
        };
        var candidates = Builder(matcher).Build([], [show], NoSeasonBytes, episodes);
        var candidate = Assert.Single(candidates);
        Assert.Equal(CandidateKind.Series, candidate.Kind);
        Assert.Equal(900, candidate.Bytes);
        Assert.Equal($"Series:{show.JellyfinId:N}", candidate.Key);
        var action = Assert.IsType<DeleteSeasonsAction>(Assert.Single(candidate.Actions));
        Assert.Equal(Sonarr, action.Instance);
        Assert.Equal(7, action.SeriesId);
        Assert.Equal([1, 2], action.SeasonNumbers);
        Assert.Equal([11, 21], action.EpisodeFileIds);
    }

    [Fact]
    public void Active_viewer_produces_season_candidates_past_the_frontier_with_sonarr_bytes()
    {
        var matcher = new ArrMatcher();
        matcher.AddSeries(Sonarr, [new SonarrSeries { Id = 7, TvdbId = 100 }]);
        var episodes = new List<EpisodeSnapshot>
        {
            new(1, [Bailed("mia", 5, 0.9)]),   // active viewer, frontier in S1
            new(1, []),
            new(2, []),
            new(3, []),
        };
        var show = new SeriesSnapshot(Guid.NewGuid(), "Show", 100, episodes, false);
        var seasonBytes = new Dictionary<(int, int), long> { [(7, 2)] = 40, [(7, 3)] = 50 };
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> sonarrEpisodes = new Dictionary<int, IReadOnlyList<SonarrEpisode>>
        {
            [7] =
            [
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 3, EpisodeNumber = 2, HasFile = true, EpisodeFileId = 32 },
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 2, HasFile = false },
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 21 },
            ],
        };
        var candidates = Builder(matcher).Build([], [show], seasonBytes, sonarrEpisodes);
        var seasons = candidates.Where(c => c.Kind == CandidateKind.Season).ToList();
        Assert.Equal(2, seasons.Count);
        Assert.Contains(seasons, s => s.Title == "Show — S2" && s.Bytes == 40);
        Assert.Contains(seasons, s => s.Title == "Show — S3" && s.Bytes == 50);
        var secondSeason = Assert.Single(seasons, candidate => candidate.Key == $"Season:{show.JellyfinId:N}:2");
        var action = Assert.IsType<DeleteSeasonsAction>(Assert.Single(secondSeason.Actions));
        Assert.Equal(Sonarr, action.Instance);
        Assert.Equal(7, action.SeriesId);
        Assert.Equal([2], action.SeasonNumbers);
        Assert.Equal([21], action.EpisodeFileIds);
    }

    [Fact]
    public void Trailing_range_appears_behind_the_least_advanced_active_viewer()
    {
        var matcher = new ArrMatcher();
        matcher.AddSeries(Sonarr, [new SonarrSeries
        {
            Id = 7,
            TvdbId = 100,
            Statistics = new SonarrStatistics { SizeOnDisk = 400 },
        }]);
        var episodes = new List<EpisodeSnapshot>
        {
            new(1, [Finished("mia", 3)]),
            new(1, [Finished("mia", 2)]),
            new(2, [Finished("mia", 1)]),
            new(2, [Bailed("mia", 1, 0.5)]),
        };
        var show = new SeriesSnapshot(Guid.NewGuid(), "Show", 100, episodes, false);
        IReadOnlyDictionary<int, IReadOnlyList<SonarrEpisode>> sonarrEpisodes = new Dictionary<int, IReadOnlyList<SonarrEpisode>>
        {
            [7] =
            [
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 2, HasFile = true, EpisodeFileId = 24 },
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 1, EpisodeNumber = 2, HasFile = false },
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 23 },
                new SonarrEpisode { SeriesId = 7, SeasonNumber = 1, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 11 },
            ],
        };
        var candidates = Builder(matcher).Build([], [show], NoSeasonBytes, sonarrEpisodes);
        var trailing = Assert.Single(candidates, c => c.Kind == CandidateKind.EpisodeRange);
        Assert.Equal("Show — first 3 episodes", trailing.Title);
        Assert.Equal(300, trailing.Bytes);
        Assert.Equal($"EpisodeRange:{show.JellyfinId:N}:3", trailing.Key);
        var action = Assert.IsType<DeleteSeasonsAction>(Assert.Single(trailing.Actions));
        Assert.Equal(Sonarr, action.Instance);
        Assert.Equal(7, action.SeriesId);
        Assert.Empty(action.SeasonNumbers);
        Assert.Equal([11, 23], action.EpisodeFileIds);
    }

    [Fact]
    public void A_favourite_drags_the_candidate_down_the_ranking()
    {
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [
            new RadarrMovie { Id = 1, TmdbId = 1, HasFile = true, SizeOnDisk = 80 },
            new RadarrMovie { Id = 2, TmdbId = 2, HasFile = true, SizeOnDisk = 80 },
        ]);
        var favourite = new UserWatch("mia", false, null, null, Favourite: true);
        var candidates = Builder(matcher).Build(
            [Movie(1, "Plain"), new(Guid.NewGuid(), "Loved", 2, null, [favourite])],
            [],
            NoSeasonBytes,
            NoEpisodes);
        Assert.Equal("Plain", candidates[0].Title);
        Assert.Equal(0.30, candidates[1].Scored.KeepMultiplier, 3);
    }

    [Fact]
    public void Candidates_come_out_highest_score_first()
    {
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [
            new RadarrMovie { Id = 1, TmdbId = 1, HasFile = true, SizeOnDisk = 10 },
            new RadarrMovie { Id = 2, TmdbId = 2, HasFile = true, SizeOnDisk = 500 },
        ]);
        var candidates = Builder(matcher).Build(
            [Movie(1, "Small"), Movie(2, "Huge")],
            [],
            NoSeasonBytes,
            NoEpisodes);
        Assert.Equal("Huge", candidates[0].Title);
        Assert.True(candidates[0].Scored.Score >= candidates[1].Scored.Score);
    }

    [Fact]
    public void History_depth_damps_never_watched_on_a_young_server()
    {
        // 90 days of history → depth 0.25; never-watched contributes a quarter of
        // its weight instead of condemning two thirds of the library (issue #22).
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [
            new RadarrMovie { Id = 1, TmdbId = 1, HasFile = true, SizeOnDisk = 80 },
            new RadarrMovie { Id = 2, TmdbId = 2, HasFile = true, SizeOnDisk = 80 },
        ]);
        var candidates = Builder(matcher).Build(
            [Movie(1, "Watched Once", Finished("mia", 90)), Movie(2, "Never Watched")],
            [],
            NoSeasonBytes,
            NoEpisodes);
        var never = Assert.Single(candidates, c => c.Title == "Never Watched");
        var neverContribution = Assert.Single(never.Scored.Contributions, c => c.Signal == "never_watched");
        Assert.Equal(10 * (90 / 365.0), neverContribution.Points, 2);
    }

    [Fact]
    public void Trailing_range_actions_never_touch_specials()
    {
        // Sonarr's episode list includes season 0; the trailing index counts
        // specials-excluded aired order, so a special at the front must not
        // consume a slot of the range or be deleted by it.
        var matcher = new ArrMatcher();
        matcher.AddSeries(Sonarr, [new SonarrSeries
        {
            Id = 7,
            TvdbId = 100,
            Statistics = new SonarrStatistics { SizeOnDisk = 400 },
        }]);
        var episodes = new List<EpisodeSnapshot>
        {
            new(1, [Finished("mia", 3)]),
            new(1, [Finished("mia", 2)]),
            new(2, [Finished("mia", 1)]),
            new(2, [Bailed("mia", 1, 0.5)]),
        };
        var show = new SeriesSnapshot(Guid.NewGuid(), "Show", 100, episodes, false);
        var sonarrEpisodes = new Dictionary<int, IReadOnlyList<SonarrEpisode>>
        {
            [7] = new List<SonarrEpisode>
            {
                new() { Id = 90, SeriesId = 7, SeasonNumber = 0, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 900 },
                new() { Id = 1, SeriesId = 7, SeasonNumber = 1, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 101 },
                new() { Id = 2, SeriesId = 7, SeasonNumber = 1, EpisodeNumber = 2, HasFile = true, EpisodeFileId = 102 },
                new() { Id = 3, SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 1, HasFile = true, EpisodeFileId = 201 },
                new() { Id = 4, SeriesId = 7, SeasonNumber = 2, EpisodeNumber = 2, HasFile = true, EpisodeFileId = 202 },
            },
        };
        var candidates = Builder(matcher).Build([], [show], NoSeasonBytes, sonarrEpisodes);
        var trailing = Assert.Single(candidates, c => c.Kind == CandidateKind.EpisodeRange);
        var action = Assert.IsType<DeleteSeasonsAction>(Assert.Single(trailing.Actions));
        Assert.Equal(new[] { 101, 102, 201 }, action.EpisodeFileIds);
    }
}
