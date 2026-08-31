using System.Net;
using System.Net.Http;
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
    public async Task Non_2xx_responses_throw_instead_of_returning_empty()
    {
        // An Authentik 302 on a public hostname must fail loudly, not read as
        // "this instance has no media" (issue #9).
        var handler = new StubHandler(string.Empty, HttpStatusCode.Found);
        var client = new ArrClient(new HttpClient(handler), Instance);
        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetMoviesAsync(CancellationToken.None));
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
}
