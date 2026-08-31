using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Scan;
using Jellyfin.Plugin.Prunarr.Shelf;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>
/// Manages the visible grace period before deletion.
/// </summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("Prunarr/Shelf")]
[Produces("application/json")]
public class ShelfController : ControllerBase
{
    private readonly KeepGate _keepGate;
    private readonly ShelfStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShelfController"/> class.
    /// </summary>
    /// <param name="store">The shared shelf store.</param>
    /// <param name="libraryManager">The Jellyfin library manager.</param>
    /// <param name="paths">The Jellyfin application paths.</param>
    public ShelfController(ShelfStore store, ILibraryManager libraryManager, IApplicationPaths paths)
    {
        _store = store;
        _keepGate = new KeepGate(libraryManager, paths);
    }

    /// <summary>
    /// Shelves selected candidates from the latest scan.
    /// </summary>
    /// <param name="request">The selected candidate keys.</param>
    /// <response code="200">The shelf changes.</response>
    /// <response code="503">No scan has completed yet.</response>
    /// <returns>The shelved entries and skipped candidate keys.</returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public ActionResult Shelve([FromBody] ShelfRequest request)
    {
        if (ScanStore.Latest is not { } scan)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "No scan has completed yet. Run the Prunarr scan from Scheduled Tasks.");
        }

        var asOf = DateTimeOffset.UtcNow;
        var configuration = Plugin.Instance?.Configuration;
        var durationOptions = new ShelfDurationOptions(
            configuration?.ShelfMinDays ?? 7,
            configuration?.ShelfMaxDays ?? 21);
        var shelved = new List<ShelfEntry>();
        var skipped = new List<object>();

        foreach (var candidateKey in request.CandidateKeys.Distinct(StringComparer.Ordinal))
        {
            var candidate = scan.Candidates.FirstOrDefault(
                item => string.Equals(item.Key, candidateKey, StringComparison.Ordinal));
            if (candidate is null)
            {
                skipped.Add(new { CandidateKey = candidateKey, Reason = "unknown" });
                continue;
            }

            if (_keepGate.IsKept(candidate.JellyfinId, asOf))
            {
                skipped.Add(new { CandidateKey = candidateKey, Reason = "kept" });
                continue;
            }

            if (candidate.Unmanaged)
            {
                skipped.Add(new { CandidateKey = candidateKey, Reason = "unmanaged" });
                continue;
            }

            var entry = new ShelfEntry(
                candidate.Key,
                candidate.JellyfinId,
                candidate.Title,
                candidate.Bytes,
                candidate.Scored.Score,
                candidate.Scored.Explanation,
                asOf,
                asOf + ShelfDuration.For(candidate.Scored.Score, durationOptions));
            _store.Shelve(entry);
            shelved.Add(entry);
        }

        return Ok(new { Shelved = shelved, Skipped = skipped });
    }

    /// <summary>
    /// Lists the live shelf and the candidates whose grace period has ended.
    /// </summary>
    /// <response code="200">The current shelf.</response>
    /// <returns>The live entries and expired candidate keys.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult GetShelf()
    {
        var asOf = DateTimeOffset.UtcNow;

        // Keep markers remain controller owned, so reads reconcile them into the live shelf.
        foreach (var entry in _store.List().Where(entry => _keepGate.IsKept(entry.JellyfinId, asOf)))
        {
            _store.Remove(entry.CandidateKey, "kept");
        }

        var entries = _store.List().OrderBy(entry => entry.ExpiresAt).ToList();
        var live = entries.Where(entry => entry.ExpiresAt > asOf).ToList();
        var expiredCandidateKeys = entries
            .Where(entry => entry.ExpiresAt <= asOf)
            .Select(entry => entry.CandidateKey)
            .ToList();
        return Ok(new { Entries = live, ExpiredCandidateKeys = expiredCandidateKeys });
    }

    /// <summary>
    /// Manually vetoes one shelved candidate.
    /// </summary>
    /// <param name="candidateKey">The candidate key to remove.</param>
    /// <response code="204">The candidate is absent from the shelf.</response>
    /// <returns>An empty response.</returns>
    [HttpDelete("{candidateKey}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult DeleteShelfEntry(string candidateKey)
    {
        _store.Remove(candidateKey, "manual");
        return NoContent();
    }
}
