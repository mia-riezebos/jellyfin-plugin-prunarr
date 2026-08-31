using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Prunarr.Arr;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class ArrClientTests
{
    private static readonly ArrInstance Instance = new()
    {
        Kind = ArrKind.Sonarr,
        Name = "sonarr",
        BaseUrl = "http://sonarr.media.svc.cluster.local:8989",
        ApiKey = "test-key",
    };

    [Fact]
    public async Task Requests_carry_the_api_key_and_hit_api_v3()
    {
        var handler = new StubHandler("[]");
        var client = new ArrClient(new HttpClient(handler), Instance);
        await client.GetSeriesAsync(CancellationToken.None);
        Assert.Equal("http://sonarr.media.svc.cluster.local:8989/api/v3/series", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("test-key", string.Join(string.Empty, handler.LastRequest.Headers.GetValues("X-Api-Key")));
    }

    [Fact]
    public async Task Series_payload_parses_the_fields_scans_need()
    {
        // Shape captured from live Sonarr 4.0 (issue #9): per-season sizeOnDisk is free.
        var handler = new StubHandler("""
            [{"id":5,"tvdbId":433631,"monitored":true,"status":"continuing",
              "statistics":{"sizeOnDisk":22383597125,"episodeFileCount":6},
              "seasons":[{"seasonNumber":1,"monitored":true,"statistics":{"sizeOnDisk":21000000000,"episodeFileCount":6}}]}]
            """);
        var client = new ArrClient(new HttpClient(handler), Instance);
        var series = await client.GetSeriesAsync(CancellationToken.None);
        var show = Assert.Single(series);
        Assert.Equal(433631, show.TvdbId);
        Assert.Equal("continuing", show.Status);
        Assert.Equal(21000000000, Assert.Single(show.Seasons).Statistics!.SizeOnDisk);
    }

    [Fact]
    public async Task Movie_payload_parses_the_file_id_that_deletion_will_target()
    {
        var handler = new StubHandler("""
            [{"id":550,"tmdbId":950387,"imdbId":"tt3566834","monitored":false,"hasFile":true,
              "sizeOnDisk":19954023246,"movieFile":{"id":808,"size":19954023246}}]
            """);
        var client = new ArrClient(new HttpClient(handler), Instance);
        var movies = await client.GetMoviesAsync(CancellationToken.None);
        Assert.Equal(808, Assert.Single(movies).MovieFile!.Id);
    }

    [Fact]
    public async Task Episode_payload_parses_the_file_mapping_fields()
    {
        var handler = new StubHandler(
            "[{\"id\":31,\"seriesId\":7,\"seasonNumber\":2,\"episodeNumber\":3,\"hasFile\":true,\"episodeFileId\":303}]");
        var client = new ArrClient(new HttpClient(handler), Instance);

        var episode = Assert.Single(await client.GetEpisodesAsync(7, CancellationToken.None));

        Assert.Equal("http://sonarr.media.svc.cluster.local:8989/api/v3/episode?seriesId=7", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal(new SonarrEpisode
        {
            Id = 31,
            SeriesId = 7,
            SeasonNumber = 2,
            EpisodeNumber = 3,
            HasFile = true,
            EpisodeFileId = 303,
        }, episode);
    }

    [Fact]
    public async Task Non_2xx_responses_throw_instead_of_returning_empty()
    {
        // An Authentik 302 on a public hostname must fail loudly, not read as
        // "this instance has no media" (issue #9).
        var handler = new StubHandler(string.Empty, HttpStatusCode.Found);
        var client = new ArrClient(new HttpClient(handler), Instance);
        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetMoviesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Unmonitor_movie_puts_the_full_modified_document()
    {
        var handler = new RecordingHandler([
            ("{\"id\":5,\"monitored\":true,\"title\":\"Kept\",\"extra\":{\"value\":9}}", HttpStatusCode.OK),
            (string.Empty, HttpStatusCode.Accepted),
        ]);
        var client = new ArrClient(new HttpClient(handler), Instance);

        await client.UnmonitorMovieAsync(5, CancellationToken.None);

        Assert.Equal([HttpMethod.Get, HttpMethod.Put], handler.Requests.Select(request => request.Method));
        Assert.All(handler.Requests, request => Assert.Equal(
            "http://sonarr.media.svc.cluster.local:8989/api/v3/movie/5",
            request.Url));
        var body = JsonNode.Parse(handler.Requests[1].Body!);
        Assert.False(body!["monitored"]!.GetValue<bool>());
        Assert.Equal("Kept", body["title"]!.GetValue<string>());
        Assert.Equal(9, body["extra"]!["value"]!.GetValue<int>());
    }

    [Fact]
    public async Task Unmonitor_seasons_changes_only_the_selected_seasons()
    {
        var handler = new RecordingHandler([
            ("{\"id\":7,\"monitored\":true,\"title\":\"Kept\",\"seasons\":[{\"seasonNumber\":1,\"monitored\":true},{\"seasonNumber\":2,\"monitored\":true},{\"seasonNumber\":3,\"monitored\":false}]}", HttpStatusCode.OK),
            (string.Empty, HttpStatusCode.Accepted),
        ]);
        var client = new ArrClient(new HttpClient(handler), Instance);

        await client.UnmonitorSeasonsAsync(7, [2, 3], CancellationToken.None);

        Assert.Equal([HttpMethod.Get, HttpMethod.Put], handler.Requests.Select(request => request.Method));
        Assert.Equal("http://sonarr.media.svc.cluster.local:8989/api/v3/series/7", handler.Requests[1].Url);
        var body = JsonNode.Parse(handler.Requests[1].Body!);
        Assert.True(body!["monitored"]!.GetValue<bool>());
        Assert.True(body["seasons"]![0]!["monitored"]!.GetValue<bool>());
        Assert.False(body["seasons"]![1]!["monitored"]!.GetValue<bool>());
        Assert.False(body["seasons"]![2]!["monitored"]!.GetValue<bool>());
        Assert.Equal("Kept", body["title"]!.GetValue<string>());
    }

    [Fact]
    public async Task Delete_movie_file_sends_delete_and_accepts_any_2xx()
    {
        var handler = new RecordingHandler([(string.Empty, HttpStatusCode.Accepted)]);
        var client = new ArrClient(new HttpClient(handler), Instance);

        var status = await client.DeleteMovieFileAsync(808, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Accepted, status);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("http://sonarr.media.svc.cluster.local:8989/api/v3/moviefile/808", request.Url);
        Assert.Null(request.Body);
    }

    [Fact]
    public async Task Delete_episode_files_sends_the_bulk_body()
    {
        var handler = new RecordingHandler([(string.Empty, HttpStatusCode.Accepted)]);
        var client = new ArrClient(new HttpClient(handler), Instance);

        await client.DeleteEpisodeFilesAsync([11, 12], CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("http://sonarr.media.svc.cluster.local:8989/api/v3/episodefile/bulk", request.Url);
        Assert.Equal("{\"episodeFileIds\":[11,12]}", request.Body);
    }

    [Fact]
    public async Task Delete_episode_files_skips_an_empty_batch()
    {
        var handler = new RecordingHandler([]);
        var client = new ArrClient(new HttpClient(handler), Instance);

        var status = await client.DeleteEpisodeFilesAsync([], CancellationToken.None);

        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Empty(handler.Requests);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly string _body;
        private readonly HttpStatusCode _status;

        public StubHandler(string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _body = body;
            _status = status;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            var response = new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, System.Text.Encoding.UTF8, "application/json"),
            };
            return Task.FromResult(response);
        }
    }

    private sealed class RecordingHandler(IReadOnlyList<(string Body, HttpStatusCode Status)> responses)
        : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.ToString(), body));
            var response = responses[Requests.Count - 1];
            return new HttpResponseMessage(response.Status)
            {
                Content = new StringContent(response.Body, System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}
