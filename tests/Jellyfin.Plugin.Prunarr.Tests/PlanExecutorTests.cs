using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Prunarr.Arr;
using Jellyfin.Plugin.Prunarr.Executor;
using Xunit;

namespace Jellyfin.Plugin.Prunarr.Tests;

public class PlanExecutorTests
{
    [Fact]
    public async Task Independent_actions_execute_concurrently_and_succeed()
    {
        var handler = new ConcurrentSuccessHandler();
        var audit = new RecordingAuditSink();
        var executor = CreateExecutor(handler, audit);
        ArrAction[] actions =
        [
            new DeleteMovieAction(CreateInstance("one"), 1, 11),
            new DeleteMovieAction(CreateInstance("two"), 2, 22),
        ];

        var results = await executor.ExecuteAsync(actions, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(2));

        Assert.All(results, result => Assert.IsType<Succeeded>(result.Result));
        Assert.Equal(2, handler.ConcurrentGets);
        Assert.Equal(2, audit.Entries.Count);
    }

    [Fact]
    public async Task Failed_attempt_retries_after_two_seconds_then_succeeds()
    {
        var deleteCount = 0;
        var handler = new DelegateHandler(request =>
        {
            if (request.Method == HttpMethod.Delete && ++deleteCount == 1)
            {
                return Response(HttpStatusCode.BadGateway);
            }

            return SuccessResponse(request);
        });
        var audit = new RecordingAuditSink();
        var delays = new List<TimeSpan>();
        var executor = CreateExecutor(handler, audit, (delay, _) =>
        {
            delays.Add(delay);
            return Task.CompletedTask;
        });

        var results = await executor.ExecuteAsync(
            [new DeleteMovieAction(CreateInstance("radarr"), 1, 11)],
            CancellationToken.None);

        Assert.IsType<Succeeded>(Assert.Single(results).Result);
        Assert.Equal([TimeSpan.FromSeconds(2)], delays);
        Assert.Equal([1, 2], audit.Entries.Select(entry => entry.Attempt));
        Assert.Equal(["RetryingPartiallyApplied", "Succeeded"], audit.Entries.Select(entry => entry.Outcome));
    }

    [Fact]
    public async Task Retry_exhaustion_reports_failure_and_keeps_other_actions_running()
    {
        var handler = new DelegateHandler(request => request.Method == HttpMethod.Get
            ? Response(HttpStatusCode.BadGateway)
            : SuccessResponse(request));
        var audit = new RecordingAuditSink();
        var delays = new List<TimeSpan>();
        var executor = CreateExecutor(handler, audit, (delay, _) =>
        {
            delays.Add(delay);
            return Task.CompletedTask;
        });

        var results = await executor.ExecuteAsync(
            [new DeleteMovieAction(CreateInstance("radarr"), 1, 11)],
            CancellationToken.None);

        var failure = Assert.IsType<Failed>(Assert.Single(results).Result);
        Assert.Equal(3, failure.Attempts);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8)], delays);
        Assert.Equal(3, audit.Entries.Count);
        Assert.Equal("Failed", audit.Entries[^1].Outcome);
    }

    [Fact]
    public async Task Delete_exhaustion_reports_the_safe_partial_state()
    {
        var handler = new DelegateHandler(request => request.Method == HttpMethod.Delete
            ? Response(HttpStatusCode.BadGateway)
            : SuccessResponse(request));
        var audit = new RecordingAuditSink();
        var executor = CreateExecutor(handler, audit);

        var results = await executor.ExecuteAsync(
            [new DeleteMovieAction(CreateInstance("radarr"), 1, 11)],
            CancellationToken.None);

        var partial = Assert.IsType<PartiallyApplied>(Assert.Single(results).Result);
        Assert.Equal(3, partial.Attempts);
        Assert.Equal(3, audit.Entries.Count);
        Assert.All(audit.Entries, entry => Assert.Equal(502, entry.ResponseStatus));
        Assert.Equal("PartiallyApplied", audit.Entries[^1].Outcome);
    }

    private static PlanExecutor CreateExecutor(
        HttpMessageHandler handler,
        IAuditSink audit,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
        => new(
            instance => new ArrClient(new HttpClient(handler), instance),
            delay ?? ((_, _) => Task.CompletedTask),
            audit);

    private static ArrInstance CreateInstance(string name)
        => new()
        {
            Kind = ArrKind.Radarr,
            Name = name,
            BaseUrl = "http://arr.local",
            ApiKey = "key",
        };

    private static HttpResponseMessage SuccessResponse(HttpRequestMessage request)
        => request.Method == HttpMethod.Get
            ? Response(HttpStatusCode.OK, "{\"id\":1,\"monitored\":true,\"title\":\"Kept\"}")
            : Response(HttpStatusCode.Accepted);

    private static HttpResponseMessage Response(HttpStatusCode status, string body = "")
        => new(status)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private sealed class ConcurrentSuccessHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource _bothGetsStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _getCount;

        public int ConcurrentGets => _getCount;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                if (Interlocked.Increment(ref _getCount) == 2)
                {
                    _bothGetsStarted.SetResult();
                }

                await _bothGetsStarted.Task.WaitAsync(cancellationToken);
            }

            return SuccessResponse(request);
        }
    }

    private sealed class RecordingAuditSink : IAuditSink
    {
        private readonly ConcurrentQueue<AuditEntry> _entries = new();

        public IReadOnlyList<AuditEntry> Entries => _entries.ToArray();

        public void Append(AuditEntry entry)
        {
            _entries.Enqueue(entry);
        }
    }
}
