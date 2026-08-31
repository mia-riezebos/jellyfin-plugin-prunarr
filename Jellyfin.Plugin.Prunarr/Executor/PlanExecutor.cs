using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Prunarr.Arr;

namespace Jellyfin.Plugin.Prunarr.Executor;

/// <summary>Executes independent actions concurrently with retries for each action.</summary>
public sealed class PlanExecutor
{
    private const int MaximumAttempts = 3;

    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8)];

    private readonly Func<ArrInstance, ArrClient> _clientFactory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly IAuditSink _auditSink;

    /// <summary>Initializes a new instance of the <see cref="PlanExecutor"/> class.</summary>
    /// <param name="clientFactory">Creates a client for an action instance.</param>
    /// <param name="delay">Waits between attempts.</param>
    /// <param name="auditSink">Receives one entry per attempt.</param>
    public PlanExecutor(
        Func<ArrInstance, ArrClient> clientFactory,
        Func<TimeSpan, CancellationToken, Task> delay,
        IAuditSink auditSink)
    {
        _clientFactory = clientFactory;
        _delay = delay;
        _auditSink = auditSink;
    }

    /// <summary>Executes all actions concurrently while preserving each action's call order.</summary>
    /// <param name="actions">The actions to execute.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One result for each action, in input order.</returns>
    public async Task<IReadOnlyList<ActionExecution>> ExecuteAsync(
        IReadOnlyList<ArrAction> actions,
        CancellationToken ct)
    {
        var executions = actions.Select(action => ExecuteActionAsync(action, ct));
        return await Task.WhenAll(executions).ConfigureAwait(false);
    }

    private async Task<ActionExecution> ExecuteActionAsync(ArrAction action, CancellationToken ct)
    {
        var client = _clientFactory(action.Instance);
        var calls = PlanRenderer.Render(action);
        var terminalCall = calls[1];
        var partiallyApplied = false;
        string? finalError = null;

        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            try
            {
                terminalCall = calls[1];
                var status = await UnmonitorAsync(client, action, ct).ConfigureAwait(false);
                partiallyApplied = true;
                if (HasDeleteCall(action))
                {
                    terminalCall = calls[2];
                    status = await DeleteAsync(client, action, ct).ConfigureAwait(false);
                }

                _auditSink.Append(CreateAuditEntry(action, terminalCall, (int)status, null, attempt, "Succeeded"));
                return new(action, new Succeeded());
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                finalError = ex.Message;
                var finalAttempt = attempt == MaximumAttempts;
                var outcome = finalAttempt
                    ? partiallyApplied ? "PartiallyApplied" : "Failed"
                    : partiallyApplied ? "RetryingPartiallyApplied" : "Retrying";
                _auditSink.Append(CreateAuditEntry(
                    action,
                    terminalCall,
                    ex is HttpRequestException { StatusCode: not null } requestError
                        ? (int)requestError.StatusCode.Value
                        : null,
                    ex.Message,
                    attempt,
                    outcome));

                if (!finalAttempt)
                {
                    await _delay(RetryDelays[attempt - 1], ct).ConfigureAwait(false);
                }
            }
        }

        var result = partiallyApplied
            ? (ActionResult)new PartiallyApplied(finalError!, MaximumAttempts)
            : new Failed(finalError!, MaximumAttempts);
        return new(action, result);
    }

    private static Task<System.Net.HttpStatusCode> UnmonitorAsync(
        ArrClient client,
        ArrAction action,
        CancellationToken ct)
        => action switch
        {
            DeleteMovieAction movie => client.UnmonitorMovieAsync(movie.MovieId, ct),
            DeleteSeasonsAction seasons => client.UnmonitorSeasonsAsync(
                seasons.SeriesId,
                seasons.SeasonNumbers,
                ct),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    private static bool HasDeleteCall(ArrAction action)
        => action is DeleteMovieAction
            || action is DeleteSeasonsAction { EpisodeFileIds.Count: > 0 };

    private static Task<System.Net.HttpStatusCode> DeleteAsync(
        ArrClient client,
        ArrAction action,
        CancellationToken ct)
        => action switch
        {
            DeleteMovieAction movie => client.DeleteMovieFileAsync(movie.MovieFileId, ct),
            DeleteSeasonsAction seasons => client.DeleteEpisodeFilesAsync(seasons.EpisodeFileIds, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    private static AuditEntry CreateAuditEntry(
        ArrAction action,
        RenderedCall call,
        int? status,
        string? error,
        int attempt,
        string outcome)
        => new(DateTimeOffset.UtcNow, action.Instance.Name, call, status, error, attempt, outcome);
}
