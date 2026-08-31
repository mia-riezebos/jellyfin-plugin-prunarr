using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Prunarr.Api;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Scan;
using Jellyfin.Plugin.Prunarr.Shelf;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Activity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Prunarr.Policies;

/// <summary>
/// Runs enabled prune policies on their configured triggers.
/// </summary>
public sealed class PolicyEngine : IHostedService
{
    private static readonly TimeSpan ScanMaximumAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan WebhookTimeout = TimeSpan.FromSeconds(10);

    private readonly IActivityManager _activityManager;
    private readonly Func<long?> _freeSpace;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly KeepGate _keepGate;
    private readonly Dictionary<Guid, DateTimeOffset> _lastFires = [];
    private readonly ILogger<PolicyEngine> _logger;
    private readonly IApplicationPaths _paths;
    private readonly ShelfStore _shelfStore;
    private CancellationTokenSource? _stopping;
    private Task? _worker;

    /// <summary>
    /// Initializes a new instance of the <see cref="PolicyEngine"/> class.
    /// </summary>
    /// <param name="activityManager">The Jellyfin activity manager.</param>
    /// <param name="freeSpace">Reads the available pool space.</param>
    /// <param name="httpClientFactory">The factory for arr and webhook clients.</param>
    /// <param name="libraryManager">The Jellyfin library manager.</param>
    /// <param name="logger">The engine logger.</param>
    /// <param name="paths">The Jellyfin application paths.</param>
    /// <param name="shelfStore">The shared shelf store.</param>
    public PolicyEngine(
        IActivityManager activityManager,
        Func<long?> freeSpace,
        IHttpClientFactory httpClientFactory,
        ILibraryManager libraryManager,
        ILogger<PolicyEngine> logger,
        IApplicationPaths paths,
        ShelfStore shelfStore)
    {
        _activityManager = activityManager;
        _freeSpace = freeSpace;
        _httpClientFactory = httpClientFactory;
        _keepGate = new KeepGate(libraryManager, paths);
        _logger = logger;
        _paths = paths;
        _shelfStore = shelfStore;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _worker = RunAsync(_stopping.Token);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_stopping is null || _worker is null)
        {
            return;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await _worker.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Host shutdown owns this cancellation.
        }

