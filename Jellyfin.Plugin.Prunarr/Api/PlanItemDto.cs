using System.Collections.Generic;
using Jellyfin.Plugin.Prunarr.Executor;
using Jellyfin.Plugin.Prunarr.Planning;

namespace Jellyfin.Plugin.Prunarr.Api;

/// <summary>One selected candidate and its rendered calls.</summary>
/// <param name="Key">The stable candidate key.</param>
/// <param name="Candidate">The ranked candidate details.</param>
/// <param name="Calls">The calls execution will send.</param>
public sealed record PlanItemDto(
    string Key,
    CandidateDto Candidate,
    IReadOnlyList<RenderedCall> Calls)
{
    /// <summary>Maps a plan item to its safe wire shape.</summary>
    /// <param name="item">The plan item.</param>
    /// <returns>The plan item DTO.</returns>
    public static PlanItemDto From(PlanItem item)
        => new(item.Candidate.Key, CandidateDto.From(item.Candidate), item.Calls);
}
