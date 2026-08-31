using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.Prunarr.Arr;

/// <summary>
/// Read-only HTTP client for one *arr instance. Every call verified against live
/// Radarr 6.1 / Sonarr 4.0 (issue #9). Writes (unmonitor, delete) land with the
/// executor slice; nothing here can change *arr state.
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

    private async Task<IReadOnlyList<T>> GetAsync<T>(string path, CancellationToken ct)
    {
        var url = new Uri(new Uri(_instance.BaseUrl.TrimEnd('/') + "/"), "api/v3/" + path);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Api-Key", _instance.ApiKey);
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);

        // Success is any 2xx: the live instances answer writes with 202, and an
        // executor checking for exactly 200 reads every success as failure (issue #9).
        response.EnsureSuccessStatusCode();
        var items = await response.Content.ReadFromJsonAsync<List<T>>(Json, ct).ConfigureAwait(false);
        return items ?? [];
    }
}