        _stopping.Dispose();
    }

    private static bool IsFresh(ScanResult? scan, DateTimeOffset asOf)
        => scan is not null && asOf - scan.FinishedAt <= ScanMaximumAge;

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            var now = DateTimeOffset.Now;
            var configuration = Plugin.Instance?.Configuration;
            if (configuration is null)
            {
                continue;
            }

            foreach (var policy in configuration.Policies.Where(policy => policy.Enabled).ToList())
            {
                if (!PolicyTriggers.ShouldFire(policy, _lastFires, now, _freeSpace()))
                {
                    continue;
                }

                _lastFires[policy.Id] = now;
                try
                {
                    await RunPolicyAsync(policy, now, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Prunarr policy {PolicyName} failed", policy.Name);
                    await ReportAsync(policy, "failed, see the server log", cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task RunPolicyAsync(
        PrunePolicy policy,
        DateTimeOffset asOf,
        CancellationToken cancellationToken)
    {
        var report = new List<string>();
        var scan = ScanStore.Latest;
        if (IsFresh(scan, asOf))
        {
            Shelve(policy, scan!, asOf, report);
        }
        else
        {
            report.Add(scan is null ? "shelving skipped, no scan" : "shelving skipped, stale scan");
        }

        VoidEditedShelves(policy, report);
        if (!policy.ReportOnly)
        {
            await ExecuteExpiredAsync(policy, scan, asOf, report, cancellationToken).ConfigureAwait(false);
        }

        await ReportAsync(policy, string.Join(", ", report), cancellationToken).ConfigureAwait(false);
    }

    private void Shelve(
        PrunePolicy policy,
        ScanResult scan,
        DateTimeOffset asOf,
        List<string> report)
    {
        var keptIds = scan.Candidates
            .Select(candidate => candidate.JellyfinId)
            .Distinct()
            .Where(itemId => _keepGate.IsKept(itemId, asOf))
            .ToHashSet();
        var shelvedKeys = _shelfStore.List()
            .Select(entry => entry.CandidateKey)
            .ToHashSet(StringComparer.Ordinal);
        var selection = PolicyRun.SelectForShelving(policy, scan.Candidates, keptIds, shelvedKeys, asOf);
        var verb = policy.ReportOnly ? "would shelve" : "shelved";
        report.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"{verb} {selection.Candidates.Count} items, {FormatBytes(selection.PlannedBytes)}, {FormatBytes(selection.ShortfallBytes)} short"));
        if (selection.ShortfallBytes > 0)
        {
            report.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"excluded {selection.ExcludedBelowThreshold} below threshold, {selection.ExcludedKept} kept, {selection.ExcludedUnmanaged} unmanaged, {selection.ExcludedWithoutActions} without actions, {selection.ExcludedTrailingCuts} trailing cuts, {selection.ExcludedAlreadyShelved} already shelved"));
        }

        if (policy.ReportOnly)
        {
            return;
        }

        var configuration = Plugin.Instance!.Configuration;
        var durationOptions = new ShelfDurationOptions(configuration.ShelfMinDays, configuration.ShelfMaxDays);
        var policyId = policy.Id.ToString("D", CultureInfo.InvariantCulture);
        var settingsHash = PolicySettingsHash.Compute(policy);
        foreach (var candidate in selection.Candidates)
        {
            _shelfStore.Shelve(new ShelfEntry(
                candidate.Key,
                candidate.JellyfinId,
                candidate.Title,
                candidate.Bytes,
                candidate.Scored.Score,
                candidate.Scored.Explanation,
                asOf,
                asOf + ShelfDuration.For(candidate.Scored.Score, durationOptions),
                policyId,
                settingsHash));
        }
    }

    private void VoidEditedShelves(PrunePolicy policy, List<string> report)
    {
        var policyId = policy.Id.ToString("D", CultureInfo.InvariantCulture);
        var voided = PolicyRun.FindVoidedEntries(policy, _shelfStore.ListOwnedBy(policyId));
        foreach (var entry in voided)
        {
            _shelfStore.Remove(entry.CandidateKey, "policy-edited");
        }

        if (voided.Count > 0)
        {
            report.Add(string.Create(CultureInfo.InvariantCulture, $"released {voided.Count} policy edited items"));
        }
    }

    private async Task ExecuteExpiredAsync(
        PrunePolicy policy,
        ScanResult? scan,
        DateTimeOffset asOf,
        List<string> report,
        CancellationToken cancellationToken)
    {
        var policyId = policy.Id.ToString("D", CultureInfo.InvariantCulture);
        var settingsHash = PolicySettingsHash.Compute(policy);
        var due = _shelfStore.ListOwnedBy(policyId)
            .Where(entry => entry.ExpiresAt <= asOf)
            .Where(entry => string.Equals(entry.OwnerSettingsHash, settingsHash, StringComparison.Ordinal))
            .ToList();

        // A keep marker removes an item from the shelf the moment it is set. The
        // controller prunes on read, but nobody may have opened the shelf between
        // the keep and this expiry, so the last line of defence sits here.
        var expired = new List<ShelfEntry>();
        foreach (var entry in due)
        {
            if (_keepGate.IsKept(entry.JellyfinId, asOf))
            {
                _shelfStore.Remove(entry.CandidateKey, "kept");
            }
            else
            {
                expired.Add(entry);
            }
        }

        if (expired.Count == 0)
        {
            return;
        }

        if (!await ArrInstancesHealthyAsync(cancellationToken).ConfigureAwait(false))
        {
            report.Add("execution skipped, an enabled arr instance did not answer");
            return;
        }

        if (!IsFresh(scan, asOf))
        {
            report.Add(scan is null ? "execution skipped, no scan" : "execution skipped, stale scan");
            return;
        }

        var candidates = scan!.Candidates.ToDictionary(candidate => candidate.Key, StringComparer.Ordinal);
        var executable = new List<(ShelfEntry Entry, Pipeline.Candidate Candidate)>();
        var gone = 0;
        foreach (var entry in expired)
        {
            if (!candidates.TryGetValue(entry.CandidateKey, out var candidate))
            {
                _shelfStore.Remove(entry.CandidateKey, "gone");
                gone++;
                continue;
            }

            if (candidate.Actions.Count > 0)
            {
                executable.Add((entry, candidate));
            }
        }

        var directory = Path.Combine(_paths.DataPath, "prunarr");
        Directory.CreateDirectory(directory);
        var httpClient = _httpClientFactory.CreateClient(nameof(PolicyEngine));
        var executor = new PlanExecutor(
            instance => new ArrClient(httpClient, instance),
            Task.Delay,
            new FileAuditSink(Path.Combine(directory, "audit.jsonl")));
        var executed = 0;
        foreach (var item in executable)
        {
            var results = await executor.ExecuteAsync(item.Candidate.Actions, cancellationToken).ConfigureAwait(false);
            if (results.All(result => result.Result is Succeeded))
            {
                _shelfStore.Remove(item.Entry.CandidateKey, "executed");
                executed++;
            }
        }

        report.Add(string.Create(CultureInfo.InvariantCulture, $"executed {executed} items"));
        if (gone > 0)
        {
            report.Add(string.Create(CultureInfo.InvariantCulture, $"released {gone} gone items"));
        }
    }

    private async Task<bool> ArrInstancesHealthyAsync(CancellationToken cancellationToken)
    {
        var httpClient = _httpClientFactory.CreateClient(string.Concat(nameof(PolicyEngine), "Health"));
        foreach (var instance in Plugin.Instance!.Configuration.ArrInstances.Where(instance => instance.Enabled))
        {
            try
            {
                var client = new ArrClient(httpClient, instance);
                if (instance.Kind == ArrKind.Radarr)
                {
                    await client.GetMoviesAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await client.GetSeriesAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Prunarr health gate failed for {InstanceName}", instance.Name);
                return false;
            }
        }

        return true;
    }

    private async Task ReportAsync(
        PrunePolicy policy,
        string details,
        CancellationToken cancellationToken)
    {
        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"Prunarr policy '{policy.Name}': {details}");
        try
        {
            await _activityManager.CreateAsync(new ActivityLog(summary, "PrunarrPolicy", Guid.Empty))
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Prunarr could not write the policy activity report");
        }

        var webhookUrl = Plugin.Instance!.Configuration.WebhookUrl;
        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(WebhookTimeout);
            var httpClient = _httpClientFactory.CreateClient(string.Concat(nameof(PolicyEngine), "Webhook"));
            using var response = await httpClient.PostAsJsonAsync(
                webhookUrl,
                new { Summary = summary },
                timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Prunarr could not post the policy webhook report");
        }
    }

    private static string FormatBytes(long bytes)
        => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024d * 1024 * 1024):0.##} GB");
}
