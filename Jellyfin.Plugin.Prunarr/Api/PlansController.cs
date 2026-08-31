using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Planning;
using Jellyfin.Plugin.Prunarr.Scan;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>Builds, reads and executes short lived reclaim plans.</summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("Prunarr/Plans")]
[Produces("application/json")]
public class PlansController : ControllerBase
{
    private static readonly ConcurrentDictionary<Guid, ReclaimPlan> PlanStore = new();

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IApplicationPaths _paths;
    private readonly KeepGate _keepGate;

    /// <summary>Initializes a new instance of the <see cref="PlansController"/> class.</summary>
    /// <param name="httpClientFactory">The factory for arr HTTP clients.</param>
    /// <param name="paths">The Jellyfin application paths.</param>
    /// <param name="libraryManager">The Jellyfin library manager.</param>
    public PlansController(
        IHttpClientFactory httpClientFactory,
        IApplicationPaths paths,
        ILibraryManager libraryManager)
    {
        _httpClientFactory = httpClientFactory;
        _paths = paths;
        _keepGate = new KeepGate(libraryManager, paths);
    }

    /// <summary>Builds and stores a reclaim plan from the latest scan.</summary>
    /// <param name="request">The target or exact candidate selection.</param>
    /// <response code="200">The stored reclaim plan.</response>
    /// <response code="503">No scan has completed yet.</response>
    /// <returns>The built plan.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(ReclaimPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public ActionResult<ReclaimPlanDto> BuildPlan([FromBody] BuildPlanRequest request)
    {
        if (ScanStore.Latest is not { } scan)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "No scan has completed yet. Run the Prunarr scan from Scheduled Tasks.");
        }

        var asOf = DateTimeOffset.UtcNow;
        var keptIds = scan.Candidates
            .Select(candidate => candidate.JellyfinId)
            .Distinct()
            .Where(itemId => _keepGate.IsKept(itemId, asOf))
            .ToHashSet();
        var selectedKeys = request.CandidateKeys is null
            ? null
            : request.CandidateKeys.ToHashSet(StringComparer.Ordinal);
        var plan = PlanBuilder.Build(scan.Candidates, keptIds, request.TargetBytes, selectedKeys);
        PlanStore[plan.Id] = plan;
        return Ok(ReclaimPlanDto.From(plan));
    }

    /// <summary>Gets a stored reclaim plan.</summary>
    /// <param name="id">The plan id.</param>
    /// <response code="200">The stored reclaim plan.</response>
    /// <response code="404">The plan is unknown.</response>
    /// <returns>An HTTP result containing the stored plan.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ReclaimPlanDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ReclaimPlanDto> GetPlan(Guid id)
        => PlanStore.TryGetValue(id, out var plan)
            ? Ok(ReclaimPlanDto.From(plan))
            : NotFound();

    /// <summary>Returns a dry run or executes a stored reclaim plan.</summary>
    /// <param name="id">The plan id.</param>
    /// <param name="request">The required execution mode.</param>
    /// <param name="cancellationToken">The request cancellation token.</param>
    /// <response code="200">The rendered calls or execution outcomes.</response>
    /// <response code="404">The plan is unknown.</response>
    /// <returns>An HTTP result for the selected execution mode.</returns>
    [HttpPost("{id:guid}/Execute")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult> ExecutePlan(
        Guid id,
        [FromBody] ExecutePlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!PlanStore.TryGetValue(id, out var plan))
        {
            return NotFound();
        }

        if (request.DryRun)
        {
            return Ok(plan.Items.SelectMany(item => item.Calls).ToList());
        }

        // A keep marker is a hard gate at any moment, including between building a
        // plan and executing it, so kept items drop out here rather than being sent.
        var items = plan.Items
            .Where(item => !_keepGate.IsKept(item.Candidate.JellyfinId, DateTimeOffset.UtcNow))
            .ToList();
        var directory = Path.Combine(_paths.DataPath, "prunarr");
        Directory.CreateDirectory(directory);
        var httpClient = _httpClientFactory.CreateClient(nameof(PlansController));
        var executor = new PlanExecutor(
            instance => new Arr.ArrClient(httpClient, instance),
            Task.Delay,
            new FileAuditSink(Path.Combine(directory, "audit.jsonl")));
        var executions = await executor.ExecuteAsync(
            items.SelectMany(item => item.Candidate.Actions).ToList(),
            cancellationToken).ConfigureAwait(false);

        var offset = 0;
        var itemOutcomes = new List<PlanItemOutcomeDto>(items.Count);
        foreach (var item in items)
        {
            var actionOutcomes = executions
                .Skip(offset)
                .Take(item.Candidate.Actions.Count)
                .Select(ActionOutcomeDto.From)
                .ToList();
            offset += item.Candidate.Actions.Count;
            itemOutcomes.Add(PlanItemOutcomeDto.From(item.Candidate.Key, actionOutcomes));
        }

        return Ok(new PlanExecutionDto(plan.Id, itemOutcomes));
    }
}
