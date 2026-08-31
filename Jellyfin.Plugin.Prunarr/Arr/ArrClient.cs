using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>
/// HTTP client for one *arr instance. Every call is verified against live
/// Radarr 6.1 and Sonarr 4.0 instances.
/// </summary>
public class ArrClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly ArrInstance _instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArrClient"/> class.
    /// </summary>
    /// <param name="http">The HTTP client to issue requests with.</param>
    /// <param name="instance">The instance to talk to.</param>
    public ArrClient(HttpClient http, ArrInstance instance)
    {
        _http = http;
        _instance = instance;
    }

    /// <summary>Gets the instance this client talks to.</summary>
    public ArrInstance Instance => _instance;

    /// <summary>Lists all movies. Radarr only.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every movie record on the instance.</returns>
    public Task<IReadOnlyList<RadarrMovie>> GetMoviesAsync(CancellationToken ct)
        => GetAsync<RadarrMovie>("movie", ct);

    /// <summary>Lists all series. Sonarr only.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every series record on the instance.</returns>
    public Task<IReadOnlyList<SonarrSeries>> GetSeriesAsync(CancellationToken ct)
        => GetAsync<SonarrSeries>("series", ct);

    /// <summary>Lists the episode files of one series. Sonarr only.</summary>
    /// <param name="seriesId">The Sonarr series id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The series' episode files.</returns>
    public Task<IReadOnlyList<SonarrEpisodeFile>> GetEpisodeFilesAsync(int seriesId, CancellationToken ct)
        => GetAsync<SonarrEpisodeFile>($"episodefile?seriesId={seriesId}", ct);

    /// <summary>Lists the episodes of one series. Sonarr only.</summary>
    /// <param name="seriesId">The Sonarr series id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The series episodes.</returns>
    public Task<IReadOnlyList<SonarrEpisode>> GetEpisodesAsync(int seriesId, CancellationToken ct)
        => GetAsync<SonarrEpisode>($"episode?seriesId={seriesId}", ct);

    /// <summary>Unmonitors one movie while preserving its full Radarr document.</summary>
    /// <param name="movieId">The Radarr movie id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status returned by Radarr.</returns>
    public async Task<HttpStatusCode> UnmonitorMovieAsync(int movieId, CancellationToken ct)
    {
        var path = $"movie/{movieId}";
        var movie = await GetDocumentAsync(path, ct).ConfigureAwait(false);
        movie["monitored"] = false;
        return await SendJsonAsync(HttpMethod.Put, path, movie, ct).ConfigureAwait(false);
    }

    /// <summary>Unmonitors selected seasons while preserving the full Sonarr document.</summary>
    /// <param name="seriesId">The Sonarr series id.</param>
    /// <param name="seasonNumbers">The season numbers to unmonitor.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status returned by Sonarr.</returns>
    public async Task<HttpStatusCode> UnmonitorSeasonsAsync(
        int seriesId,
        IReadOnlyCollection<int> seasonNumbers,
        CancellationToken ct)
    {
        var path = $"series/{seriesId}";
        var series = await GetDocumentAsync(path, ct).ConfigureAwait(false);
        var selectedSeasons = new HashSet<int>(seasonNumbers);

        foreach (var season in series["seasons"]?.AsArray() ?? [])
        {
            if (season is not null
                && selectedSeasons.Contains(season["seasonNumber"]?.GetValue<int>() ?? -1))
            {
                season["monitored"] = false;
            }
        }

        return await SendJsonAsync(HttpMethod.Put, path, series, ct).ConfigureAwait(false);
    }

    /// <summary>Deletes one Radarr movie file.</summary>
    /// <param name="movieFileId">The Radarr movie file id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status returned by Radarr.</returns>
    public Task<HttpStatusCode> DeleteMovieFileAsync(int movieFileId, CancellationToken ct)
        => SendAsync(HttpMethod.Delete, $"moviefile/{movieFileId}", null, ct);

    /// <summary>Deletes a batch of Sonarr episode files.</summary>
    /// <param name="episodeFileIds">The Sonarr episode file ids.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status returned by Sonarr, or no content when the batch is empty.</returns>
    public Task<HttpStatusCode> DeleteEpisodeFilesAsync(
        IReadOnlyCollection<int> episodeFileIds,
        CancellationToken ct)
    {
        if (episodeFileIds.Count == 0)
        {
            return Task.FromResult(HttpStatusCode.NoContent);
        }

        return SendJsonAsync(
            HttpMethod.Delete,
            "episodefile/bulk",
            new { episodeFileIds },
            ct);
    }

    internal static string BuildApiUrl(ArrInstance instance, string path)
        => new Uri(new Uri(instance.BaseUrl.TrimEnd('/') + "/"), "api/v3/" + path).ToString();

    private async Task<IReadOnlyList<T>> GetAsync<T>(string path, CancellationToken ct)
    {
        var url = BuildApiUrl(_instance, path);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Api-Key", _instance.ApiKey);
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);

        // Success is any 2xx: the live instances answer writes with 202, and an
        // executor checking for exactly 200 reads every success as failure (issue #9).
        response.EnsureSuccessStatusCode();
        var items = await response.Content.ReadFromJsonAsync<List<T>>(Json, ct).ConfigureAwait(false);
        return items ?? [];
    }

    private async Task<JsonNode> GetDocumentAsync(string path, CancellationToken ct)
    {
        using var request = CreateRequest(HttpMethod.Get, path);
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonNode>(Json, ct).ConfigureAwait(false)
            ?? throw new JsonException("The response did not contain a JSON document.");
    }

    private Task<HttpStatusCode> SendJsonAsync<T>(HttpMethod method, string path, T body, CancellationToken ct)
        => SendAsync(method, path, JsonContent.Create(body, options: Json), ct);

    private async Task<HttpStatusCode> SendAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        CancellationToken ct)
    {
        using var request = CreateRequest(method, path);
        request.Content = content;
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return response.StatusCode;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, BuildApiUrl(_instance, path));
        request.Headers.Add("X-Api-Key", _instance.ApiKey);
        return request;
    }
}
