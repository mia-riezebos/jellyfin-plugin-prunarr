using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Scan;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>
/// The ranked-list read API. Everything sits behind elevation; any external caller
/// authenticates with an ordinary Jellyfin API key, no second credential.
/// </summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("Prunarr")]
[Produces("application/json")]
public class PrunarrController : ControllerBase
{
    /// <summary>Returns the latest scan's ranked candidates.</summary>
    /// <param name="limit">Maximum rows to return.</param>
    /// <param name="kind">Optional kind filter: Movie, Series, Season or EpisodeRange.</param>
    /// <response code="200">The ranked list.</response>
    /// <response code="503">No scan has completed yet.</response>
    /// <returns>The ranked candidates, highest score first.</returns>
    [HttpGet("Candidates")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public ActionResult<IEnumerable<CandidateDto>> GetCandidates(
        [FromQuery] int limit = 100,
        [FromQuery] string? kind = null)
    {
        if (ScanStore.Latest is not { } scan)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "No scan has completed yet. Run the Prunarr scan from Scheduled Tasks.");
        }

        var rows = scan.Candidates.AsEnumerable();
        if (!string.IsNullOrEmpty(kind))
        {
            rows = rows.Where(c => string.Equals(c.Kind.ToString(), kind, StringComparison.OrdinalIgnoreCase));
        }

        return Ok(rows.Take(Math.Clamp(limit, 1, 10_000)).Select(CandidateDto.From));
    }

    /// <summary>Returns when the latest scan ran and how much it found.</summary>
    /// <response code="200">Scan metadata.</response>
    /// <returns>Scan timestamps and totals, or 204 when none has run.</returns>
    [HttpGet("Scans/Latest")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult GetLatestScan()
        => ScanStore.Latest is { } scan
            ? Ok(new
            {
                scan.StartedAt,
                scan.FinishedAt,
                Candidates = scan.Candidates.Count,
                TotalBytes = scan.Candidates.Sum(c => c.Bytes),
            })
            : NoContent();
}
