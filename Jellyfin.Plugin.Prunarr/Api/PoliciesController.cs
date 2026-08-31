using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.Prunarr.Policies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>
/// Manages unattended prune policies.
/// </summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("Prunarr/Policies")]
[Produces("application/json")]
public class PoliciesController : ControllerBase
{
    private static Configuration.PluginConfiguration Configuration
        => Plugin.Instance!.Configuration;

    /// <summary>
    /// Lists all configured policies.
    /// </summary>
    /// <response code="200">The configured policies.</response>
    /// <returns>An HTTP result containing the configured policies.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PrunePolicy>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<PrunePolicy>> GetPolicies()
        => Ok(Configuration.Policies.ToList());

    /// <summary>
    /// Creates a disabled report only policy.
    /// </summary>
    /// <param name="request">The requested policy settings.</param>
    /// <response code="201">The safely initialized policy.</response>
    /// <returns>The created policy.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(PrunePolicy), StatusCodes.Status201Created)]
    public ActionResult<PrunePolicy> CreatePolicy([FromBody] PrunePolicy request)
    {
        var policy = PolicyDefaults.ForCreate(request, Guid.NewGuid());
        Configuration.Policies.Add(policy);
        Plugin.Instance!.SaveConfiguration();
        return CreatedAtAction(nameof(GetPolicies), policy);
    }

    /// <summary>
    /// Replaces one configured policy.
    /// </summary>
    /// <param name="id">The policy identifier.</param>
    /// <param name="request">The replacement policy settings.</param>
    /// <response code="200">The updated policy.</response>
    /// <response code="404">The policy is unknown.</response>
    /// <returns>The updated policy, or not found.</returns>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(PrunePolicy), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<PrunePolicy> UpdatePolicy(Guid id, [FromBody] PrunePolicy request)
    {
        var index = FindPolicyIndex(id);
        if (index < 0)
        {
            return NotFound();
        }

        var policy = PolicyDefaults.ForUpdate(request, id);
        Configuration.Policies[index] = policy;
        Plugin.Instance!.SaveConfiguration();
        return Ok(policy);
    }

    /// <summary>
    /// Deletes one configured policy.
    /// </summary>
    /// <param name="id">The policy identifier.</param>
    /// <response code="204">The policy is absent.</response>
    /// <response code="404">The policy is unknown.</response>
    /// <returns>An empty response, or not found.</returns>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeletePolicy(Guid id)
    {
        var index = FindPolicyIndex(id);
        if (index < 0)
        {
            return NotFound();
        }

        Configuration.Policies.RemoveAt(index);
        Plugin.Instance!.SaveConfiguration();
        return NoContent();
    }

    private static int FindPolicyIndex(Guid id)
    {
        for (var index = 0; index < Configuration.Policies.Count; index++)
        {
            if (Configuration.Policies[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }
}
