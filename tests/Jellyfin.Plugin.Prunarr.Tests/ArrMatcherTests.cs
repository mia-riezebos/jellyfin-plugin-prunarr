using Jellyfin.Plugin.Prunarr.Arr;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ArrMatcherTests
{
    private static readonly ArrInstance Radarr = new() { Kind = ArrKind.Radarr, Name = "radarr" };
    private static readonly ArrInstance Radarr4K = new() { Kind = ArrKind.Radarr, Name = "radarr-4k" };
    private static readonly ArrInstance Sonarr = new() { Kind = ArrKind.Sonarr, Name = "sonarr" };

    [Fact]
    public void Movie_matches_by_tmdb_id()
    {
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie { Id = 5, TmdbId = 950387, HasFile = true }]);
        var match = matcher.MatchMovie(tmdbId: 950387, imdbId: null);
        Assert.False(match.Unmanaged);
        Assert.Equal(5, Assert.Single(match.Movies).Movie.Id);
    }

    [Fact]
    public void Movie_falls_back_to_imdb_when_tmdb_is_absent()
    {
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie { Id = 5, TmdbId = 950387, ImdbId = "tt3566834", HasFile = true }]);
        var match = matcher.MatchMovie(tmdbId: null, imdbId: "tt3566834");
        Assert.False(match.Unmanaged);
    }

    [Fact]
    public void Tmdb_wins_over_imdb_so_one_instance_cannot_double_match()
    {
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie { Id = 5, TmdbId = 950387, ImdbId = "tt3566834", HasFile = true }]);
        var match = matcher.MatchMovie(tmdbId: 950387, imdbId: "tt3566834");
        Assert.Single(match.Movies);
    }

    [Fact]
    public void A_title_in_two_instances_returns_both_copies()
    {
        // radarr + radarr-4k: one candidate, per-copy ticks inside the row (issue #2).
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie { Id = 5, TmdbId = 438631, HasFile = true }]);
        matcher.AddMovies(Radarr4K, [new RadarrMovie { Id = 9, TmdbId = 438631, HasFile = true }]);
        var match = matcher.MatchMovie(438631, null);
        Assert.Equal(2, match.Movies.Count);
    }

    [Fact]
    public void Movies_without_files_never_match()
    {
        // Radarr keeps records for missing movies; there is nothing to prune there.
        var matcher = new ArrMatcher();
        matcher.AddMovies(Radarr, [new RadarrMovie { Id = 5, TmdbId = 1, HasFile = false }]);
        Assert.True(matcher.MatchMovie(1, null).Unmanaged);
    }

    [Fact]
    public void Unknown_title_is_unmanaged_not_an_error()
    {
        // Unmanaged is a first-class bucket, never a silent omission (issue #7).
        var matcher = new ArrMatcher();
        Assert.True(matcher.MatchMovie(42, "tt0000001").Unmanaged);
        Assert.True(matcher.MatchSeries(42).Unmanaged);
        Assert.True(matcher.MatchMovie(null, null).Unmanaged);
    }

    [Fact]
    public void Series_matches_by_tvdb_id()
    {
        var matcher = new ArrMatcher();
        matcher.AddSeries(Sonarr, [new SonarrSeries { Id = 5, TvdbId = 433631, Status = "continuing" }]);
        var match = matcher.MatchSeries(433631);
        Assert.Equal(5, Assert.Single(match.Series).Series.Id);
    }
}
