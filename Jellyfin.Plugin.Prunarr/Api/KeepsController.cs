using System;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Prunarr.Keeps;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>
/// Manages permanent keep markers and expiring snoozes.
/// </summary>
[ApiController]
[Authorize]
[Route("Prunarr/Keeps")]
[Produces("application/json")]
public class KeepsController : ControllerBase
{
    private const string UserIdClaimType = "Jellyfin-UserId";

    private static readonly object StoreLock = new();
    private static KeepStore? sharedStore;

    private readonly IUserManager _userManager;
    private readonly KeepStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="KeepsController"/> class.
    /// </summary>
    /// <param name="userManager">The Jellyfin user manager.</param>
    /// <param name="paths">The Jellyfin application paths.</param>
    public KeepsController(IUserManager userManager, IApplicationPaths paths)
    {
        _userManager = userManager;
        var directory = Path.Combine(paths.DataPath, "prunarr");
        Directory.CreateDirectory(directory);

        lock (StoreLock)
        {
            sharedStore ??= new KeepStore(Path.Combine(directory, "keeps.json"));
            _store = sharedStore;
        }
    }

    /// <summary>
    /// Lists all live keep markers.
    /// </summary>
    /// <response code="200">The live keep markers.</response>
    /// <response code="403">The caller cannot delete content.</response>
    /// <returns>An HTTP result containing the live keep markers.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public ActionResult<IReadOnlyList<KeepMarker>> GetKeeps()
    {
        if (GetAuthorizedUser() is null)
        {
            return Forbid();
        }

        return Ok(_store.List());
    }

    /// <summary>
    /// Creates or replaces a keep marker.
    /// </summary>
    /// <param name="request">The requested marker values.</param>
    /// <response code="200">The stored keep marker.</response>
    /// <response code="403">The caller cannot delete content.</response>
    /// <returns>An HTTP result containing the stored marker.</returns>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public ActionResult<KeepMarker> SetKeep([FromBody] KeepRequest request)
    {
        if (GetAuthorizedUser() is not { } user)
        {
            return Forbid();
        }

        var marker = new KeepMarker(
            request.TargetId,
            user.Username,
            DateTimeOffset.UtcNow,
            request.Reason,
            request.ExpiresAt);
        _store.Add(marker);
        return Ok(marker);
    }

    /// <summary>
    /// Removes the marker for a target.
    /// </summary>
    /// <param name="targetId">The target identifier.</param>
    /// <response code="204">The marker is absent.</response>
    /// <response code="403">The caller cannot delete content.</response>
    /// <returns>An empty response.</returns>
    [HttpDelete("{targetId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult DeleteKeep(Guid targetId)
    {
        if (GetAuthorizedUser() is null)
        {
            return Forbid();
        }

        _store.Remove(targetId);
        return NoContent();
    }

    private User? GetAuthorizedUser()
    {
        var userIdValue = HttpContext.User.FindFirst(UserIdClaimType)?.Value;
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return null;
        }

        var user = _userManager.GetUserById(userId);
        return user is not null && user.HasPermission(PermissionKind.EnableContentDeletion)
            ? user
            : null;
    }
}
